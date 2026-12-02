using System.Collections.Generic;
using System.Numerics;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// The baked walkable locations of every area. Static callers reach the container's instance through
    /// <c>GameServices.Walkmesh</c>; the event handlers are on <see cref="WalkmeshService"/>.
    /// </summary>
    public interface IWalkmeshService
    {
        /// <summary>
        /// When the module content changes, rerun the baking process.
        /// </summary>
        void LoadWalkmeshes();

        /// <summary>
        /// When the module loads, retrieve the list of walkable locations from the database.
        /// These locations can be used to spawn objects randomly throughout an area.
        /// This only runs if the module content has NOT changed since the last run.
        /// </summary>
        void RetrieveWalkmeshes();

        /// <summary>
        /// Retrieves a random location from the walkmeshes in an area.
        /// </summary>
        /// <param name="area">The area to retrieve a random location for.</param>
        /// <returns>A random location within an area.</returns>
        Location GetRandomLocation(uint area);

        /// <summary>
        /// Retrieves a random location for a randomly placed placeable (resource node, terminal). These points also
        /// leave room to walk around the placeable. An area without such points falls back to
        /// <see cref="GetRandomLocation"/>.
        /// </summary>
        /// <param name="area">The area to retrieve a random location for.</param>
        /// <returns>A random location within an area.</returns>
        Location GetRandomPlaceableLocation(uint area);

        /// <summary>
        /// Returns the baked points of an area where a placeable leaves room to be walked around.
        /// </summary>
        /// <param name="area">The area to retrieve the points for.</param>
        /// <returns>The subset of the area's random spawn points that suit placeables.</returns>
        IReadOnlyList<Vector3> GetPlaceableSpawnPoints(uint area);

        /// <summary>
        /// Queues a random walk for the calling creature: a move to a random walk point near it (see
        /// <see cref="RandomWalkDestination"/>). With no walk point in range the creature stays put.
        /// </summary>
        /// <param name="returnsHome">True when the creature has the return-home AI flag, which limits its walk to its leash.</param>
        void ActionRandomWalkInBounds(bool returnsHome);

        /// <summary>
        /// Creates a grid that samples an area's tile walkmesh on demand, for <see cref="CanWalkStraight"/>.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <returns>The grid; it keeps its samples, so reuse it for lines near each other.</returns>
        WalkableGrid CreateWalkGrid(uint area);

        /// <summary>
        /// Returns true when a creature can walk the straight line between two points.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="grid">A grid from <see cref="CreateWalkGrid"/> for the same area.</param>
        /// <param name="from">The start of the line.</param>
        /// <param name="to">The end of the line.</param>
        /// <returns>True when nothing blocks the line.</returns>
        bool CanWalkStraight(uint area, WalkableGrid grid, Vector3 from, Vector3 to);

        /// <summary>
        /// Returns the No Spawn Zones containing a position, as a bit per zone.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="position">The position.</param>
        /// <returns>The zones containing the position.</returns>
        ulong GetNoSpawnZonesAt(uint area, Vector3 position);

        /// <summary>
        /// Returns the walk point of a spawn bake lattice cell for a walker.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="cellX">The cell's column (meters divided by the bake step).</param>
        /// <param name="cellY">The cell's row.</param>
        /// <param name="allowedZones">The No Spawn Zones the walker spawned in, from <see cref="GetNoSpawnZonesAt"/>.</param>
        /// <param name="point">The walk point, on the ground.</param>
        /// <returns>False when the cell is no walk point for this walker.</returns>
        bool TryGetWalkPoint(uint area, int cellX, int cellY, ulong allowedZones, out Vector3 point);
    }
}
