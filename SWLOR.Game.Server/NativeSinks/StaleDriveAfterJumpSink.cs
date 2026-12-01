using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Corrects keyboard drive paths that start from before a teleport. <see cref="StaleDriveAfterJumpHook"/> holds the
/// per-creature watches; <see cref="StaleDriveAfterJump"/> installs the hook and holds the decision rules.
/// </summary>
public sealed unsafe class StaleDriveAfterJumpSink : IStaleDriveAfterJumpSink
{
    private readonly StaleDriveAfterJumpHook _hook;

    public StaleDriveAfterJumpSink(StaleDriveAfterJumpHook hook)
    {
        _hook = hook;
    }

    public uint JumpToPoint(void* creature, void* node, nint original)
        => _hook.JumpToPoint(creature, node, original);

    public int AddDriveAction(void* creature, ushort groupId, void* pathStart, int bearing,
        int clientPathNumber, int driveFlags, int wayPointsToGenerate, nint original)
        => _hook.AddDriveAction(creature, groupId, pathStart, bearing, clientPathNumber, driveFlags, wayPointsToGenerate, original);
}
