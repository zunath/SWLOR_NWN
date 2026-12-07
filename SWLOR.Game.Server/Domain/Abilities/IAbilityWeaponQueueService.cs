using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Queues a weapon ability for the activator's next attack (part of the UsePerkFeat split,
    /// Readmes/MaintainabilityRefactorUsePerkFeatSplit.md). The weapon use step calls it; static callers reach the container's
    /// instance through <c>GameServices.AbilityWeaponQueue</c>.
    /// </summary>
    public interface IAbilityWeaponQueueService
    {
        /// <summary>
        /// Handles queuing a weapon ability for the activator's next attack.
        /// Local variables are set on the activator which are picked up the next time the activator's weapon hits a target.
        /// If the activator does not hit a target within 30 seconds, the queued ability wears off automatically.
        /// Requirement reductions (FP, STM, etc) are applied as soon as the ability is queued.
        /// </summary>
        void QueueWeaponAbility(uint activator, uint target, AbilityDetail ability, FeatType feat);
    }
}
