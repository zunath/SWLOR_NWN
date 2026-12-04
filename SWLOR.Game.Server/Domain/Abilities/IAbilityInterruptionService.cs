using System.Numerics;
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
        /// Interrupts the cast when a player has moved since it started, and checks again every half second while it runs
        /// (<paramref name="repeat"/>); completed and externally interrupted casts are left alone.
        /// </summary>
        void CheckForActivationInterruption(uint activator, string activationId, Vector3 originalPosition, bool repeat = true);
    }
}
