namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Despawning a droid when its owner leaves, enters space or removes it, and its death. Static callers reach the container's instance
    /// through <c>GameServices.DroidDespawn</c>.
    /// </summary>
    public interface IDroidDespawnService
    {
        /// <summary>
        /// When a player leaves the server, any droids they have actives are despawned.
        /// </summary>
        void OnPlayerExit();

        /// <summary>
        /// When a player enters space or forcefully removes a droid from the party, the droid gets despawned.
        /// </summary>
        void RemoveAssociate();

        /// <summary>
        /// A droid's death event: returns the items it cannot keep, saves its snapshot and clears the summon.
        /// </summary>
        void DroidOnDeath();
    }
}
