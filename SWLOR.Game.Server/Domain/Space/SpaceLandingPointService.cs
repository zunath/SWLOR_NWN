using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.World;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The landing points a ship can dock at, by planet (a part of <c>Space</c>): the module's dock waypoints, given their ids at
    /// boot and registered as NPC docks, and the docks of the player starports, which the starport layout registers when a starport
    /// loads (and adopts on a hot reload) and the structure actions remove when one is picked up. Reaches no other part of
    /// <c>Space</c>; the planet service tells which planet an area belongs to.
    /// </summary>
    public class SpaceLandingPointService : ISpaceLandingPointService
    {
        // NPC docks (the rerun LoadLandingPoints) and player starports (the property adoption) come back under the ids their
        // waypoints carry; the starports load after boot, so these are compared with the old build's, not the boot's.
        [ReloadState(ReloadStateKind.Adopted)]
        private readonly Dictionary<PlanetType, Dictionary<string, ShipDockPoint>> _dockPoints = new();

        private readonly IPlanetService _planet;

        public SpaceLandingPointService(IPlanetService planet)
        {
            _planet = planet;
        }

        /// <summary>
        /// When the module loads, before <see cref="LoadLandingPoints"/>: gives each dock waypoint of a recognized planet
        /// whose id is not registered yet a new id (a new GUID in its STARSHIP_DOCKPOINT_ID local, replacing any earlier
        /// one), as <see cref="RegisterLandingPoint"/> does for an NPC dock. Boot only: ships and properties hold these ids.
        /// </summary>
        [BootPhase(BootReload.BootOnly, NothingToAdopt = "The dock waypoints keep the ids it gave them: the rerun LoadLandingPoints registers them, and the property adoption registers the starport docks under theirs.")]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void AssignLandingPointIds()
        {
            foreach (var waypoint in GetDockWaypoints())
            {
                var area = GetArea(waypoint);
                var dockPointId = GetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
                var planet = _planet.GetPlanetType(area);

                // Only waypoints in recognized planets are tracked.
                if (planet == PlanetType.Invalid)
                    continue;

                if (!string.IsNullOrWhiteSpace(dockPointId))
                {
                    if (_dockPoints.TryGetValue(planet, out var dockPoints) && dockPoints.ContainsKey(dockPointId))
                        continue;

                    DeleteLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
                }

                SetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID", Guid.NewGuid().ToString());
            }
        }

        /// <summary>
        /// When the module loads, right after <see cref="AssignLandingPointIds"/>: registers each dock waypoint of a
        /// recognized planet as an NPC landing point under the id it carries, unless that id is registered already. It only
        /// reads the world, so a hot reload runs it again and finds the ids the boot gave the waypoints.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void LoadLandingPoints()
        {
            foreach (var waypoint in GetDockWaypoints())
            {
                var area = GetArea(waypoint);
                var dockPointId = GetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
                var planet = _planet.GetPlanetType(area);

                // Only waypoints in recognized planets are tracked.
                if (planet == PlanetType.Invalid)
                    continue;

                if (!_dockPoints.ContainsKey(planet))
                    _dockPoints[planet] = new Dictionary<string, ShipDockPoint>();

                if (string.IsNullOrWhiteSpace(dockPointId) || _dockPoints[planet].ContainsKey(dockPointId))
                    continue;

                _dockPoints[planet][dockPointId] = new ShipDockPoint
                {
                    Location = GetLocation(waypoint),
                    Name = GetName(waypoint),
                    PropertyId = string.Empty,
                    IsNPC = true
                };
            }
        }

        /// <summary>The dock waypoints of the module (tag STARSHIP_DOCKPOINT), in the engine's order.</summary>
        private static List<uint> GetDockWaypoints()
        {
            var waypoints = new List<uint>();
            var count = 0;
            var waypoint = GetObjectByTag("STARSHIP_DOCKPOINT", count);

            while (GetIsObjectValid(waypoint))
            {
                waypoints.Add(waypoint);

                count++;
                waypoint = GetObjectByTag("STARSHIP_DOCKPOINT", count);
            }

            return waypoints;
        }

        /// <summary>
        /// Registers a waypoint as a landing point.
        /// Once added, this location will become available for players to land at.
        /// </summary>
        /// <param name="waypoint">The waypoint to register.</param>
        /// <param name="area">The area to use for registration.</param>
        /// <param name="isNPC">If true, will be marked as an NPC dock. Otherwise will be marked as a PC dock.</param>
        /// <param name="propertyId">If specified, references the world property Id of this landing point.</param>
        public void RegisterLandingPoint(uint waypoint, uint area, bool isNPC, string propertyId)
        {
            var dockPointId = GetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
            var planet = _planet.GetPlanetType(area);

            // Only waypoints in recognized planets are tracked.
            if (planet == PlanetType.Invalid)
                return;

            if (!_dockPoints.ContainsKey(planet))
                _dockPoints[planet] = new Dictionary<string, ShipDockPoint>();

            if (!string.IsNullOrWhiteSpace(dockPointId))
            {
                if (_dockPoints[planet].ContainsKey(dockPointId))
                    return;

                DeleteLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
            }

            if (!isNPC && !string.IsNullOrWhiteSpace(propertyId))
                RemoveLandingPointByPropertyId(propertyId);

            dockPointId = Guid.NewGuid().ToString();
            var dockPoint = new ShipDockPoint
            {
                Location = GetLocation(waypoint),
                Name = string.IsNullOrWhiteSpace(propertyId) ? GetName(waypoint) : string.Empty,
                PropertyId = propertyId,
                IsNPC = isNPC
            };

            _dockPoints[planet][dockPointId] = dockPoint;

            SetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID", dockPointId);
        }

        /// <summary>
        /// On a hot reload: registers a landing point the old build registered (<see cref="RegisterLandingPoint"/>) under the id
        /// its waypoint already carries. It never gives the waypoint a new id; a waypoint without one is left out.
        /// </summary>
        /// <param name="waypoint">The dock waypoint.</param>
        /// <param name="area">The area whose planet the dock belongs to.</param>
        /// <param name="isNPC">If true, the dock is an NPC dock; otherwise a player's.</param>
        /// <param name="propertyId">The world property Id of the dock, if any.</param>
        public void AdoptLandingPoint(uint waypoint, uint area, bool isNPC, string propertyId)
        {
            var dockPointId = GetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
            var planet = _planet.GetPlanetType(area);
            if (planet == PlanetType.Invalid || string.IsNullOrWhiteSpace(dockPointId))
                return;

            if (!_dockPoints.ContainsKey(planet))
                _dockPoints[planet] = new Dictionary<string, ShipDockPoint>();

            _dockPoints[planet][dockPointId] = new ShipDockPoint
            {
                Location = GetLocation(waypoint),
                Name = string.IsNullOrWhiteSpace(propertyId) ? GetName(waypoint) : string.Empty,
                PropertyId = propertyId,
                IsNPC = isNPC
            };
        }

        /// <summary>
        /// Removes a waypoint from the landing point registration.
        /// Once removed, this location will no longer be available to land at.
        /// </summary>
        /// <param name="waypoint">The waypoint to remove.</param>
        /// <param name="cityArea">The area to remove from.</param>
        public void RemoveLandingPoint(uint waypoint, uint cityArea)
        {
            var planet = _planet.GetPlanetType(cityArea);

            // Only waypoints in recognized planets are tracked.
            if (planet == PlanetType.Invalid)
                return;

            var dockPointId = GetLocalString(waypoint, "STARSHIP_DOCKPOINT_ID");
            if (_dockPoints.ContainsKey(planet) &&
                _dockPoints[planet].ContainsKey(dockPointId))
            {
                _dockPoints[planet].Remove(dockPointId);
            }
        }

        /// <summary>
        /// Removes a player starport landing point by its property Id.
        /// </summary>
        /// <param name="propertyId">The property Id to remove.</param>
        public void RemoveLandingPointByPropertyId(string propertyId)
        {
            if (string.IsNullOrWhiteSpace(propertyId))
                return;

            foreach (var planet in _dockPoints.Keys.ToList())
            {
                var dockPointIds = _dockPoints[planet]
                    .Where(x => x.Value.PropertyId == propertyId)
                    .Select(x => x.Key)
                    .ToList();

                foreach (var dockPointId in dockPointIds)
                {
                    _dockPoints[planet].Remove(dockPointId);
                }
            }
        }

        /// <summary>
        /// Retrieves all of the registered dock points for a given planet.
        /// </summary>
        /// <param name="planetType">The planet to search.</param>
        /// <returns>A dictionary of dock points.</returns>
        public Dictionary<string, ShipDockPoint> GetDockPointsByPlanet(PlanetType planetType)
        {
            if (!_dockPoints.ContainsKey(planetType))
                return new Dictionary<string, ShipDockPoint>();

            return _dockPoints[planetType].ToDictionary(x => x.Key, y => y.Value);
        }
    }
}
