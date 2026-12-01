using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Gives each new connection the slot <see cref="PlayerSlotRotation"/> picks instead of the lowest free one.
/// <see cref="PlayerSlotAssignmentHook"/> holds the rotation and does the work; <see cref="PlayerSlotAssignment"/>
/// installs the hook and knows the engine's slot layout.
/// </summary>
public sealed unsafe class PlayerSlotAssignmentSink : IPlayerSlotAssignmentSink
{
    private readonly PlayerSlotAssignmentHook _hook;

    public PlayerSlotAssignmentSink(PlayerSlotAssignmentHook hook)
    {
        _hook = hook;
    }

    public int SetSlidingWindow(void* netLayer, uint connectionId, uint* windowId, nint original)
        => _hook.SetSlidingWindow(netLayer, connectionId, windowId, original);
}
