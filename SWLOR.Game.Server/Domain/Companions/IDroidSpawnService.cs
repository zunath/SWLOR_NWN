namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Summoning a droid from its controller item. Static callers reach the container's instance through <c>GameServices.DroidSpawn</c>.
    /// </summary>
    public interface IDroidSpawnService
    {
        /// <summary>
        /// Spawns a droid NPC based on details found on the controller item.
        /// </summary>
        /// <param name="player">The player spawning the droid.</param>
        /// <param name="controller">The controller item</param>
        void SpawnDroid(uint player, uint controller);
    }
}
