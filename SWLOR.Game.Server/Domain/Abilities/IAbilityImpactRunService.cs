using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The impact of an ability and its sound (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md). The cast parts call it; static callers reach the container's instance through <c>GameServices.AbilityImpactRun</c>.
    /// </summary>
    public interface IAbilityImpactRunService
    {
        /// <summary>Plays an ability's sound for the activator and the players near it, unless the activator is hidden.</summary>
        void PlayAbilitySound(uint activator, string soundResref);

        /// <summary>
        /// Runs an ability's impact with its activation-marker snapshots, applies completion
        /// effects, and releases impact tracking and stamina context even if execution fails.
        /// </summary>
        void ExecuteAbilityImpact(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs = null,
            WeaponAbilityTraitActivation weaponTraits = null);
    }
}
