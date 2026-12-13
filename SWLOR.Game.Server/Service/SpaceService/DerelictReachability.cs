using System.Collections.Generic;
using SWLOR.Game.Server.Service.SpawnService;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// Which walk points of a derelict interior boarders can walk to from where they arrive. The ship templates carry
    /// walkable ground no boarder reaches, such as the sunken floor beside the Throne Yacht's bridge, and an enemy,
    /// slicing terminal or strongbox placed there can never be fought or opened, and neither can one behind a locked
    /// door. Rooms behind doors boarders can open still count.
    /// </summary>
    public static class DerelictReachability
    {
        private static readonly (int X, int Y)[] _steps =
        {
            (1, 0), (-1, 0), (0, 1), (0, -1),
            (1, 1), (1, -1), (-1, 1), (-1, -1),
        };

        /// <summary>
        /// The farthest, in lattice cells, the flood reaches past a cell it cannot step onto. A doorway has no walk
        /// point of its own when its frame leaves no standing room, so the flood walks through it to the cell beyond.
        /// </summary>
        private const int MaximumReach = 2;

        /// <summary>
        /// How close, in meters, a walk may pass a door's position before it counts as walking through the doorway.
        /// </summary>
        public const float DoorMeters = 1.5f;

        /// <summary>
        /// How far, in meters, the placeables a boarding sets (dressing, slicing terminals, the strongbox) stand from every
        /// door, so none blocks a doorway the flood walks through.
        /// </summary>
        public const float PlaceableDoorMeters = 3f;

        /// <summary>
        /// Returns true when boarders walk straight from <paramref name="from"/> to <paramref name="to"/>. They carry no
        /// keys, so a locked door is a wall, though the tile walkmesh runs through its doorway. A closed door they open,
        /// but the engine's straight-walk test counts its walkmesh as a wall, so a walk through its doorway is judged by
        /// the ground alone; every other walk by the full test.
        /// </summary>
        /// <param name="from">The start of the walk.</param>
        /// <param name="to">The end of the walk.</param>
        /// <param name="lockedDoors">The positions of the area's locked doors.</param>
        /// <param name="openableDoors">The positions of the area's doors boarders can open.</param>
        /// <param name="groundCarries">Whether the tile walkmesh alone carries the walk.</param>
        /// <param name="canWalkStraight">Whether the full straight-walk test passes.</param>
        public static bool CanBoardersWalk(Vector3 from, Vector3 to, IReadOnlyList<Vector3> lockedDoors,
            IReadOnlyList<Vector3> openableDoors, Func<Vector3, Vector3, bool> groundCarries,
            Func<Vector3, Vector3, bool> canWalkStraight)
        {
            if (IsNearAnyDoor(from, to, lockedDoors, DoorMeters))
                return false;

            return IsNearAnyDoor(from, to, openableDoors, DoorMeters)
                ? groundCarries(from, to)
                : canWalkStraight(from, to);
        }

        /// <summary>
        /// Returns true when the straight walk from <paramref name="from"/> to <paramref name="to"/> passes within
        /// <paramref name="meters"/> of one of the <paramref name="doors"/>, measured across the ground. A walk of no
        /// length tests the one point.
        /// </summary>
        /// <param name="from">The start of the walk.</param>
        /// <param name="to">The end of the walk.</param>
        /// <param name="doors">The door positions.</param>
        /// <param name="meters">The distance.</param>
        public static bool IsNearAnyDoor(Vector3 from, Vector3 to, IReadOnlyList<Vector3> doors, float meters)
        {
            var dx = to.X - from.X;
            var dy = to.Y - from.Y;
            var lengthSquared = dx * dx + dy * dy;
            foreach (var door in doors)
            {
                var t = lengthSquared <= 0f
                    ? 0f
                    : Math.Clamp(((door.X - from.X) * dx + (door.Y - from.Y) * dy) / lengthSquared, 0f, 1f);
                var nearestX = from.X + dx * t - door.X;
                var nearestY = from.Y + dy * t - door.Y;
                if (nearestX * nearestX + nearestY * nearestY < meters * meters)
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
