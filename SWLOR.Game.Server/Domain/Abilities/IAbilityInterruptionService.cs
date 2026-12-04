using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The interruption of a cast or channel (part of the UsePerkFeat split). Combat, the AI and the twin pistol ability reach it
    /// through <see cref="IAbilityActivationInterruption"/>; static callers reach the container's instance through
    /// <c>GameServices.AbilityInterruption</c>; the reload hook is on <see cref="AbilityInterruptionService"/>.
    /// </summary>
    public interface IAbilityInterruptionService : IAbilityActivationInterruption
    {
        /// <summary>
        /// Interrupts the creature's current cast or channel for a reason the caller names, preserving it in the combat record;
        /// <paramref name="damagedBy"/> is the creature whose damage broke the cast, or invalid.
        /// </summary>
        bool InterruptAbilityActivation(uint activator, string expectedActivationId, CombatRecordInterruptCause cause, uint damagedBy);
    }
}
