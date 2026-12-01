using System.Collections.Generic;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.UI;

/// <summary>
/// Makes the JSON that clients send with NUI events and bind updates safe for the engine to decode and log. The
/// counters stay on <see cref="ClientJsonUtf8Guard"/>; the pending reports live here. The <c>ClientJsonUtf8GuardSink</c>
/// of <c>NativeSinks</c> forwards the two engine functions to this class.
/// </summary>
public sealed unsafe class ClientJsonUtf8GuardHook : IClientJsonUtf8GuardHook
{
    // CNWMessage read state, as CNWMessage::ReadINT uses it.
    private const int ReadBufferOffset = 0x38;
    private const int ReadBufferSizeOffset = 0x40;
    private const int ReadBufferPositionOffset = 0x44;

    // No UBJSON value starts with a zero byte, so the engine's reader rejects data that does.
    private const byte UnreadableMarker = 0;

    // nlohmann::json: a type byte, then its value at +8. Strings are std::string (data, then length).
    private const byte JsonObject = 1;
    private const byte JsonArray = 2;
    private const byte JsonString = 3;
    private const int JsonSize = 16;
    private const int JsonValueOffset = 8;
    private const int VectorEndOffset = 8;
    private const int StringLengthOffset = 8;

    // libstdc++ std::map: root node at +16; each node holds left +16, right +24 and its json value at +64.
    private const int MapRootOffset = 16;
    private const int NodeLeftOffset = 16;
    private const int NodeRightOffset = 24;
    private const int NodeValueOffset = 64;

    private static readonly TimeSpan ReportDelay = TimeSpan.FromSeconds(10);
    // The engine's "no player" id; CNWMessage.m_dwPlayerID holds it while a client message is read.
    private const uint NoPlayer = 0xFFFFFFFF;

    private readonly Dictionary<uint, ClientJsonRepairReport> _pendingReports = new();
    private readonly List<string> _repairedText = new();
    private bool _reportScheduled;

    // The player whose NUI message the engine is handling, so a repair names its sender.
    private uint _nuiSender = NoPlayer;

    private readonly IPlayerNameService _playerName;

    public ClientJsonUtf8GuardHook(IPlayerNameService playerName)
    {
        _playerName = playerName;
    }

    // Every NUI event and bind update a client sends passes through here before its JSON is read.
    public int HandleNuiEvent(void* message, void* player, byte minor, nint original)
    {
        var previous = _nuiSender;
        _nuiSender = player == null ? NoPlayer : CNWSPlayer.FromPointer(player).m_nPlayerID;
        try
        {
            return ((delegate* unmanaged<void*, void*, byte, int>)original)(message, player, minor);
        }
        finally
        {
            _nuiSender = previous;
        }
    }

    // ReadJSON returns the decoded json through a hidden result pointer, ahead of the message pointer.
    public void* ReadJson(void* result, void* message, nint original)
    {
        var replaced = 0;
        bool rejected;
        _repairedText.Clear();
        try
        {
            rejected = !RepairPendingUbjson((byte*)message, out replaced);
        }
        catch (Exception exception)
        {
            rejected = true;
            MakePendingUbjsonUnreadable((byte*)message);
            Log.WriteError(exception, "Could not check client UBJSON for invalid UTF-8");
        }

        var json = ((delegate* unmanaged<void*, void*, void*>)original)(result, message);
        try
        {
            // A rejected payload decodes to the engine's error text, so string values are still checked.
            replaced += ReplaceInvalidStringValues((byte*)json);
            if (replaced > 0 || rejected)
                Record(GetSender((byte*)message), replaced, rejected, _repairedText);
        }
        catch (Exception exception)
        {
            Log.WriteError(exception, "Could not check client JSON for invalid UTF-8");
        }

        return json;
    }

    /// <summary>
    /// Repairs the UBJSON that ReadJSON is about to decode, or makes it unreadable. Returns false when rejected.
    /// </summary>
    private bool RepairPendingUbjson(byte* message, out int replaced)
    {
        replaced = 0;
        if (!TryGetPendingUbjson(message, out var lengthField, out var ubjson, out var overruns))
            return true;

        // The engine would read past the data, so it reads nothing instead.
        if (overruns)
        {
            *(uint*)lengthField = 0;
            return false;
        }

        replaced = UbjsonTextRepair.RepairStrings(ubjson, out var complete, _repairedText, ClientJsonUtf8Guard.MaxReportSamples);
        if (complete)
            return true;

        replaced = 0;
        _repairedText.Clear();
        ubjson[0] = UnreadableMarker;
        return false;
    }

    private static void MakePendingUbjsonUnreadable(byte* message)
    {
        if (!TryGetPendingUbjson(message, out var lengthField, out var ubjson, out var overruns))
            return;

        if (overruns)
            *(uint*)lengthField = 0;
        else
            ubjson[0] = UnreadableMarker;
    }

    /// <summary>
    /// Finds the 4-byte length and the UBJSON bytes at the read position. False when there is nothing to check.
    /// </summary>
    private static bool TryGetPendingUbjson(byte* message, out byte* lengthField, out Span<byte> ubjson, out bool overruns)
    {
        lengthField = null;
        ubjson = default;
        overruns = false;

        // Without multiplayer the engine also reads type bytes here; nwserver always runs multiplayer.
        if (NWNXLib.g_pAppManager.m_bMultiplayerEnabled == 0)
            return false;

        var buffer = *(byte**)(message + ReadBufferOffset);
        var size = (long)*(uint*)(message + ReadBufferSizeOffset);
        var position = (long)*(uint*)(message + ReadBufferPositionOffset);
        if (buffer == null || position + sizeof(uint) > size)
            return false;

        lengthField = buffer + position;
        var length = (long)*(uint*)lengthField;
        var start = position + sizeof(uint);
        if (length > size - start)
        {
            overruns = true;
            return true;
        }

        if (length == 0)
            return false;

        ubjson = new Span<byte>(buffer + start, (int)length);
        return true;
    }

    /// <summary>
    /// Replaces invalid UTF-8 in every string value of a decoded json. Keys are left alone, keeping the map sorted.
    /// </summary>
    private static int ReplaceInvalidStringValues(byte* root)
    {
        var rootType = root[0];
        if (rootType != JsonObject && rootType != JsonArray && rootType != JsonString)
            return 0;

        var replaced = 0;
        var values = new Stack<IntPtr>();
        var nodes = new Stack<IntPtr>();
        values.Push((IntPtr)root);
        while (values.Count > 0)
        {
            var json = (byte*)values.Pop();
            var value = *(byte**)(json + JsonValueOffset);
            if (value == null)
                continue;

            switch (json[0])
            {
                case JsonString:
                    replaced += ReplaceInvalidBytes(value);
                    break;
                case JsonArray:
                    var end = *(byte**)(value + VectorEndOffset);
                    for (var element = *(byte**)value; element < end; element += JsonSize)
                        values.Push((IntPtr)element);
                    break;
                case JsonObject:
                    var treeRoot = *(byte**)(value + MapRootOffset);
                    if (treeRoot != null)
                        nodes.Push((IntPtr)treeRoot);
                    while (nodes.Count > 0)
                    {
                        var node = (byte*)nodes.Pop();
                        values.Push((IntPtr)(node + NodeValueOffset));
                        var left = *(byte**)(node + NodeLeftOffset);
                        var right = *(byte**)(node + NodeRightOffset);
                        if (left != null)
                            nodes.Push((IntPtr)left);
                        if (right != null)
                            nodes.Push((IntPtr)right);
                    }

                    break;
            }
        }

        return replaced;
    }

    private static int ReplaceInvalidBytes(byte* text)
    {
        var data = *(byte**)text;
        var length = *(ulong*)(text + StringLengthOffset);
        if (data == null || length == 0 || length > int.MaxValue)
            return 0;

        return Utf8TextRepair.ReplaceInvalidBytes(new Span<byte>(data, (int)length));
    }

    // The engine leaves the message's own player id unset while it reads a client message.
    private uint GetSender(byte* message)
    {
        return _nuiSender != NoPlayer ? _nuiSender : CNWMessage.FromPointer((IntPtr)message).m_dwPlayerID;
    }

    /// <summary>
    /// Counts a repair or rejection and adds it to the sender's next report, written at most once per delay.
    /// </summary>
    private void Record(uint playerId, int replaced, bool rejected, IEnumerable<string> repairedText)
    {
        ClientJsonUtf8Guard.ReplacedByteCount += replaced;
        if (rejected)
            ClientJsonUtf8Guard.RejectedPayloadCount++;

        if (!_pendingReports.TryGetValue(playerId, out var report))
        {
            // Read the sender now: the client may leave before the report is written.
            var client = NWNXLib.g_pAppManager.m_pServerExoApp.GetClientObjectByPlayerId(playerId);
            report = new ClientJsonRepairReport(client?.GetPlayerName()?.ToString() ?? $"client {playerId}",
                client?.m_oidPCObject ?? OBJECT_INVALID);
            _pendingReports[playerId] = report;
        }

        report.Add(replaced, rejected, repairedText, ClientJsonUtf8Guard.MaxReportSamples);
        if (_reportScheduled)
            return;

        _reportScheduled = true;
        Scheduler.Schedule(WriteReports, ReportDelay);
    }

    private void WriteReports()
    {
        _reportScheduled = false;
        foreach (var (_, report) in _pendingReports)
        {
            var character = GetIsObjectValid(report.Player)
                ? $"{_playerName.GetAuditName(report.Player)} - {GetPCPublicCDKey(report.Player)}"
                : "no character";
            Log.Write(LogGroup.Server, report.Describe(character));
        }

        _pendingReports.Clear();
    }
}
