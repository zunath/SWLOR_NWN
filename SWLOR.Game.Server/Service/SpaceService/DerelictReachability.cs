using System.Collections.Generic;
using SWLOR.Game.Server.Service.SpawnService;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// Which walk points of a derelict interior boarders can walk to from where they arrive. The ship templates carry
    /// walkable ground no boarder reaches, such as the sunken floor beside the Throne Yacht's bridge, and an enemy,
    /// slicing terminal or strongbox placed there can never be fought or opened, and neither can one behind a locked
    /// door.
    /// </summary>
    public static class DerelictReachability
    {
        /// <summary>
        /// The eight neighbours and the knight's moves between them. A doorway centred between two lattice columns,
        /// like the Throne Yacht's bridge door, passes only a line through its middle, which no straight or diagonal
        /// lattice step draws.
        /// </summary>
        private static readonly (int X, int Y)[] _steps =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1),
            (1, 1), (1, -1), (-1, 1), (-1, -1),
            (1, 2), (2, 1), (2, -1), (1, -2),
            (-1, -2), (-2, -1), (-2, 1), (-1, 2),
        };

        /// <summary>
        /// The farthest, in lattice cells, the flood reaches past a cell it cannot step onto. A doorway has no walk
        /// point of its own when its frame leaves no standing room, so the flood walks through it to the cell beyond.
        /// </summary>
        private const int MaximumReach = 2;

        /// <summary>
        /// How close, in meters, a walk may pass a locked door's position before the door blocks it. The tile walkmesh
        /// runs through a doorway whether or not its door opens, and boarders carry no keys.
        /// </summary>
        public const float LockedDoorMeters = 1.5f;

        /// <summary>
        /// Returns true when the straight walk from <paramref name="from"/> to <paramref name="to"/> passes within
        /// <see cref="LockedDoorMeters"/> of a locked door, measured across the ground.
        /// </summary>
        /// <param name="from">The start of the walk.</param>
        /// <param name="to">The end of the walk.</param>
        /// <param name="lockedDoors">The positions of the area's locked doors.</param>
        public static bool CrossesLockedDoor(Vector3 from, Vector3 to, IReadOnlyList<Vector3> lockedDoors)
        {
            var dx = to.X - from.X;
            var dy = to.Y - from.Y;
            var lengthSquared = dx * dx + dy * dy;
            foreach (var door in lockedDoors)
            {
                var t = lengthSquared <= 0f
                    ? 0f
                    : Math.Clamp(((door.X - from.X) * dx + (door.Y - from.Y) * dy) / lengthSquared, 0f, 1f);
                var nearestX = from.X + dx * t - door.X;
                var nearestY = from.Y + dy * t - door.Y;
                if (nearestX * nearestX + nearestY * nearestY < LockedDoorMeters * LockedDoorMeters)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// How near, in meters, a reached walk point must be to a placeable for boarders to walk up to it from there.
        /// </summary>
        public const float UseMeters = 3f;

        /// <summary>
        /// How far, in meters, from a slicing terminal's centre boarders stand to use it: just outside its crate's
        /// walkmesh, 0.75 m square.
        /// </summary>
        public const float TerminalStandMeters = 1f;

        /// <summary>
        /// How far, in meters, from the strongbox's centre boarders stand to open it: just outside its crate's walkmesh,
        /// 1.53 m square.
        /// </summary>
        public const float StrongboxStandMeters = 1.5f;

        /// <summary>
        /// Returns true when boarders can walk up to a placeable standing at <paramref name="position"/>: from a reached
        /// walk point within <see cref="UseMeters"/> of it, a straight walk reaches the spot
        /// <paramref name="standMeters"/> short of it. The placeable covers the ground it stands on, so the walk stops
        /// beside it rather than at its centre.
        /// </summary>
        /// <param name="reachable">The reached walk points.</param>
        /// <param name="position">Where the placeable stands.</param>
        /// <param name="standMeters">How far from the placeable's centre boarders stand to use it.</param>
        /// <param name="canWalkStraight">Whether a creature can walk the straight line between two points.</param>
        public static bool CanWalkUpTo(IReadOnlyDictionary<(int X, int Y), Vector3> reachable, Vector3 position,
            float standMeters, Func<Vector3, Vector3, bool> canWalkStraight)
        {
            foreach (var point in reachable.Values)
            {
                var dx = position.X - point.X;
                var dy = position.Y - point.Y;
                var distance = MathF.Sqrt(dx * dx + dy * dy);
                if (distance > UseMeters)
                    continue;

                if (distance <= standMeters)
                    return true;

                var stand = new Vector3(position.X - dx / distance * standMeters, position.Y - dy / distance * standMeters, position.Z);
                if (canWalkStraight(point, stand))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Floods the walk point lattice from where boarders arrive: a cell joins when it is a walk point a creature can
        /// walk to in a straight line from a joined neighbour in any of the eight directions. When the neighbour cannot
        /// be stepped onto, the cell beyond it in that direction is tried, so a doorway too narrow for a walk point of
        /// its own still joins the rooms on either side. The flood starts from the walk points within two cells of the
        /// arrival that it can walk to in a straight line.
        /// </summary>
        /// <param name="latticeStep">Distance, in meters, between neighbouring lattice cells.</param>
        /// <param name="arrival">Where boarders arrive.</param>
        /// <param name="tryGetWalkPoint">Looks up a cell's walk point.</param>
        /// <param name="canWalkStraight">Returns true when nothing blocks the straight line between two points.</param>
        /// <returns>The reachable cells and their walk points; empty when no walk point lies beside the arrival.</returns>
        public static Dictionary<(int X, int Y), Vector3> FindReachablePoints(float latticeStep, Vector3 arrival,
            RandomWalkDestination.TryGetWalkPoint tryGetWalkPoint, Func<Vector3, Vector3, bool> canWalkStraight)
        {
            var reached = new Dictionary<(int X, int Y), Vector3>();
            var queue = new Queue<(int X, int Y)>();
            var arrivalX = (int)MathF.Round(arrival.X / latticeStep);
            var arrivalY = (int)MathF.Round(arrival.Y / latticeStep);
            for (var x = arrivalX - 2; x <= arrivalX + 2; x++)
            {
                for (var y = arrivalY - 2; y <= arrivalY + 2; y++)
                {
                    if (tryGetWalkPoint(x, y, out var point) && canWalkStraight(arrival, point))
                    {
                        reached[(x, y)] = point;
                        queue.Enqueue((x, y));
                    }
                }
            }

            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                var from = reached[cell];
                foreach (var (dx, dy) in _steps)
                {
                    for (var reach = 1; reach <= MaximumReach; reach++)
                    {
                        var next = (cell.X + dx * reach, cell.Y + dy * reach);
                        if (reached.ContainsKey(next))
                            break;

                        if (!tryGetWalkPoint(next.Item1, next.Item2, out var point) || !canWalkStraight(from, point))
                            continue;

                        reached[next] = point;
                        queue.Enqueue(next);
                        break;
                    }
                }
            }

            return reached;
        }

        /// <summary>
        /// Returns true when boarders can walk to the position: the walk point of its nearest lattice cell was reached,
        /// and the position is that walk point or a straight walk from it.
        /// </summary>
        /// <param name="reachable">The reachable walk points, from <see cref="FindReachablePoints"/>.</param>
        /// <param name="latticeStep">Distance, in meters, between neighbouring lattice cells.</param>
        /// <param name="position">The position to test.</param>
        /// <param name="canWalkStraight">Returns true when nothing blocks the straight line between two points.</param>
        public static bool IsReachable(IReadOnlyDictionary<(int X, int Y), Vector3> reachable, float latticeStep,
            Vector3 position, Func<Vector3, Vector3, bool> canWalkStraight)
        {
            var cell = ((int)MathF.Round(position.X / latticeStep), (int)MathF.Round(position.Y / latticeStep));
            if (!reachable.TryGetValue(cell, out var point))
                return false;

            return Vector3.DistanceSquared(point, position) < 0.01f || canWalkStraight(point, position);
        }
    }
}
