using System.Collections.Generic;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Service.SpawnService
{
    /// <summary>
    /// Picks where a randomly walking creature heads next: a walk point on the spawn bake's lattice near it. The
    /// engine's own random walk ignores map edges, so creatures walked onto the edge line, hung over the void past it,
    /// or dropped off it. Walk points follow the spawn bake's rules except its distance from objects: they keep off the
    /// area edges, stand on walkable ground with room to stand, and lie outside No Spawn Zones.
    /// </summary>
    public static class RandomWalkDestination
    {
        /// <summary>
        /// Farthest horizontal distance, in meters, a creature walks in one go.
        /// </summary>
        public const float SearchRadius = 10f;

        /// <summary>
        /// Nearest horizontal distance, in meters, a destination may be, so the creature visibly moves.
        /// </summary>
        public const float MinimumDistance = 2f;

        /// <summary>
        /// Looks up the walk point of a lattice cell.
        /// </summary>
        /// <param name="cellX">The cell's column (meters divided by the lattice step).</param>
        /// <param name="cellY">The cell's row.</param>
        /// <param name="point">The walk point, on the ground.</param>
        /// <returns>False when the cell is no walk point.</returns>
        public delegate bool TryGetWalkPoint(int cellX, int cellY, out Vector3 point);

        /// <summary>
        /// Picks a random walk point between <see cref="MinimumDistance"/> and <see cref="SearchRadius"/> from the
        /// creature's position, trying cells in random order until one is a walk point the creature can walk to in a
        /// straight line. A walk point behind an obstacle is taken only when no straight walk is left: the engine
        /// routes such a walk around the obstacle, and around a rock on a map edge that path runs along the edge line.
        /// </summary>
        /// <param name="latticeStep">Distance, in meters, between neighbouring lattice cells.</param>
        /// <param name="from">The creature's position.</param>
        /// <param name="nextIndex">Returns a random index below the given count.</param>
        /// <param name="tryGetWalkPoint">Looks up a cell's walk point.</param>
        /// <param name="destination">The chosen walk point.</param>
        /// <param name="leashCenter">For a creature that returns home, its home; walk points farther from it than
        /// <paramref name="leashRadius"/> are skipped, so a walk never ends outside the leash.</param>
        /// <param name="leashRadius">The home leash radius, in meters.</param>
        /// <param name="canWalkStraight">Returns true when nothing blocks the straight line between two points; when
        /// omitted, every walk point counts as a straight walk.</param>
        /// <returns>False when no walk point lies in range; the creature then stays put.</returns>
        public static bool TryPick(float latticeStep, Vector3 from, Func<int, int> nextIndex,
            TryGetWalkPoint tryGetWalkPoint, out Vector3 destination, Vector3? leashCenter = null, float leashRadius = 0f,
            Func<Vector3, Vector3, bool> canWalkStraight = null)
        {
            var cells = new List<(int X, int Y)>();
            var reach = (int)MathF.Ceiling(SearchRadius / latticeStep);
            var centerX = (int)MathF.Round(from.X / latticeStep);
            var centerY = (int)MathF.Round(from.Y / latticeStep);
            for (var x = centerX - reach; x <= centerX + reach; x++)
            {
                for (var y = centerY - reach; y <= centerY + reach; y++)
                {
                    var dx = x * latticeStep - from.X;
                    var dy = y * latticeStep - from.Y;
                    var distanceSquared = dx * dx + dy * dy;
                    if (distanceSquared >= MinimumDistance * MinimumDistance &&
                        distanceSquared <= SearchRadius * SearchRadius)
                        cells.Add((x, y));
                }
            }

            Vector3? roundabout = null;
            while (cells.Count > 0)
            {
                var index = nextIndex(cells.Count);
                var (x, y) = cells[index];
                if (tryGetWalkPoint(x, y, out destination) &&
                    (leashCenter == null || Vector3.Distance(destination, leashCenter.Value) <= leashRadius))
                {
                    if (canWalkStraight == null || canWalkStraight(from, destination))
                        return true;
                    roundabout ??= destination;
                }

                cells[index] = cells[^1];
                cells.RemoveAt(cells.Count - 1);
            }

            destination = roundabout ?? default;
            return roundabout.HasValue;
        }
    }
}
