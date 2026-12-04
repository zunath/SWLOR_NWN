using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// An <see cref="IAbilityActivationInterruption"/> that writes each call it receives into <see cref="Calls"/> and answers
/// <see cref="Result"/>, for the tests of the callers that take the port as a listener list (P5-16u2).
/// </summary>
public sealed class RecordingAbilityInterruption : IAbilityActivationInterruption
{
    public List<string> Calls { get; } = new();

    public bool Result { get; set; }

    public bool InterruptActivationOnDamage(uint creature, uint damagedBy)
    {
        Calls.Add($"OnDamage {creature} {damagedBy}");
        return Result;
    }

    public bool InterruptAbilityActivation(uint activator)
    {
        Calls.Add($"Interrupt {activator}");
        return Result;
    }

    public bool InterruptAbilityActivation(uint activator, string expectedActivationId)
    {
        Calls.Add($"Interrupt {activator} {expectedActivationId}");
        return Result;
    }

    public bool InterruptAbilityActivation(uint activator, string expectedActivationId, CombatRecordInterruptCause cause)
    {
        Calls.Add($"Interrupt {activator} {expectedActivationId} {cause}");
        return Result;
    }
}
