using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The presentation of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md).
    /// The cast start part calls it; static callers reach the container's instance through <c>GameServices.AbilityCastPresentation</c>.
    /// </summary>
    public interface IAbilityCastPresentationService
    {
        /// <summary>
        /// Plays the cast's animation, sound and effects and returns the ids of the targeting telegraphs it displayed.
        /// </summary>
        List<string> ProcessAnimationAndVisualEffects(uint activator, uint target, AbilityDetail ability, Location targetLocation, float delay);
    }
}
