using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The completion of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md).
    /// The cast commit part schedules it; static callers reach the container's instance through <c>GameServices.AbilityCastCompletion</c>.
    /// </summary>
    public interface IAbilityCastCompletionService
    {
        /// <summary>
        /// Completes or cancels a finished activation, retaining its marker snapshots
        /// for the impact footprint, including impacts with a separate delay.
        /// </summary>
        void CompleteActivation(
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
