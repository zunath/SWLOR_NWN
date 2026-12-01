namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Restoring a summoned droid from its controller: the saved equipment and items, the saved appearance, and the closing steps.
    /// <see cref="IDroidSpawnService"/> calls the three steps in order. Static callers reach the container's instance through <c>GameServices.DroidRestore</c>.
    /// </summary>
    public interface IDroidRestoreService
    {
        /// <summary>
        /// Restores the droid's saved equipment and carried items from its controller: equipment first, then the pending retries, then the
        /// carried items, returning the ones the droid cannot take. Saves the constructed droid.
        /// </summary>
        /// <param name="droid">The droid being summoned.</param>
        /// <param name="player">The owner.</param>
        /// <param name="controller">The controller item the droid is saved on.</param>
        /// <param name="constructedDroid">The constructed droid loaded from the controller; its saved items are updated in place.</param>
        void RestoreInventory(uint droid, uint player, uint controller, ConstructedDroid constructedDroid);

        /// <summary>
        /// Restores the droid's saved body parts, tint overrides, portrait and sound set; the first summon records the portrait and sound set.
        /// </summary>
        /// <param name="droid">The droid being summoned.</param>
        /// <param name="controller">The controller item the droid is saved on.</param>
        /// <param name="constructedDroid">The constructed droid loaded from the controller.</param>
        void RestoreAppearance(uint droid, uint controller, ConstructedDroid constructedDroid);

        /// <summary>
        /// Runs the spawn script, rebuilds the generated off hands, clears the spawning flag, saves the equipment snapshot and schedules the delayed heal.
        /// </summary>
        /// <param name="droid">The droid being summoned.</param>
        void FinishSpawn(uint droid);
    }
}
