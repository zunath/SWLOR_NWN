namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Told when a player dies, in the death handler, after the queued ability is cleared and before the standing and status effects
    /// are. Combat owns the interface and a service that keeps state about deaths implements it (the revive rules record who dealt
    /// the killing blow); the death service takes every implementation, so an implementation must not need the death service.
    /// </summary>
    public interface IPlayerDeathListener
    {
        /// <summary>The player died; <paramref name="killer"/> is the last hostile actor.</summary>
        void OnPlayerDied(uint deceased, uint killer);
    }
}
