using System;
using System.Runtime.InteropServices;
using NWN.Native.API;

namespace SWLOR.Game.Server.EngineTests.Framework
{
    /// <summary>
    /// Sends a headless fixture's DM commands to the engine as if its client had sent them.
    /// </summary>
    public static class DungeonMasterMessage
    {
        /// <summary>
        /// Delivers a DM client's message about creatures through the engine handler that NWNX hooks for the DM events.
        /// </summary>
        /// <param name="ctx">The running test.</param>
        /// <param name="controlled">The object the DM controls: their avatar, or the creature they possess.</param>
        /// <param name="minor">The engine's number for the DM command.</param>
        /// <param name="targets">The objects the command names.</param>
        /// <returns>true when the engine consumed the whole message, false when an event handler skipped it.</returns>
        public static unsafe bool Send(EngineTestContext ctx, uint controlled, byte minor, params uint[] targets)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var player = server.GetClientObjectByObjectId(controlled);
            ctx.Assert(player != null && player.Pointer != IntPtr.Zero, "DM fixture has a registered client");
            var info = server.GetNetLayer().GetPlayerInfo(player.m_nPlayerID);
            ctx.Assert(info != null && info.Pointer != IntPtr.Zero, "DM fixture has a net layer slot");

            // Client payload: length (byte section + 3), target count when grouped, object IDs, one fragment byte.
            var isGroup = targets.Length > 1;
            var words = 1 + (isGroup ? 1 : 0) + targets.Length;
            var size = (uint)(words * sizeof(uint) + 1);
            var payload = (uint*)NativeMemory.AllocZeroed(size);
            var next = 0;
            payload[next++] = (uint)(words * sizeof(uint) + 3);
            if (isGroup)
                payload[next++] = (uint)targets.Length;
            foreach (var target in targets)
                payload[next++] = target;

            // The pinned engine's CNWSMessage is 0x70 bytes; NWNX_SWIG_DotNET's constructor allocates 0x68.
            var program = NativeLibrary.GetMainProgramHandle();
            var construct = (delegate* unmanaged<void*, void>)NativeLibrary.GetExport(program, "_ZN11CNWSMessageC1Ev");
            var destruct = (delegate* unmanaged<void*, void>)NativeLibrary.GetExport(program, "_ZN11CNWSMessageD1Ev");
            var memory = NativeMemory.AllocZeroed(0x70);
            var previousPrivileges = info.m_bGameMasterPrivileges;
            try
            {
                construct(memory);
                using var message = CNWSMessage.FromPointer(memory);
                try
                {
                    info.m_bGameMasterPrivileges = 1;
                    message.SetReadMessage((byte*)payload, size, 0xffffffff, 1);
                    return message.HandlePlayerToServerDungeonMasterMessage(player, minor, isGroup ? 1 : 0) != 0;
                }
                finally
                {
                    info.m_bGameMasterPrivileges = previousPrivileges;
                    destruct(memory);
                }
            }
            finally
            {
                NativeMemory.Free(memory);
                NativeMemory.Free(payload);
            }
        }
    }
}
