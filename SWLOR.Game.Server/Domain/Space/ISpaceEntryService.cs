using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// A pilot entering space: the login handler that takes a pilot out of space and puts the ship's module feat texts back, and
    /// space mode itself. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceEntryService
    {
        void EnterServer();

        /// <summary>
        /// Makes the player enter space mode which changes the player's appearance, loads the ship's hot bar, etc.
        /// </summary>
        /// <param name="player">The player entering space mode.</param>
        /// <param name="shipId">The Id of the ship to enter space with.</param>
        /// <param name="pilotLocation">The interior location where the Pilot clone should remain.</param>
        void EnterSpaceMode(uint player, string shipId, Location pilotLocation);
    }
}
