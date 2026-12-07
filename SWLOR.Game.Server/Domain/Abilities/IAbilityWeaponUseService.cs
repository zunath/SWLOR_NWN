using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The use step of a weapon ability (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md): what
    /// the use entry does once a weapon ability may be used and is not held by the hostile ability delay. Static callers reach the
    /// container's instance through <c>GameServices.AbilityWeaponUse</c>.
    /// </summary>
    public interface IAbilityWeaponUseService
    {
        /// <summary>
        /// Clears the bonuses of an earlier queued ability, runs the ability's activation action and, when it allows it, queues the
        /// ability for the next attack. Returns true as the block did: a refused activation still counts as used.
        /// </summary>
        bool QueueReadiedWeaponAbility(uint activator, uint target, FeatType feat, Location targetLocation, AbilityDetail ability);
    }
}
