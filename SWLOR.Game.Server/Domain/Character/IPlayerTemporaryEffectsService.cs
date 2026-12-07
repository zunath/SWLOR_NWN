using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The effects a player keeps for a session (the login ghost, the height and head scale, the movement rate) and the restore of the
    /// ghost and the crafting styles after a revive. Its handlers run on <see cref="PlayerTemporaryEffectsService"/>;
    /// <see cref="PlayerTemporaryEffectsService.ApplyCutsceneGhostToPlayer"/> reads no service and is static there. Static callers reach
    /// the container's instance of this interface through <c>GameServices.PlayerTemporaryEffects</c>.
    /// </summary>
    public interface IPlayerTemporaryEffectsService
    {
        /// <summary>Applies the effects a player keeps for a session when they enter the module.</summary>
        void ApplyTemporaryEffects();

        /// <summary>
        /// Death strips every effect; restores the login ghost and the crafting styles the player selected once the revive settles.
        /// Every revive (respawn, subdual, Resuscitation, a DM raise) calls this.
        /// </summary>
        void RestoreGhostAfterRevive(uint creature);

        /// <summary>
        /// When a hot reload has activated a new build: a player revived just before the reload gets the ghost and crafting styles the
        /// revive's restore (a closure the reload dropped) would have given back.
        /// </summary>
        void RestoreGhostForReload(IReadOnlyList<uint> players);
    }
}
