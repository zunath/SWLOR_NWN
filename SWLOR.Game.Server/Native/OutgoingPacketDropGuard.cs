using System.Collections.Generic;
using System.Runtime.InteropServices;
using NWN.Native.API;
using NWNX.NET;
using NWNX.NET.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Disconnects a player whose outgoing packet the engine dropped, so their client reconnects cleanly.
    /// </summary>
    /// <remarks>
    /// The engine compresses each large message into one zlib stream per player, then queues its packets. When the
    /// queue has no free frame, CNetLayerInternal::PlacePacketInSendQueues logs an assert and throws the packet away,
    /// but the stream has already moved past it. Every later compressed message then decodes wrong on that client:
    /// NUI windows open as "Error constructing window from json" or not at all, and the client can abort. Only a new
    /// connection resets the stream, so the player is booted with a message instead of being left broken.
    /// </remarks>
    public static unsafe class OutgoingPacketDropGuard
    {
        private const string PlacePacketSymbol = "_ZN17CNetLayerInternal23PlacePacketInSendQueuesEjiPhji";

        // CNetLayerInternal: m_aWindows[] starts at +0x68, 0x960 bytes each. A window holds an in-use flag (1) at
        // +0x10 and its player id at +0x14, as CNetLayerInternal::SendMessageToPlayer reads them. The array matches
        // PlayerSlotAssignment's, whose layout check runs before any window is read.
        private const int WindowsOffset = 0x68;
        private const int WindowSize = 0x960;
        private const int WindowInUseOffset = 0x10;
        private const int WindowPlayerIdOffset = 0x14;

        public const string BootMessage =
            "Your connection lost data from the server, so you were disconnected to keep your game windows from " +
            "breaking. Please reconnect.";

        private static readonly PacketDropTracker Tracker = new();
        private static readonly Dictionary<uint, (string Account, uint Player)> Players = new();
        private static FunctionHook* _placePacketHook;
        private static bool _bootScheduled;

        // The net layer whose window layout was checked, and whether a mismatch turned the guard off.
        private static byte* _checkedNetLayer;
        private static bool _disabled;

        /// <summary>The number of player packets the engine dropped since the module loaded.</summary>
        public static long DroppedPacketCount => Tracker.DroppedPacketCount;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHook()
        {
            if (_placePacketHook != null)
                return;

            var program = NativeLibrary.GetMainProgramHandle();
            delegate* unmanaged<void*, uint, int, byte*, uint, int, int> placePacket = &PlacePacket;
            _placePacketHook = NWNXAPI.RequestFunctionHook(NativeLibrary.GetExport(program, PlacePacketSymbol),
                (IntPtr)placePacket, HookOrder.Earliest);
        }

        [UnmanagedCallersOnly]
        private static int PlacePacket(void* netLayer, uint window, int highPriority, byte* data, uint size, int unused)
        {
            var original = (delegate* unmanaged<void*, uint, int, byte*, uint, int, int>)_placePacketHook->m_trampoline;
            var placed = original(netLayer, window, highPriority, data, size, unused);
            // A zero-size packet fails before anything is queued, so nothing was lost.
            if (placed != 0 || size == 0 || _disabled)
                return placed;

            try
            {
                RecordDrop((byte*)netLayer, window);
            }
            catch (Exception exception)
            {
                Log.WriteError(exception, "Could not record a dropped outgoing packet");
            }

            return placed;
        }

        private static void RecordDrop(byte* netLayer, uint window)
        {
            if (window >= PlayerSlotAssignment.SlotCount)
                return;

            // Read the windows only while their layout still matches this engine build.
            if (netLayer != _checkedNetLayer)
            {
                if (!PlayerSlotAssignment.LayoutMatches((IntPtr)netLayer))
                {
                    _disabled = true;
                    Log.Write(LogGroup.Server, "The engine's connection window layout does not match this build; " +
                        "dropped outgoing packets will not disconnect players.", true);
                    return;
                }

                _checkedNetLayer = netLayer;
            }

            var slot = netLayer + WindowsOffset + (long)window * WindowSize;
            if (*(int*)(slot + WindowInUseOffset) != 1)
                return;

            var playerId = *(uint*)(slot + WindowPlayerIdOffset);
            if (!Tracker.Record(playerId))
                return;

            // Read the player now: the engine may drop the connection before the boot runs.
            var client = NWNXLib.g_pAppManager.m_pServerExoApp.GetClientObjectByPlayerId(playerId);
            Players[playerId] = (client?.GetPlayerName()?.ToString() ?? $"client {playerId}",
                client?.m_oidPCObject ?? OBJECT_INVALID);

            // Boot outside the net layer, on the next scheduler pass.
            if (_bootScheduled)
                return;

            _bootScheduled = true;
            Scheduler.Schedule(BootDroppedPlayers, TimeSpan.Zero);
        }

        private static void BootDroppedPlayers()
        {
            _bootScheduled = false;
            foreach (var playerId in Tracker.TakePending())
            {
                if (!Players.Remove(playerId, out var dropped))
                    continue;

                var hasCharacter = GetIsObjectValid(dropped.Player);
                var character = hasCharacter
                    ? $"{PlayerName.GetAuditName(dropped.Player)} - {GetPCPublicCDKey(dropped.Player)}"
                    : "no character";
                Log.Write(LogGroup.Server,
                    $"The engine dropped an outgoing packet for {dropped.Account} ({character}); " +
                    $"{DroppedPacketCount} dropped player packet(s) since the module loaded. " +
                    (hasCharacter ? "Disconnecting them so their client reconnects cleanly." : "No character to disconnect."),
                    true);

                if (hasCharacter)
                    BootPC(dropped.Player, BootMessage);
            }

            Players.Clear();
        }
    }
}
