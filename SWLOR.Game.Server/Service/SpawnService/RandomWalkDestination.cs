using System.Collections.Generic;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Service.SpawnService
{
    /// <summary>
    /// Picks where a randomly walking creature heads next: one of the area's random spawn points near it. The engine's
    /// own random walk ignores map edges, so creatures walked onto the edge line, hung over the void past it, or dropped
    /// off it. Spawn points already keep off the edges, out of unreachable pockets and out of No Spawn Zones.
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
        /// Farthest horizontal distance, in meters, searched for the nearest spawn point when none lies within
        /// <see cref="SearchRadius"/>, so a creature that strayed from them walks back toward them.
        /// </summary>
        public const float FallbackRadius = 30f;

        /// <summary>
        /// Indexes an area's spawn points by their cell in the bake lattice.
        /// </summary>
        /// <param name="points">The area's baked spawn points.</param>
        /// <param name="latticeStep">Distance, in meters, between neighbouring lattice points.</param>
        /// <returns>The points keyed by lattice cell.</returns>
        public static Dictionary<(int X, int Y), Vector3> BuildLattice(IEnumerable<Vector3> points, float latticeStep)
        {
            var lattice = new Dictionary<(int X, int Y), Vector3>();
            foreach (var point in points)
                lattice[Cell(point.X, point.Y, latticeStep)] = point;

            return lattice;
        }

        /// <summary>
        /// Picks a random spawn point between <see cref="MinimumDistance"/> and <see cref="SearchRadius"/> from the
        /// creature's position. With none in that range, picks the nearest spawn point within <see cref="FallbackRadius"/>.
        /// </summary>
        /// <param name="lattice">The area's spawn points from <see cref="BuildLattice"/>.</param>
        /// <param name="latticeStep">Distance, in meters, between neighbouring lattice points.</param>
        /// <param name="from">The creature's position.</param>
        /// <param name="nextIndex">Returns a random index below the given count.</param>
        /// <param name="destination">The chosen spawn point.</param>
        /// <returns>False when no spawn point lies within <see cref="FallbackRadius"/>.</returns>
        public static bool TryPick(IReadOnlyDictionary<(int X, int Y), Vector3> lattice, float latticeStep,
            Vector3 from, Func<int, int> nextIndex, out Vector3 destination)
        {
            var candidates = new List<Vector3>();
            var nearest = default(Vector3);
            var nearestDistanceSquared = float.MaxValue;
            var (centerX, centerY) = Cell(from.X, from.Y, latticeStep);
            var reach = (int)MathF.Ceiling(FallbackRadius / latticeStep);
            for (var x = centerX - reach; x <= centerX + reach; x++)
            {
                for (var y = centerY - reach; y <= centerY + reach; y++)
                {
                    if (!lattice.TryGetValue((x, y), out var point))
                        continue;

                    var dx = point.X - from.X;
                    var dy = point.Y - from.Y;
                    var distanceSquared = dx * dx + dy * dy;
                    if (distanceSquared > FallbackRadius * FallbackRadius)
                        continue;

                    if (distanceSquared >= MinimumDistance * MinimumDistance &&
                        distanceSquared <= SearchRadius * SearchRadius)
                        candidates.Add(point);

                    if (distanceSquared < nearestDistanceSquared)
                    {
                        nearest = point;
                        nearestDistanceSquared = distanceSquared;
                    }
                }
            }

            if (candidates.Count > 0)
            {
                destination = candidates[nextIndex(candidates.Count)];
                return true;
            }

            destination = nearest;
            return nearestDistanceSquared < float.MaxValue;
        }

        private static (int X, int Y) Cell(float x, float y, float latticeStep) =>
            ((int)MathF.Round(x / latticeStep), (int)MathF.Round(y / latticeStep));
    }
}
