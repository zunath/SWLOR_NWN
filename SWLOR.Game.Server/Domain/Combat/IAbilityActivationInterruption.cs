namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What Combat, the AI and the twin pistol ability ask of the part that interrupts a cast or channel. Combat owns the
    /// interface and the Abilities interruption part implements it (<c>IAbilityInterruptionService : IAbilityActivationInterruption</c>),
    /// so no Combat code names an Abilities type. Callers take <c>IEnumerable&lt;IAbilityActivationInterruption&gt;</c> and call each
    /// registered implementer in place of the old static call; one implementer is registered.
    /// </summary>
    public interface IAbilityActivationInterruption
    {
        /// <summary>Interrupts the creature's cast when taking damage breaks that ability; other casts continue.</summary>
        bool InterruptActivationOnDamage(uint creature, uint damagedBy);

        /// <summary>Interrupts the creature's current cast or channel, if one is active.</summary>
        bool InterruptAbilityActivation(uint activator);

        bool InterruptAbilityActivation(uint activator, string expectedActivationId);

        /// <summary>Cancels only the captured activation, preserving its interruption cause.</summary>
        bool InterruptAbilityActivation(uint activator, string expectedActivationId, CombatRecordInterruptCause cause);
    }
}
