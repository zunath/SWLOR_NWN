
namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>Player death and respawn; the moment a player starts dying is in <see cref="IDeathDyingService"/>, and the respawn point, location and penalties are in <see cref="IDeathRespawnService"/>.</summary>
    public interface IDeathService
    {
        /// <summary>
        /// Handles resetting a player's standard faction reputations and displaying the respawn pop-up menu.
        /// </summary>
        void OnPlayerDeath();

        /// <summary>
        /// Handles setting player's HP, FP, and STM to half of maximum,
        /// applies penalties for death, and teleports him or her to their home point.
        /// </summary>
        void OnPlayerRespawn();
    }
}
