using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// An <see cref="IQueuedWeaponAbilityClearing"/> that writes each call it receives into <see cref="Calls"/>, for the tests of the
/// callers that take the port as a listener list (P5-16u3).
/// </summary>
public sealed class RecordingQueuedWeaponAbilityClearing : IQueuedWeaponAbilityClearing
{
    public List<uint> Calls { get; } = new();

    public void ClearQueuedAbility(uint player) => Calls.Add(player);
}
