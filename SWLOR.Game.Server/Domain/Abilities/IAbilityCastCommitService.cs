using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The commit of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md).
    /// The cast start part hands the cast to it; static callers reach the container's instance through <c>GameServices.AbilityCastCommit</c>.
    /// </summary>
    public interface IAbilityCastCommitService
    {
        /// <summary>
        /// Runs the rest of a cast the start part began: the activation action, the channel's up-front impact, the busy state
        /// and the delayed completion. <paramref name="weaponTraits"/> is the snapshot the start part captured.
        /// </summary>
        void CommitActivation(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            WeaponAbilityTraitActivation weaponTraits,
            string activationId,
            float activationDelay,
            float recastDelay,
            Vector3 position,
            uint resumeAttackTarget,
            List<string> activationTelegraphIds,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs);
    }
}
