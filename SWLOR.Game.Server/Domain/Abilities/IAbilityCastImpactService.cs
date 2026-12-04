using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The impact of a completed cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md).
    /// The cast completion part hands the impact to it; static callers reach the container's instance through <c>GameServices.AbilityCastImpact</c>.
    /// </summary>
    public interface IAbilityCastImpactService
    {
        /// <summary>Ends an activation: its state, its marker and its telegraphs, and resumes the attack when asked.</summary>
        void CancelActivation(uint activator, string activationId, List<string> activationTelegraphIds, uint resumeAttackTarget, bool resumeAttack);

        /// <summary>
        /// Executes the validated impact and resumes combat, reusing activation
        /// geometry so the impact cannot follow a target that dodged the warning.
        /// </summary>
        void ResolveActivationImpact(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            WeaponAbilityTraitActivation weaponTraits,
            string activationId,
            float abilityRecastDelay,
            uint resumeAttackTarget,
            List<string> activationTelegraphIds,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs);
    }
}
