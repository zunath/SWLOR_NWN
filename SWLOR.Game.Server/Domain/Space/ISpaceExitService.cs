namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// A pilot leaving space: sent back inside the ship at login, space mode left, and the ship left in space as a creature. A
    /// part of <c>Space</c>.
    /// </summary>
    public interface ISpaceExitService
    {
        /// <summary>
        /// When a player enters the module, if they were piloting a ship, send them to the instance.
        /// Note that if the server rebooted since they logged off, the normal persistent locations script
        /// will take over and send them to the last dock they were at.
        /// </summary>
        void WarpPlayerInsideShip(uint player);

        /// <summary>
        /// Makes the player exit space mode which reverts the player's appearance, loads the character's hot bar, etc.
        /// </summary>
        /// <param name="player">The player exiting space mode.</param>
        void ExitSpaceMode(uint player);

        /// <summary>Leaves the player's ship in space as a creature at the player's location, or forgets it when the ship is docked.</summary>
        void CloneShip(uint player);
    }
}
