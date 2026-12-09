using System.Collections.Generic;
using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The landing points a ship can dock at: the dock waypoints of the planets, registered when the module loads, and the docks of
    /// the player starports, registered and removed as the starports load and are picked up. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceLandingPointService
    {
        /// <summary>
        /// At boot, before <see cref="LoadLandingPoints"/>: gives each dock waypoint of a recognized planet whose id is not
        /// registered a new id.
        /// </summary>
        void AssignLandingPointIds();

        /// <summary>
        /// Registers each dock waypoint of a recognized planet as an NPC landing point under the id it carries. Writes
        /// nothing; a hot reload runs it again.
        /// </summary>
        void LoadLandingPoints();

        /// <summary>
        /// Registers a waypoint as a landing point.
        /// Once added, this location will become available for players to land at.
        /// </summary>
        /// <param name="waypoint">The waypoint to register.</param>
        /// <param name="area">The area to use for registration.</param>
        /// <param name="isNPC">If true, will be marked as an NPC dock. Otherwise will be marked as a PC dock.</param>
        /// <param name="propertyId">If specified, references the world property Id of this landing point.</param>
        void RegisterLandingPoint(uint waypoint, uint area, bool isNPC, string propertyId);

        /// <summary>
        /// On a hot reload: registers a landing point under the id its waypoint already carries, never a new one.
        /// </summary>
        /// <param name="waypoint">The dock waypoint.</param>
        /// <param name="area">The area whose planet the dock belongs to.</param>
        /// <param name="isNPC">If true, the dock is an NPC dock; otherwise a player's.</param>
        /// <param name="propertyId">The world property Id of the dock, if any.</param>
        void AdoptLandingPoint(uint waypoint, uint area, bool isNPC, string propertyId);

        /// <summary>
        /// Removes a waypoint from the landing point registration.
        /// Once removed, this location will no longer be available to land at.
        /// </summary>
        /// <param name="waypoint">The waypoint to remove.</param>
        /// <param name="cityArea">The area to remove from.</param>
        void RemoveLandingPoint(uint waypoint, uint cityArea);

        /// <summary>
        /// Removes a player starport landing point by its property Id.
        /// </summary>
        /// <param name="propertyId">The property Id to remove.</param>
        void RemoveLandingPointByPropertyId(string propertyId);

        /// <summary>
        /// Retrieves all of the registered dock points for a given planet.
        /// </summary>
        /// <param name="planetType">The planet to search.</param>
        /// <returns>A dictionary of dock points.</returns>
        Dictionary<string, ShipDockPoint> GetDockPointsByPlanet(PlanetType planetType);
    }
}
