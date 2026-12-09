using System.Collections.Generic;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The party searches of the ability target queries, which read the party roster. The checks that read no service
    /// (<c>ValidateFriendlyTarget</c>, <c>ResolveFriendlyTarget</c>, <c>GetHostileTargetsNearLocation</c>,
    /// <c>ResolveImpactLocation</c>) are static members of <see cref="AbilityTargetingService"/>. Static callers reach it through
    /// <c>GameServices.AbilityTargeting</c>.
    /// </summary>
    public interface IAbilityTargetingService
    {
        /// <summary>
        /// The living friendly targets of an ability: without the party, the target when it is a living ally or else the living
        /// activator; with the party, the living activator and the living members of its party within the radius of it.
        /// </summary>
        IEnumerable<uint> GetFriendlyTargets(
            uint activator,
            uint target,
            bool affectsParty,
            float radius = AbilityTargetingService.DefaultFriendlyTargetRadius);

        /// <summary>
        /// The living members of the activator's party within the radius of a location (the activator's own location when the
        /// location has no area), and the living activator when it is included and inside the radius.
        /// </summary>
        IEnumerable<uint> GetFriendlyTargetsNearLocation(
            uint activator,
            Location location,
            float radius,
            bool includeActivator = true);
    }
}
