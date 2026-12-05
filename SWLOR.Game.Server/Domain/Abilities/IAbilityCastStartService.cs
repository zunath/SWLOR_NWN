using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The use of an ability's cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md).
    /// Static callers reach the container's instance through <c>GameServices.AbilityCastStart</c>.
    /// </summary>
    public interface IAbilityCastStartService
    {
        /// <summary>
        /// Handles casting abilities. These can be combat-related or casting-related and may or may not have a casting delay.
        /// Requirement reductions (FP, STM, etc) are applied after the casting has completed.
        /// In the event there is no casting delay, the reductions are applied immediately.
        /// </summary>
        /// <param name="activator">The creature activating the ability.</param>
        /// <param name="target">The target of the ability</param>
        /// <param name="feat">The type of feat associated with this ability.</param>
        /// <param name="ability">The ability details</param>
        /// <param name="targetLocation">The targeted location</param>
        void ActivateAbility(uint activator, uint target, FeatType feat, AbilityDetail ability, Location targetLocation);
    }
}
