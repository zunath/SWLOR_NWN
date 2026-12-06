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
        /// When a player removes a droid from the party, the droid gets despawned and the controller goes on cooldown.
        /// </summary>
        void RemoveAssociate();

        /// <summary>
        /// When a player enters space, the droid gets despawned without putting the controller on cooldown.
        /// </summary>
        void DespawnForSpace();

        /// <summary>
        /// Puts the droid away when its owner logs out; the controller cooldown is skipped once the restart warning has gone out.
        /// </summary>
        void DespawnForLogout(uint player);

        /// <summary>
        /// A droid's death event: returns the items it cannot keep, saves its snapshot and clears the summon.
        /// </summary>
        void DroidOnDeath();
    }
}
