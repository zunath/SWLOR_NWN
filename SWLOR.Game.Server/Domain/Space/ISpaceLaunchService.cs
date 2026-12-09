namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The launch of a player ship from its computer and the pending launch until the pilot arrives in space, the ship's saved
    /// position, the target cleared on leaving an area, the ship clone left at logout and the emergency exit. A part of
    /// <c>Space</c>.
    /// </summary>
    public interface ISpaceLaunchService
    {
        void ExitServer();

        void UpdateSpacePosition();

        void ClearTargetOnAreaExit();

        void UseShipComputer();

        /// <summary>
        /// Performs an emergency exit on a ship.
        /// This will send the ship back to the last place it docked if there are no players in the property
        /// and no one is currently piloting the ship.
        /// </summary>
        /// <param name="instance">The area instance</param>
        void PerformEmergencyExit(uint instance);

        /// <summary>Forgets a player's pending launch (a pilot who dies before the jump lands), so the arrival does not enter space mode.</summary>
        void ForgetPendingLaunch(uint player);
    }
}
