using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The use entry of an ability (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md): every feat,
    /// hotbar, quick cast and AI use of an ability starts here. Static callers reach the container's instance through
    /// <c>GameServices.AbilityUse</c>.
    /// </summary>
    public interface IAbilityUseService
    {
        /// <summary>
        /// Uses the ability registered for a feat: resolves its target, checks that the creature can use it, holds a hostile ability
        /// during the shared hostile ability delay, and queues a weapon ability or starts the cast. A refused use is recorded.
        /// </summary>
        /// <param name="activator">The creature using the ability.</param>
        /// <param name="target">The selected target.</param>
        /// <param name="feat">The feat of the ability.</param>
        /// <param name="targetLocation">The selected location.</param>
        /// <param name="skipNativeEvent">Skips the native feat event (the <c>feat_use_bef</c> handler's use).</param>
        /// <returns>true if the ability was used, queued or held; false if no ability is registered for the feat or it was refused.</returns>
        bool TryUseAbility(uint activator, uint target, FeatType feat, Location targetLocation, bool skipNativeEvent = false);

        /// <summary>
        /// Uses the ability of a quick cast alias on the target its automatic targeting picks: the caster for a support ability, the
        /// current enemy for a hostile one.
        /// </summary>
        /// <param name="player">The player character using the alias.</param>
        /// <param name="alias">The alias feat.</param>
        /// <param name="error">The refusal shown to the player, or empty.</param>
        /// <returns>What the use entry answers, or false when the alias was refused.</returns>
        bool TryCast(uint player, FeatType alias, out string error);
    }
}
