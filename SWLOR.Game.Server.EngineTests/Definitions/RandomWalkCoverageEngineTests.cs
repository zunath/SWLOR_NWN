using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AIService;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.NWN.API.NWScript.Enum.Area;
using NWNXLib = NWN.Native.API.NWNXLib;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class RandomWalkCoverageEngineTests
    {
        private const float LatticeStep = 2f;
        // A walker needs this many walk points within reach, hopping at most one walk at a time, to wander visibly.
        private const int MinimumWanderPoints = 5;
        // A spawn point whose surrounding ground (flooded in half-metre steps, as the reachability tests do) covers less
        // than this is a terrain pocket: the engine's own random walk was boxed in there too, so it is no regression.
        private const int TerrainPocketCells = 400;
        private const float FloodCellMeters = 0.5f;
        private const float FloodMaxRise = 0.4f;
        // A few random spawn points sit where the walk rules hem them in although the ground goes on (a map corner, the
        // edge of a camp's No Spawn Zone, a narrow Deep Mountains ledge inside a leashed walker's 15 m home radius); a
        // creature spawned there shuffles between a few points. The worst area, viscaradeepmount, has 9 of 7,865.
        // Waypoint walkers, which builders place to roam, get no allowance.
        private const float WalkLimitedAllowance = 0.002f;

        /// <summary>
        /// Random walks head for nearby walk points (<see cref="RandomWalkDestination"/>) instead of the engine's random
        /// walk, so a random-walking spawn needs walk points around where it appears. Checks every spawn location of
        /// every spawn table with a random walker: the fixed waypoints, and every baked point of areas whose spawns
        /// appear at random.
        /// </summary>
        [EngineTest("Random walkers have walk points to wander between", Category = "SpawnReachability", TimeoutSeconds = 900f)]
        public static async Task RandomWalkersHaveWalkPointsToWanderBetween(EngineTestContext ctx)
        {
            var spawnType = typeof(Spawn);
            var tables = (Dictionary<string, SpawnTable>)spawnType
                .GetField("_spawnTables", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            var details = ((IDictionary)spawnType
                .GetField("_spawns", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Values.Cast<object>().ToList();
            var baked = (Dictionary<string, List<Vector3>>)typeof(Walkmesh)
                .GetField("_walkmeshesByArea", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

            var walkerTables = tables.Where(t => t.Value.Spawns.Any(s => s.AIFlags.HasFlag(AIFlag.RandomWalk)))
                .Select(t => t.Key).ToHashSet();
            ctx.Assert(walkerTables.Count > 20, $"spawn tables with random walkers were found ({walkerTables.Count})");
            // Walkers that return home only walk to points inside their leash around where they spawned. A table that
            // mixes leashed and free walkers is checked with the leash, the stricter of the two.
            var leashedTables = tables.Where(t => t.Value.Spawns.Any(s =>
                    s.AIFlags.HasFlag(AIFlag.RandomWalk) && s.AIFlags.HasFlag(AIFlag.ReturnHome)))
                .Select(t => t.Key).ToHashSet();

            // Starts per area: (position, label, leashed).
            var starts = new Dictionary<string, List<(Vector3 Position, string Label, bool Leashed)>>();
            var randomAreas = new Dictionary<string, bool>();
            foreach (var detail in details)
            {
                T Get<T>(string name) => (T)detail.GetType().GetProperty(name)!.GetValue(detail)!;
                var tableId = Get<string>("SpawnTableId");
                if (string.IsNullOrEmpty(tableId) || !walkerTables.Contains(tableId))
                    continue;

                var resref = GetResRef(Get<uint>("Area"));
                var leashed = leashedTables.Contains(tableId);
                if (Get<bool>("UseRandomSpawnLocation"))
                {
                    randomAreas[resref] = randomAreas.GetValueOrDefault(resref) || leashed;
                    continue;
                }

                if (!starts.TryGetValue(resref, out var list))
                    starts[resref] = list = new List<(Vector3, string, bool)>();
                list.Add((new Vector3(Get<float>("X"), Get<float>("Y"), Get<float>("Z")), $"waypoint {tableId}", leashed));
            }

            foreach (var (resref, leashed) in randomAreas)
            {
                if (!starts.TryGetValue(resref, out var list))
                    starts[resref] = list = new List<(Vector3, string, bool)>();
                if (baked.TryGetValue(resref, out var points))
                    list.AddRange(points.Select(p => (p, "random point", leashed)));
            }

            var failures = new List<string>();
            var checkedStarts = 0;
            var areaCount = 0;
            var areasByResref = new Dictionary<string, uint>();
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
                areasByResref.TryAdd(GetResRef(area), area);

            foreach (var (resref, list) in starts.OrderBy(s => s.Key))
            {
                var area = areasByResref[resref];
                var stuck = new List<(string Line, Vector3 Position)>();
                var openGround = new Dictionary<(int, int), int>();
                foreach (var (position, label, leashed) in list)
                {
                    checkedStarts++;
                    // Walkers may wander inside the No Spawn Zones they spawn in (camps spawned from waypoints).
                    var zones = label == "random point" ? 0UL : Walkmesh.GetNoSpawnZonesAt(area, position);
                    // A walker that returns home has its spawn position as home and skips walk points outside its leash,
                    // as Walkmesh.ActionRandomWalkInBounds does.
                    bool IsWalkPoint(int x, int y, out Vector3 point) =>
                        Walkmesh.TryGetWalkPoint(area, x, y, zones, out point) &&
                        (!leashed || Vector3.Distance(point, position) <= AI.ReturnHomeRadius);

                    // A walker's first walk starts where it stands, which can be off the lattice; after that it wanders
                    // from walk point to walk point, starting from the one it stands on or its first walk's end.
                    if (!RandomWalkDestination.TryPick(LatticeStep, position, _ => 0, IsWalkPoint, out var firstHop))
                    {
                        stuck.Add(($"{label} ({position.X:0},{position.Y:0}) has no walk point {RandomWalkDestination.MinimumDistance}-{RandomWalkDestination.SearchRadius} m away", position));
                        continue;
                    }

                    var first = IsWalkPoint(Cell(position).X, Cell(position).Y, out _) ? position : firstHop;

                    // The shared cache holds free walkers on open ground only: a leash depends on each walker's home.
                    var size = WanderRange(IsWalkPoint, first,
                        zones == 0 && !leashed ? openGround : new Dictionary<(int, int), int>());
                    if (size < MinimumWanderPoints)
                        stuck.Add(($"{label} ({position.X:0},{position.Y:0}) wanders between {size} walk point(s)", position));

                    if (checkedStarts % 2000 == 0)
                        await ctx.WaitFrameAsync();
                }

                areaCount++;
                var randomCount = list.Count(l => l.Label == "random point");
                var regressions = new List<string>();
                foreach (var (line, position) in stuck)
                {
                    var ground = TerrainFloodCells(area, position);
                    var verdict = ground < TerrainPocketCells ? "terrain pocket" : "walk-limited";
                    ctx.Log($"POCKET {resref}: {line}; ground around it {ground * FloodCellMeters * FloodCellMeters:0} m2 ({verdict})");
                    if (ground >= TerrainPocketCells)
                        regressions.Add(line);
                }

                ctx.Log($"{resref}: {list.Count - randomCount} waypoint starts, {randomCount} random-point starts " +
                        $"({list.Count(l => l.Leashed)} leashed), " +
                        $"{stuck.Count} cannot wander, {regressions.Count} of them because of the walk rules");
                var limitedWaypoints = regressions.Count(line => line.StartsWith("waypoint"));
                if (limitedWaypoints > 0 || regressions.Count - limitedWaypoints > randomCount * WalkLimitedAllowance)
                    failures.Add($"{resref}: {regressions.Count} of {list.Count} - " + string.Join("; ", regressions.Take(6)));

                await ctx.WaitFrameAsync();
            }

            ctx.Log($"Checked {checkedStarts} walker starts in {areaCount} areas; {failures.Count} areas have walkers the walk rules keep from wandering.");
            foreach (var failure in failures)
                ctx.Log("CANNOT_WANDER " + failure);
            ctx.Assert(failures.Count == 0, $"{failures.Count} areas have random walkers that cannot wander: " +
                                            string.Join(" | ", failures.Take(5)));
        }

        /// <summary>
        /// Counts the spawn points a walker can reach from <paramref name="start"/> by successive random walks (hops of
        /// at most <see cref="RandomWalkDestination.SearchRadius"/>), capped at what the check needs.
        /// </summary>
        private static int WanderRange(RandomWalkDestination.TryGetWalkPoint isWalkPoint, Vector3 start,
            Dictionary<(int, int), int> cache)
        {
            var startCell = Cell(start);
            if (cache.TryGetValue(startCell, out var cached))
                return cached;

            var reach = (int)MathF.Ceiling(RandomWalkDestination.SearchRadius / LatticeStep);
            var seen = new HashSet<(int, int)> { startCell };
            var queue = new Queue<(int X, int Y)>();
            queue.Enqueue(startCell);
            while (queue.Count > 0 && seen.Count < MinimumWanderPoints)
            {
                var (cx, cy) = queue.Dequeue();
                for (var x = cx - reach; x <= cx + reach; x++)
                for (var y = cy - reach; y <= cy + reach; y++)
                {
                    var dx = (x - cx) * LatticeStep;
                    var dy = (y - cy) * LatticeStep;
                    if (seen.Contains((x, y)) || dx * dx + dy * dy > RandomWalkDestination.SearchRadius * RandomWalkDestination.SearchRadius ||
                        !isWalkPoint(x, y, out _))
                        continue;
                    seen.Add((x, y));
                    queue.Enqueue((x, y));
                }
            }

            var size = seen.Count;
            foreach (var cell in seen)
                if (size >= MinimumWanderPoints)
                    cache[cell] = size;
            if (size < MinimumWanderPoints)
                cache[startCell] = size;
            return size;
        }

        /// <summary>
        /// Floods the ground around a position in half-metre steps over walkable surface, rising no more than a ramp and
        /// crossing no placeable walkmesh, and counts the cells reached, up to <see cref="TerrainPocketCells"/>.
        /// </summary>
        private static int TerrainFloodCells(uint area, Vector3 start)
        {
            var nativeArea = NWNXLib.g_pAppManager.m_pServerExoApp.GetAreaByGameObjectID(area);
            var width = GetAreaSize(Dimension.Width, area) * 10f;
            var height = GetAreaSize(Dimension.Height, area) * 10f;
            var heights = new Dictionary<(int, int), float?>();
            float? Ground(int x, int y)
            {
                if (heights.TryGetValue((x, y), out var cached))
                    return cached;
                var px = x * FloodCellMeters;
                var py = y * FloodCellMeters;
                float? result = null;
                if (px >= 0 && py >= 0 && px <= width && py <= height)
                {
                    var location = Location(area, Vector3(px, py), 0f);
                    if (Get2DAString("surfacemat", "Walk", GetSurfaceMaterial(location)) == "1")
                        result = GetGroundHeight(location);
                }

                heights[(x, y)] = result;
                return result;
            }

            var first = ((int)MathF.Round(start.X / FloodCellMeters), (int)MathF.Round(start.Y / FloodCellMeters));
            if (Ground(first.Item1, first.Item2) == null)
                return 0;

            var seen = new HashSet<(int, int)> { first };
            var queue = new Queue<(int X, int Y)>();
            queue.Enqueue(first);
            while (queue.Count > 0 && seen.Count < TerrainPocketCells)
            {
                var (cx, cy) = queue.Dequeue();
                var z = Ground(cx, cy)!.Value;
                foreach (var (nx, ny) in new[] { (cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1) })
                {
                    if (seen.Contains((nx, ny)) || Ground(nx, ny) is not { } nz || Math.Abs(nz - z) > FloodMaxRise)
                        continue;
                    if (nativeArea.NoNonWalkPolys(cx * FloodCellMeters, cy * FloodCellMeters, nx * FloodCellMeters,
                            ny * FloodCellMeters, Math.Min(z, nz) - 1f, Math.Max(z, nz) + 2f, 0f) == 0)
                        continue;
                    seen.Add((nx, ny));
                    queue.Enqueue((nx, ny));
                }
            }

            return seen.Count;
        }

        private static (int X, int Y) Cell(Vector3 p) => ((int)MathF.Round(p.X / LatticeStep), (int)MathF.Round(p.Y / LatticeStep));
    }
}
