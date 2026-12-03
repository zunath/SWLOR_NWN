using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Creatures
{
    /// <summary>
    /// The target selectors of the AI actions that read enmity or stealth. Static callers reach the container's instance of
    /// this interface through <c>GameServices.AITarget</c>. The selectors that need no service stay static on
    /// <see cref="AITargetService"/>.
    /// </summary>
    public interface IAITargetService
    {
        /// <summary>The enmity target when enough hostiles stand around it; a target hidden from the creature is never chosen.</summary>
        AITargetSelector HostileCluster(float radius, int minimumTargets);

        /// <summary>The enemy that an ally holds the most enmity toward, or the creature's own enmity target when none qualifies.</summary>
        AITargetSelector AllyAttacker(float maxRange = 10f);

        /// <summary>The selector an ability gets when its profile names none: by whether it is hostile, an area or needs a target.</summary>
        AITargetSelector InferDefault(FeatType feat, AbilityDetail ability);
    }
}
