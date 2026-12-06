namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// Standing Ovation's cooldown by player, which the Inspired effect checks and starts. Static callers reach the container's
    /// instance through <c>GameServices.StandingOvation</c>; a hot reload carries the cooldowns.
    /// </summary>
    public interface IStandingOvationService
    {
        /// <summary>When the player's last Standing Ovation went off, or null when none is remembered.</summary>
        DateTime? GetLastOvation(string playerId);

        /// <summary>
        /// Remembers that the player's Standing Ovation went off at <paramref name="now"/>, and forgets every cooldown that has
        /// run out by then.
        /// </summary>
        void RememberOvation(string playerId, DateTime now);
    }
}
