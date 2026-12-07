namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The moment a player starts dying, a part of <see cref="IDeathService"/>; the death and the respawn stay on the death service.</summary>
    public interface IDeathDyingService
    {
        /// <summary>
        /// When a player starts dying, a fatal blow that can be survived is survived; any other leaves them dead.
        /// </summary>
        void OnPlayerDying();
    }
}
