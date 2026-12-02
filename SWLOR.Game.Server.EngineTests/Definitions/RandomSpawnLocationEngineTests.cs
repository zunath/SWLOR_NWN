using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;
using NWNXLib = NWN.Native.API.NWNXLib;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class RandomSpawnLocationEngineTests
    {
        private const float MinObjectDistance = 6f;
        private const float PlaceableNearbyMeters = 15f;
        private const float StepMeters = 0.5f;
        private const int MaxCreaturesPerArea = 600;
        // One bake step.
        private const float EdgeMarginMeters = 2f;
        // Walking creatures stop about 0.6 m short of an area edge.
        private const float WalkableEdgeMeters = 1f;

        /// <summary>
        /// Creates a Thune at the baked points beside placeables in the areas with the most placeable-blocked points
        /// and checks each one can step away from where the engine put it. A creature inside a placeable's walkmesh is
        /// blocked in every direction and never walks out.
        /// </summary>
        [EngineTest("Random spawns beside placeables can walk away", Category = "SpawnReachability", TimeoutSeconds = 300f)]
        public static async Task SpawnsBesidePlaceablesCanWalkAway(EngineTestContext ctx)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var failures = new List<string>();
            var created = 0;
            foreach (var resref in new[] { "dan_destroyfarm", "dath_mountains", "korr_waste2_zil", "dath_tribevill", "dath_grottos", "korr_waste_zil" })
            {
                var area = FindArea(resref);
                ctx.Assert(GetIsObjectValid(area), $"{resref} is loaded");
                var placeables = GetNonWalkablePlaceableTriangles(area).Select(t => t.Origin).Distinct().ToList();
                var points = GetBakedPoints()[resref]
                    .Where(p => placeables.Any(o => Vector2Distance(p, o) <= PlaceableNearbyMeters))
                    .ToList();
                var stride = Math.Max(1, points.Count / MaxCreaturesPerArea);
                points = points.Where((_, index) => index % stride == 0).ToList();

                var nativeArea = server.GetAreaByGameObjectID(area);
                // Thunes are wide, so neighbors 2 m apart would shove each other; each batch keeps them 8 m apart.
                var batches = points
                    .GroupBy(p => ((int)(p.X / 2) % 4, (int)(p.Y / 2) % 4))
                    .SelectMany(group => group.Chunk(150));
                foreach (var batch in batches)
                {
                    var creatures = new List<uint>();
                    AssignCommand(GetModule(), () =>
                    {
                        foreach (var point in batch)
                            creatures.Add(CreateObject(ObjectType.Creature, "thune", Location(area, point, 0f)));
                    });
                    foreach (var creature in creatures)
                        ctx.Track(creature);
                    await ctx.DelaySecondsAsync(0.5f);

                    for (var index = 0; index < creatures.Count; index++)
                    {
                        var p = GetPosition(creatures[index]);
                        var canStep = false;
                        for (var angle = 0; angle < 360 && !canStep; angle += 45)
                        {
                            var dx = StepMeters * MathF.Cos(angle * MathF.PI / 180f);
                            var dy = StepMeters * MathF.Sin(angle * MathF.PI / 180f);
                            canStep = nativeArea.NoNonWalkPolys(p.X, p.Y, p.X + dx, p.Y + dy, p.Z - 1f, p.Z + 2f, 0f) != 0;
                        }

                        if (!canStep && failures.Count < 20)
                            failures.Add($"{resref} ({batch[index].X:0},{batch[index].Y:0}) -> ({p.X:0.0},{p.Y:0.0})");
                    }

                    created += creatures.Count;
                    AssignCommand(GetModule(), () =>
                    {
                        foreach (var creature in creatures)
                            DestroyObject(creature);
                    });
                }
            }

            ctx.Log($"Created {created} Thunes beside placeables.");
            ctx.Assert(failures.Count == 0, "Thunes that cannot step away: " + string.Join("; ", failures));
        }

        /// <summary>
        /// The 6 m object clearance is measured from the ground, so an area whose floor sits at Z 5 keeps the full radius
        /// instead of the 3.3 m a Z 0 measurement leaves. Placeables without a walkmesh are decoration and do not count.
        /// </summary>
        [EngineTest("Random spawn points keep 6 m from objects measured from the ground", Category = "SpawnReachability", TimeoutSeconds = 120f)]
        public static async Task BakedPointsKeepTheirObjectDistanceFromTheGround(EngineTestContext ctx)
        {
            await Task.CompletedTask;
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            var objects = new List<(Vector3 Position, string Name)>();
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                var type = GetObjectType(obj);
                if (IsSpawned(obj))
                    continue;
                if ((type == ObjectType.Placeable && HasWalkmesh(obj)) || type == ObjectType.Door || type == ObjectType.Trigger)
                    objects.Add((GetPosition(obj), GetResRef(obj)));
            }

            var points = GetBakedPoints()["dan_destroyfarm"];
            ctx.Assert(points.Count > 1000, $"dan_destroyfarm keeps a large spawn pool ({points.Count} points)");
            foreach (var point in points)
            {
                foreach (var (position, name) in objects)
                {
                    ctx.Assert(Vector3.Distance(point, position) > MinObjectDistance,
                        $"({point.X:0},{point.Y:0},{point.Z:0.0}) is {Vector3.Distance(point, position):0.0} m from {name}");
                }
            }
        }

        /// <summary>
        /// Creates a Thune at every baked point near a placeable in the Ruined Farmlands and checks none of them ends
        /// up inside a placeable walkmesh, where it could not walk out.
        /// </summary>
        [EngineTest("Ruined Farmlands random spawns never land inside a placeable", Category = "SpawnReachability", TimeoutSeconds = 180f)]
        public static async Task RuinedFarmlandsSpawnsNeverLandInsideAPlaceable(EngineTestContext ctx)
        {
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            var meshTriangles = GetNonWalkablePlaceableTriangles(area);
            var triangles = new TriangleIndex(meshTriangles);
            var placeables = meshTriangles.Select(t => t.Origin).Distinct().ToList();
            var points = GetBakedPoints()["dan_destroyfarm"]
                .Where(p => placeables.Any(o => Vector2Distance(p, o) <= PlaceableNearbyMeters))
                .ToList();
            ctx.Assert(points.Count > 0, "some baked points lie near placeables");

            const int batchSize = 100;
            for (var start = 0; start < points.Count; start += batchSize)
            {
                var batch = points.Skip(start).Take(batchSize).ToList();
                var created = new List<uint>();
                AssignCommand(GetModule(), () =>
                {
                    foreach (var point in batch)
                        created.Add(CreateObject(ObjectType.Creature, "thune", Location(area, point, 0f)));
                });
                foreach (var creature in created)
                    ctx.Track(creature);
                await ctx.DelaySecondsAsync(0.5f);

                foreach (var creature in created)
                {
                    var position = GetPosition(creature);
                    var hit = triangles.FindCovering(position);
                    ctx.Assert(hit.Placeable == null,
                        $"A Thune created at a baked point ended inside {hit.Placeable} at ({position.X:0.0},{position.Y:0.0})");
                }

                AssignCommand(GetModule(), () =>
                {
                    foreach (var creature in created)
                        DestroyObject(creature);
                });
            }

            ctx.Log($"Created Thunes at {points.Count} baked points near placeables.");
        }

        /// <summary>
        /// Every baked point keeps a full bake step from all four area edges. A creature on the west or south edge
        /// stands half outside the map, past the strip players can walk on.
        /// </summary>
        [EngineTest("Random spawn points stay off the area edges", Category = "SpawnReachability", TimeoutSeconds = 60f)]
        public static async Task BakedPointsStayOffTheAreaEdges(EngineTestContext ctx)
        {
            await Task.CompletedTask;
            var baked = GetBakedPoints();
            var areas = 0;
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                var resref = GetResRef(area);
                if (!baked.TryGetValue(resref, out var points) || points.Count == 0)
                    continue;

                var width = GetAreaSize(Dimension.Width, area) * 10f;
                var height = GetAreaSize(Dimension.Height, area) * 10f;
                var onEdge = points
                    .Where(p => p.X < EdgeMarginMeters || p.Y < EdgeMarginMeters ||
                                p.X > width - EdgeMarginMeters || p.Y > height - EdgeMarginMeters)
                    .ToList();
                ctx.Assert(onEdge.Count == 0,
                    $"{resref} has {onEdge.Count} spawn points within {EdgeMarginMeters} m of the area edge, e.g. " +
                    string.Join(", ", onEdge.Take(5).Select(p => $"({p.X:0},{p.Y:0})")));
                areas++;
            }

            ctx.Assert(areas > 100, $"baked points were checked in {areas} areas");
        }

        /// <summary>
        /// Creates a Thune at every baked point along the Ruined Farmlands' west and south edges and checks each one
        /// stands inside the strip creatures can walk to, not on the map's outer edge.
        /// </summary>
        [EngineTest("Ruined Farmlands edge spawns stand inside the map", Category = "SpawnReachability", TimeoutSeconds = 120f)]
        public static async Task RuinedFarmlandsEdgeSpawnsStandInsideTheMap(EngineTestContext ctx)
        {
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            // The baked column and row nearest the west and south edges.
            var baked = GetBakedPoints()["dan_destroyfarm"];
            var westColumn = baked.Min(p => p.X);
            var southRow = baked.Min(p => p.Y);
            var points = baked.Where(p => p.X == westColumn || p.Y == southRow).ToList();
            ctx.Assert(points.Count > 50, $"the west and south edges keep spawn points ({points.Count})");

            // Thunes are wide, so neighbors 2 m apart would shove each other; each batch keeps them 8 m apart.
            foreach (var batch in points.GroupBy(p => ((int)(p.X / 2) % 4, (int)(p.Y / 2) % 4)).Select(g => g.ToList()))
            {
                var created = new List<uint>();
                AssignCommand(GetModule(), () =>
                {
                    foreach (var point in batch)
                        created.Add(CreateObject(ObjectType.Creature, "thune", Location(area, point, 0f)));
                });
                foreach (var creature in created)
                    ctx.Track(creature);
                await ctx.DelaySecondsAsync(0.5f);

                foreach (var creature in created)
                {
                    var position = GetPosition(creature);
                    ctx.Assert(position.X >= WalkableEdgeMeters && position.Y >= WalkableEdgeMeters,
                        $"A Thune created at a baked point stands on the map edge at ({position.X:0.0},{position.Y:0.0})");
                }

                AssignCommand(GetModule(), () =>
                {
                    foreach (var creature in created)
                        DestroyObject(creature);
                });
            }
        }

        /// <summary>
        /// The Ruined Farmlands' west, south and east edges open onto the void past the map. A Thune's body reaches
        /// about 3 m from its centre, so one spawned on the bake's edge column, 2 m in, hung its head over the void (and
        /// behind the large rock on the east edge, it stood wedged between the rock and the void). No Spawn Zones 5 m
        /// deep keep spawn points, and so random walk destinations, 6 m from those edges.
        /// </summary>
        [EngineTest("Ruined Farmlands spawns keep Thunes off the open map edges", Category = "SpawnReachability", TimeoutSeconds = 60f)]
        public static async Task RuinedFarmlandsSpawnsKeepThunesOffTheOpenMapEdges(EngineTestContext ctx)
        {
            await Task.CompletedTask;
            const float edgeStripMeters = 5f;
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            var width = GetAreaSize(Dimension.Width, area) * 10f;
            var points = GetBakedPoints()["dan_destroyfarm"];
            var onEdge = points
                .Where(p => p.X < edgeStripMeters || p.Y < edgeStripMeters || p.X > width - edgeStripMeters)
                .ToList();
            ctx.Assert(onEdge.Count == 0,
                $"dan_destroyfarm has {onEdge.Count} spawn points within {edgeStripMeters} m of an open map edge, e.g. " +
                string.Join(", ", onEdge.Take(5).Select(p => $"({p.X:0},{p.Y:0})")));

            // The zones cover only the edge strip: the next column in still spawns along each edge.
            ctx.Assert(points.Count(p => p.X == 6f) > 30, "the column 6 m from the west edge keeps spawn points");
            ctx.Assert(points.Count(p => p.Y == 6f) > 30, "the row 6 m from the south edge keeps spawn points");
            ctx.Assert(points.Count(p => p.X == width - 6f) > 30, "the column 6 m from the east edge keeps spawn points");
        }

        /// <summary>
        /// The engine's own random walk ignores map edges: wandering Thunes in the Ruined Farmlands walked onto the edge
        /// line within minutes, hung over the void past it, and one dropped off it below the ground. Random walks now
        /// head for nearby walk points, which the No Spawn Zones keep 6 m off the open edges. A Thune standing still keeps
        /// its whole body on the map; one walking around the rocks near an edge passes about 2.5 m from it, side-on.
        /// </summary>
        [EngineTest("Ruined Farmlands wandering Thunes stay off the open map edges", Category = "SpawnReachability", TimeoutSeconds = 150f)]
        public static async Task RuinedFarmlandsWanderingThunesStayOffTheOpenMapEdges(EngineTestContext ctx)
        {
            const float thuneReachMeters = 3f;
            const float passingMeters = 2f;
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            var width = GetAreaSize(Dimension.Width, area) * 10f;
            var points = GetBakedPoints()["dan_destroyfarm"];
            var minX = points.Min(p => p.X);
            var minY = points.Min(p => p.Y);
            var maxX = points.Max(p => p.X);
            var starts = points.Where(p => p.X == minX).Where((_, i) => i % 6 == 0)
                .Concat(points.Where(p => p.Y == minY).Where((_, i) => i % 6 == 0))
                .Concat(points.Where(p => p.X == maxX).Where((_, i) => i % 6 == 0))
                .ToList();

            var thunes = new List<uint>();
            AssignCommand(GetModule(), () =>
            {
                foreach (var start in starts)
                {
                    var thune = CreateObject(ObjectType.Creature, "thune", Location(area, start, 0f));
                    ChangeToStandardFaction(thune, StandardFaction.Commoner);
                    SetAILevel(thune, AILevel.High);
                    thunes.Add(thune);
                }
            });
            await ctx.DelaySecondsAsync(0.5f);
            foreach (var thune in thunes)
                ctx.Track(thune);

            float EdgeDistance(Vector3 p) => Math.Min(Math.Min(p.X, p.Y), width - p.X);
            var nearestStanding = (Distance: float.MaxValue, At: Vector3.Zero);
            var nearestWalking = (Distance: float.MaxValue, At: Vector3.Zero);
            var travelled = thunes.ToDictionary(t => t, _ => 0f);
            var last = thunes.ToDictionary(t => t, GetPosition);
            for (var second = 0; second < 90; second++)
            {
                foreach (var thune in thunes)
                {
                    var position = GetPosition(thune);
                    var distance = EdgeDistance(position);
                    var standing = GetCurrentAction(thune) == ActionType.Invalid;
                    if (standing && distance < nearestStanding.Distance)
                        nearestStanding = (distance, position);
                    if (!standing && distance < nearestWalking.Distance)
                        nearestWalking = (distance, position);
                    travelled[thune] += Vector2Distance(position, last[thune]);
                    last[thune] = position;
                    if (standing)
                        AssignCommand(thune, () => GameServices.Walkmesh.ActionRandomWalkInBounds(HasReturnHome(thune)));
                }

                await ctx.DelaySecondsAsync(1f);
            }

            ctx.Log($"{thunes.Count} Thunes wandered 90 s; nearest to an open edge standing {nearestStanding.Distance:0.00} m " +
                    $"at ({nearestStanding.At.X:0.0},{nearestStanding.At.Y:0.0}), walking {nearestWalking.Distance:0.00} m " +
                    $"at ({nearestWalking.At.X:0.0},{nearestWalking.At.Y:0.0}); least distance walked {travelled.Values.Min():0.0} m");
            ctx.Assert(thunes.Count >= 20, $"enough Thunes wandered ({thunes.Count})");
            ctx.Assert(travelled.Values.All(d => d > 10f), "every Thune kept wandering");
            ctx.Assert(nearestStanding.Distance >= thuneReachMeters,
                $"a Thune stood {nearestStanding.Distance:0.00} m from an open map edge at ({nearestStanding.At.X:0.0},{nearestStanding.At.Y:0.0})");
            ctx.Assert(nearestWalking.Distance >= passingMeters,
                $"a Thune walked {nearestWalking.Distance:0.00} m from an open map edge at ({nearestWalking.At.X:0.0},{nearestWalking.At.Y:0.0})");
        }

        /// <summary>
        /// A Thune whose path strays into the edge No Spawn Zone (passing the large east rock, in the live client) must
        /// walk back out of it: walkers may wander inside the zones they spawned in, never ones they merely stand in.
        /// Walking on inside the zone took a Thune within 2 m of the edge line.
        /// </summary>
        [EngineTest("Ruined Farmlands Thunes that stray into an edge zone walk back out", Category = "SpawnReachability", TimeoutSeconds = 90f)]
        public static async Task RuinedFarmlandsThunesThatStrayIntoAnEdgeZoneWalkBackOut(EngineTestContext ctx)
        {
            const float edgeZoneMeters = 5f;
            const float thuneReachMeters = 3f;
            const int walks = 3;
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            var width = GetAreaSize(Dimension.Width, area) * 10f;
            var points = GetBakedPoints()["dan_destroyfarm"];
            var maxX = points.Max(p => p.X);
            // 6 m apart, so the Thunes do not block each other's way out.
            var homes = points.Where(p => p.X == maxX).Where((_, i) => i % 3 == 0).ToList();

            // Spawn each Thune on the east spawn column (its home), then move it into the east edge zone.
            var thunes = new List<uint>();
            AssignCommand(GetModule(), () =>
            {
                foreach (var home in homes)
                {
                    var thune = CreateObject(ObjectType.Creature, "thune", Location(area, home, 0f));
                    ChangeToStandardFaction(thune, StandardFaction.Commoner);
                    SetAILevel(thune, AILevel.High);
                    thunes.Add(thune);
                }
            });
            await ctx.DelaySecondsAsync(0.5f);
            foreach (var thune in thunes)
            {
                ctx.Track(thune);
                var home = GetPosition(thune);
                var strayed = Vector3(width - 2.5f, home.Y, home.Z);
                strayed.Z = GetGroundHeight(Location(area, strayed, 0f));
                AssignCommand(thune, () => JumpToLocation(Location(area, strayed, 0f)));
            }

            await ctx.DelaySecondsAsync(1f);
            var inZone = thunes.Where(t => width - GetPosition(t).X < edgeZoneMeters).ToList();
            ctx.Assert(inZone.Count >= 12, $"Thunes stand inside the east edge zone ({inZone.Count} of {thunes.Count})");

            // A big creature stops a little short of where it walks to, so a walk out of the zone can end just inside
            // it; standing within a Thune's reach of the edge line after a walk means it walked on inside the zone.
            // A walk another Thune blocked moves nothing and says nothing about where the walk was headed, and a Thune
            // still walking when the wait runs out stands mid-walk, not where its walk ends.
            var nearest = (Distance: float.MaxValue, At: Vector3.Zero);
            var blocked = 0;
            var unfinished = 0;
            for (var walk = 0; walk < walks; walk++)
            {
                var before = inZone.ToDictionary(t => t, GetPosition);
                foreach (var thune in inZone)
                    AssignCommand(thune, () => GameServices.Walkmesh.ActionRandomWalkInBounds(HasReturnHome(thune)));
                await ctx.DelaySecondsAsync(1f);
                // Three rounds of at most 25 s fit the test's timeout.
                for (var second = 0; second < 24 && inZone.Any(t => GetCurrentAction(t) != ActionType.Invalid); second++)
                    await ctx.DelaySecondsAsync(1f);

                foreach (var thune in inZone)
                {
                    if (GetCurrentAction(thune) != ActionType.Invalid)
                    {
                        unfinished++;
                        AssignCommand(thune, () => ClearAllActions());
                        continue;
                    }

                    var position = GetPosition(thune);
                    if (Vector2Distance(position, before[thune]) < RandomWalkDestination.MinimumDistance / 2f)
                    {
                        blocked++;
                        continue;
                    }

                    if (width - position.X < nearest.Distance)
                        nearest = (width - position.X, position);
                }
            }

            ctx.Log($"{inZone.Count} Thunes in the east edge zone took {walks} random walks ({blocked} went nowhere, " +
                    $"{unfinished} unfinished); " +
                    $"nearest stood {nearest.Distance:0.00} m from the edge at ({nearest.At.X:0.0},{nearest.At.Y:0.0})");
            var attempts = inZone.Count * walks;
            ctx.Assert(blocked + unfinished <= attempts / 2,
                $"most walks ended somewhere new ({attempts - blocked - unfinished} of {attempts})");
            ctx.Assert(nearest.Distance >= thuneReachMeters,
                $"a Thune walked on inside the edge zone, standing {nearest.Distance:0.00} m from the edge at ({nearest.At.X:0.0},{nearest.At.Y:0.0})");
        }

        /// <summary>
        /// The large rock on the middle of the east edge, where the bug was reported: its unwalkable footprint covers
        /// about x 124-128, y 86-88, and a walk between spawn points on either side of it was routed around its far
        /// side, along the edge line (1.5 m from it in the live client). Random walks only head where the creature can
        /// walk straight, and Thunes around the rock must pass it on the field side.
        /// </summary>
        [EngineTest("Ruined Farmlands Thunes pass the east rock on the field side", Category = "SpawnReachability", TimeoutSeconds = 180f)]
        public static async Task RuinedFarmlandsThunesPassTheEastRockOnTheFieldSide(EngineTestContext ctx)
        {
            const float thuneReachMeters = 3f;
            var area = FindArea("dan_destroyfarm");
            ctx.Assert(GetIsObjectValid(area), "dan_destroyfarm is loaded");

            var width = GetAreaSize(Dimension.Width, area) * 10f;
            var grid = GameServices.Walkmesh.CreateWalkGrid(area);
            Vector3 Ground(float x, float y) => Vector3(x, y, GetGroundHeight(Location(area, Vector3(x, y), 0f)));
            ctx.Assert(!GameServices.Walkmesh.CanWalkStraight(area, grid, Ground(124f, 82f), Ground(124f, 92f)),
                "a walk along the spawn column through the rock is no straight walk");
            ctx.Assert(Walkmesh.CanWalkStraight(area, grid, Ground(118f, 82f), Ground(118f, 92f)),
                "a walk on the field side of the rock is a straight walk");

            var starts = GetBakedPoints()["dan_destroyfarm"]
                .Where(p => p.X >= 112f && p.Y >= 70f && p.Y <= 100f)
                .Where((_, i) => i % 3 == 0).ToList();

            var thunes = new List<uint>();
            AssignCommand(GetModule(), () =>
            {
                foreach (var start in starts)
                {
                    var thune = CreateObject(ObjectType.Creature, "thune", Location(area, start, 0f));
                    ChangeToStandardFaction(thune, StandardFaction.Commoner);
                    SetAILevel(thune, AILevel.High);
                    thunes.Add(thune);
                }
            });
            await ctx.DelaySecondsAsync(0.5f);
            foreach (var thune in thunes)
                ctx.Track(thune);

            var nearest = (Distance: float.MaxValue, At: Vector3.Zero);
            var travelled = thunes.ToDictionary(t => t, _ => 0f);
            var last = thunes.ToDictionary(t => t, GetPosition);
            for (var tick = 0; tick < 240; tick++)
            {
                foreach (var thune in thunes)
                {
                    var position = GetPosition(thune);
                    if (width - position.X < nearest.Distance)
                        nearest = (width - position.X, position);
                    travelled[thune] += Vector2Distance(position, last[thune]);
                    last[thune] = position;
                    if (tick % 2 == 0 && GetCurrentAction(thune) == ActionType.Invalid)
                        AssignCommand(thune, () => GameServices.Walkmesh.ActionRandomWalkInBounds(HasReturnHome(thune)));
                }

                await ctx.DelaySecondsAsync(0.5f);
            }

            ctx.Log($"{thunes.Count} Thunes wandered around the east rock for 120 s; nearest to the east edge " +
                    $"{nearest.Distance:0.00} m at ({nearest.At.X:0.0},{nearest.At.Y:0.0}); least distance walked {travelled.Values.Min():0.0} m");
            ctx.Assert(thunes.Count >= 15, $"enough Thunes wandered around the rock ({thunes.Count})");
            ctx.Assert(travelled.Values.All(d => d > 10f), "every Thune kept wandering");
            ctx.Assert(nearest.Distance >= thuneReachMeters,
                $"a Thune came {nearest.Distance:0.00} m from the east edge at ({nearest.At.X:0.0},{nearest.At.Y:0.0})");
        }

        private static Dictionary<string, List<Vector3>> GetBakedPoints()
        {
            return WalkmeshBakes.ByArea();
        }

        private static uint FindArea(string resref)
        {
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                if (GetResRef(area) == resref)
                    return area;
            }

            return OBJECT_INVALID;
        }

        // The leash applies to walkers with the return-home flag, as the AI passes it to the walk.
        private static bool HasReturnHome(uint creature) => GameServices.AI.GetAIFlag(creature).HasFlag(AIFlag.ReturnHome);

        private static bool HasWalkmesh(uint placeable)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var mesh = server.m_pcExoAppInternal.m_pPlaceMeshManager.GetWalkMesh(server.GetPlaceableByGameObjectID(placeable).m_nAppearance);
            return mesh != null && mesh.m_nTriangles > 0;
        }

        // Spawned objects (resource nodes, creatures) are placed on baked points after the bake.
        private static bool IsSpawned(uint obj) => !string.IsNullOrEmpty(GetLocalString(obj, "SPAWN_ID"));

        private static float Vector2Distance(Vector3 a, Vector3 b) =>
            MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static List<MeshTriangle> GetNonWalkablePlaceableTriangles(uint area)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var meshManager = server.m_pcExoAppInternal.m_pPlaceMeshManager;
            var walkable = new Dictionary<int, bool>();
            var triangles = new List<MeshTriangle>();
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                if (GetObjectType(obj) != ObjectType.Placeable || IsSpawned(obj))
                    continue;

                var placeable = server.GetPlaceableByGameObjectID(obj);
                var mesh = meshManager.GetWalkMesh(placeable.m_nAppearance);
                if (mesh == null || mesh.m_nTriangles <= 0 || mesh.m_pvVertices == null)
                    continue;

                var origin = GetPosition(obj);
                var cos = MathF.Cos(placeable.m_fBearing);
                var sin = MathF.Sin(placeable.m_fBearing);
                unsafe
                {
                    var vertices = (float*)mesh.m_pvVertices.Pointer;
                    Vector3 World(int index)
                    {
                        var v = vertices + index * 3;
                        return new Vector3(origin.X + v[0] * cos - v[1] * sin, origin.Y + v[0] * sin + v[1] * cos, origin.Z + v[2]);
                    }

                    for (var t = 0; t < mesh.m_nTriangles; t++)
                    {
                        var material = mesh.m_pnTriangleMaterial[t];
                        if (!walkable.TryGetValue(material, out var isWalkable))
                            walkable[material] = isWalkable = Get2DAString("surfacemat", "Walk", material) == "1";
                        if (isWalkable)
                            continue;

                        triangles.Add(new MeshTriangle(World(mesh.m_pnTriangles[t * 3]), World(mesh.m_pnTriangles[t * 3 + 1]),
                            World(mesh.m_pnTriangles[t * 3 + 2]), origin, GetResRef(obj)));
                    }
                }
            }

            return triangles;
        }

        private sealed class TriangleIndex
        {
            private const float CellMeters = 10f;
            private readonly Dictionary<(int X, int Y), List<MeshTriangle>> _cells = new();

            public TriangleIndex(IEnumerable<MeshTriangle> triangles)
            {
                foreach (var triangle in triangles)
                {
                    var minX = (int)MathF.Floor(MathF.Min(triangle.A.X, MathF.Min(triangle.B.X, triangle.C.X)) / CellMeters);
                    var maxX = (int)MathF.Floor(MathF.Max(triangle.A.X, MathF.Max(triangle.B.X, triangle.C.X)) / CellMeters);
                    var minY = (int)MathF.Floor(MathF.Min(triangle.A.Y, MathF.Min(triangle.B.Y, triangle.C.Y)) / CellMeters);
                    var maxY = (int)MathF.Floor(MathF.Max(triangle.A.Y, MathF.Max(triangle.B.Y, triangle.C.Y)) / CellMeters);
                    for (var x = minX; x <= maxX; x++)
                    for (var y = minY; y <= maxY; y++)
                    {
                        if (!_cells.TryGetValue((x, y), out var list))
                            _cells[(x, y)] = list = new List<MeshTriangle>();
                        list.Add(triangle);
                    }
                }
            }

            public MeshTriangle FindCovering(Vector3 point)
            {
                var cell = ((int)MathF.Floor(point.X / CellMeters), (int)MathF.Floor(point.Y / CellMeters));
                return _cells.TryGetValue(cell, out var list) ? list.FirstOrDefault(t => t.Covers(point)) : default;
            }
        }

        private readonly record struct MeshTriangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Origin, string Placeable)
        {
            // Matches the bake's height window: polygons from 1 m below to 2 m above the point.
            public bool Covers(Vector3 point)
            {
                var lowest = MathF.Min(A.Z, MathF.Min(B.Z, C.Z));
                if (lowest > point.Z + 2f || MathF.Max(A.Z, MathF.Max(B.Z, C.Z)) < point.Z - 1f)
                    return false;

                var d1 = Side(point, A, B);
                var d2 = Side(point, B, C);
                var d3 = Side(point, C, A);
                // Strictly inside; a point on an edge can still step out.
                return (d1 > 0 && d2 > 0 && d3 > 0) || (d1 < 0 && d2 < 0 && d3 < 0);
            }

            private static float Side(Vector3 p, Vector3 a, Vector3 b) => (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);
        }
    }
}
