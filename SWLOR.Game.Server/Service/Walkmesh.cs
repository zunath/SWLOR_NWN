using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.AIService;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;
using CNWSArea = NWN.Native.API.CNWSArea;
using NWNXLib = NWN.Native.API.NWNXLib;
using Vector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Service
{
    public static class Walkmesh
    {
        private static readonly Dictionary<uint, List<uint>> _noSpawnZoneTriggers = new();
        private static Dictionary<string, List<Vector3>> _walkmeshesByArea = new();
        private static Dictionary<string, List<Vector3>> _placeableSpawnPointsByArea = new();
        private static readonly Dictionary<uint, Dictionary<(int X, int Y), (Vector3? Point, ulong Zones)>> _walkPointsByArea = new();
        private static readonly Dictionary<uint, List<uint>> _walkNoSpawnZonesByArea = new();
        private static readonly Dictionary<int, bool> _surfaceMaterialIsWalkable = new();
        private static readonly Dictionary<ushort, bool> _placeableHasWalkmesh = new();
        private static readonly (float X, float Y)[] _stepDirections =
        {
            (1f, 0f), (0.7071f, 0.7071f), (0f, 1f), (-0.7071f, 0.7071f),
            (-1f, 0f), (-0.7071f, -0.7071f), (0f, -1f), (0.7071f, -0.7071f),
        };
        private const int AreaBakeStep = 2;

        /// <summary>
        /// Distance, in meters, between neighbouring cells of the walk point lattice (see <see cref="TryGetWalkPoint"/>).
        /// </summary>
        public const int LatticeStep = AreaBakeStep;

        /// <summary>
        /// Raised whenever the bake rules or the stored form change, so a cache written by an older build is baked
        /// again at startup even when the module itself did not change. Version 3 stores each area's points in its own
        /// record instead of one record holding every area.
        /// </summary>
        public const int BakeVersion = 3;

        // Areas with these spawn tables get random placeable spawns, which need the stricter placeable points.
        private static readonly string[] _spawnTableVariables =
        {
            "RESOURCE_SPAWN_TABLE_ID", "SLICING_TERMINAL_SPAWN_TABLE_ID", "CREATURE_SPAWN_TABLE_ID",
        };
        private static bool _bakingRan;

        /// <summary>
        /// When the module content changes, rerun the baking process.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleContentChange)]
        public static void LoadWalkmeshes()
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            MarkStoredWalkmeshesIncomplete();
            StoreNoSpawnZoneTriggers();
            _placeableSpawnPointsByArea = new Dictionary<string, List<Vector3>>();
            _walkPointsByArea.Clear();
            _walkNoSpawnZonesByArea.Clear();

            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                BakeArea(area);
                if (HasSpawnTable(area))
                    _placeableSpawnPointsByArea[GetResRef(area)] = BakePlaceablePoints(area);
            }

            SaveWalkmeshes();

            _bakingRan = true;
            Console.WriteLine($"Baked {_walkmeshesByArea.Count} areas ({_placeableSpawnPointsByArea.Count} with placeable " +
                              $"spawn points) in {stopwatch.Elapsed.TotalSeconds:0.0} s.");
        }

        /// <summary>
        /// Clears the stored bake version before a bake starts. A bake or save cut short then leaves no record that the
        /// next boot accepts as current, so it bakes again instead of loading older points or a mix of new and old
        /// areas. The save sets the version again once every area is written.
        /// </summary>
        private static void MarkStoredWalkmeshesIncomplete()
        {
            if (DB.TryGetJsonProperty<ModuleCache, int>(ModuleCache.RecordId,
                    nameof(ModuleCache.WalkmeshBakeVersion), out var bakeVersion) && bakeVersion != 0)
                DB.SetUnindexedJsonProperty<ModuleCache>(ModuleCache.RecordId, nameof(ModuleCache.WalkmeshBakeVersion), "0");
        }

        /// <summary>
        /// Stores each area's points in its own record, so no single write or later read carries every area at once.
        /// The cache record, with the current bake version, is written last.
        /// </summary>
        private static void SaveWalkmeshes()
        {
            foreach (var (resref, walkPoints) in _walkmeshesByArea)
            {
                _placeableSpawnPointsByArea.TryGetValue(resref, out var placeablePoints);
                DB.Set(new AreaWalkmesh(resref, walkPoints, placeablePoints));
            }

            if (DB.TryGetJsonProperty<ModuleCache, List<string>>(ModuleCache.RecordId,
                    nameof(ModuleCache.WalkmeshAreaResrefs), out var previousResrefs) && previousResrefs != null)
            {
                foreach (var resref in previousResrefs.Where(resref => !_walkmeshesByArea.ContainsKey(resref)))
                    DB.Delete<AreaWalkmesh>(resref);
            }

            var lastModuleMTime = DB.TryGetJsonProperty<ModuleCache, int>(ModuleCache.RecordId,
                nameof(ModuleCache.LastModuleMTime), out var storedMTime)
                ? storedMTime
                : 0;

            // Replacing the whole record also drops the every-area point lists that older builds kept in it. This is
            // the one call that still frees all of them, once; if a busy host times it out, Redis still finishes it.
            DB.Set(new ModuleCache
            {
                LastModuleMTime = lastModuleMTime,
                WalkmeshBakeVersion = BakeVersion,
                WalkmeshAreaResrefs = _walkmeshesByArea.Keys.ToList(),
            });
        }

        /// <summary>
        /// When the module loads, find all of the "no spawn zone" triggers that have been hand placed by a builder.
        /// These indicate that walkmesh locations within the trigger are not valid and will be excluded from the list.
        /// </summary>
        private static void StoreNoSpawnZoneTriggers()
        {
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
                {
                    var resref = GetResRef(obj);

                    if (resref != "anti_spawn_trigg")
                        continue;

                    if (!_noSpawnZoneTriggers.ContainsKey(area))
                        _noSpawnZoneTriggers[area] = new List<uint>();

                    _noSpawnZoneTriggers[area].Add(obj);
                }
            }
        }

        /// <summary>
        /// When the module loads, retrieve the list of walkable locations from the database.
        /// These locations can be used to spawn objects randomly throughout an area.
        /// This only runs if the module content has NOT changed since the last run.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RetrieveWalkmeshes()
        {
            if (_bakingRan)
                return;

            if (!TryReadStoredWalkmeshes(out var walkmeshesByArea, out var placeableSpawnPointsByArea))
            {
                Console.WriteLine("Cached walkmeshes come from an older bake or are incomplete. Baking them again.");
                LoadWalkmeshes();
                return;
            }

            _walkmeshesByArea = walkmeshesByArea;
            _placeableSpawnPointsByArea = placeableSpawnPointsByArea;
            _walkPointsByArea.Clear();
            _walkNoSpawnZonesByArea.Clear();
            Console.WriteLine($"Loaded {_walkmeshesByArea.Count} area walkmeshes.");
        }

        /// <summary>
        /// Reads the stored points one area at a time. Fails when the cache comes from an older bake or an area's
        /// record is missing.
        /// </summary>
        private static bool TryReadStoredWalkmeshes(
            out Dictionary<string, List<Vector3>> walkmeshesByArea,
            out Dictionary<string, List<Vector3>> placeableSpawnPointsByArea)
        {
            walkmeshesByArea = new Dictionary<string, List<Vector3>>();
            placeableSpawnPointsByArea = new Dictionary<string, List<Vector3>>();

            if (!DB.TryGetJsonProperty<ModuleCache, int>(ModuleCache.RecordId,
                    nameof(ModuleCache.WalkmeshBakeVersion), out var bakeVersion) ||
                bakeVersion != BakeVersion ||
                !DB.TryGetJsonProperty<ModuleCache, List<string>>(ModuleCache.RecordId,
                    nameof(ModuleCache.WalkmeshAreaResrefs), out var resrefs) ||
                resrefs == null)
                return false;

            foreach (var resref in resrefs)
            {
                var record = DB.Get<AreaWalkmesh>(resref);
                if (record?.WalkPoints == null)
                    return false;

                walkmeshesByArea[resref] = record.WalkPoints;
                if (record.PlaceableSpawnPoints != null)
                    placeableSpawnPointsByArea[resref] = record.PlaceableSpawnPoints;
            }

            return true;
        }

        // Area baking process
        // Run through and look for valid locations for later use by the spawn system.
        // Each tile is 10x10 meters. The "step" value in the config table determines how many meters we progress before checking for a valid location.
        private static void BakeArea(uint area)
        {
            var resref = GetResRef(area);
            _walkmeshesByArea[resref] = new List<Vector3>();

            const float MinDistance = 6.0f;
            var width = GetAreaSize(Dimension.Width, area);
            var height = GetAreaSize(Dimension.Height, area);

            var arraySizeX = width * (10 / AreaBakeStep);
            var arraySizeY = height * (10 / AreaBakeStep);
            var nativeArea = NWNXLib.g_pAppManager.m_pServerExoApp.GetAreaByGameObjectID(area);
            var objectClearance = GetObjectClearanceGrid(area, MinDistance);

            // Column and row 0 lie on the area's west and south edges, where a creature stands half outside the map,
            // past the strip players can walk on. Starting one step in keeps every point at least one step from all
            // four edges, as the last column and row already are from the east and north edges.
            for (var x = 1; x < arraySizeX; x++)
            {
                for (var y = 1; y < arraySizeY; y++)
                {
                    var checkPosition = Vector3(x * AreaBakeStep, y * AreaBakeStep);
                    var checkLocation = Location(area, checkPosition, 0.0f);
                    var material = GetSurfaceMaterial(checkLocation);
                    if (Convert.ToInt32(Get2DAString("surfacemat", "Walk", material)) != 1)
                        continue;

                    var groundHeight = GetGroundHeight(checkLocation);
                    var isWalkable = true;

                    // Location is not walkable if another object exists nearby. Distances are measured from the ground,
                    // not from Z 0, so raised terrain keeps the full radius.
                    if (objectClearance.HasObjectWithin(new Vector3(checkPosition.X, checkPosition.Y, groundHeight)))
                    {
                        isWalkable = false;
                    }

                    // Location is not walkable if a creature there has no room to stand, e.g. inside or against a
                    // placeable's walkmesh, which the tile surface material does not know about.
                    if (isWalkable && LacksStandingRoom(nativeArea, checkPosition.X, checkPosition.Y, groundHeight))
                    {
                        isWalkable = false;
                    }

                    // Location is not walkable if it's contained within any "no spawn zone" triggers.
                    if (_noSpawnZoneTriggers.ContainsKey(area))
                    {
                        foreach (var trigger in _noSpawnZoneTriggers[area])
                        {
                            if (ObjectPlugin.GetPositionIsInTrigger(trigger, checkPosition))
                            {
                                isWalkable = false;
                                break;
                            }
                        }
                    }

                    if (isWalkable)
                    {
                        var position = new Vector3(x * AreaBakeStep,
                            y * AreaBakeStep,
                            groundHeight);
                        _walkmeshesByArea[resref].Add(position);
                    }
                }
            }
        }

        // Placeables without a walkmesh (grass, flowers, dirt decals) block nothing, so they do not push spawns away.
        private static SpawnClearanceGrid GetObjectClearanceGrid(uint area, float radius)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var meshManager = server.m_pcExoAppInternal.m_pPlaceMeshManager;
            var positions = new List<Vector3>();
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                var type = GetObjectType(obj);
                if (type == ObjectType.Placeable)
                {
                    var appearance = server.GetPlaceableByGameObjectID(obj).m_nAppearance;
                    if (!_placeableHasWalkmesh.TryGetValue(appearance, out var hasWalkmesh))
                    {
                        var mesh = meshManager.GetWalkMesh(appearance);
                        _placeableHasWalkmesh[appearance] = hasWalkmesh = mesh != null && mesh.m_nTriangles > 0;
                    }

                    if (hasWalkmesh)
                        positions.Add(GetPosition(obj));
                }
                else if (type == ObjectType.Creature || type == ObjectType.Door || type == ObjectType.Trigger)
                {
                    positions.Add(GetPosition(obj));
                }
            }

            return new SpawnClearanceGrid(positions, radius);
        }

        /// <summary>
        /// Asks the engine's collision test whether a creature at the position has room to stand: a clear step in
        /// every direction. The tile surface material ignores placeable walkmeshes, and a creature created inside or
        /// against one is nudged into it and never walks out.
        /// </summary>
        private static bool LacksStandingRoom(CNWSArea nativeArea, float x, float y, float groundHeight)
        {
            const float StepLength = 0.5f;
            const float BelowGround = 1.0f;
            const float AboveGround = 2.0f;
            if (nativeArea == null)
                return false;

            foreach (var (dx, dy) in _stepDirections)
            {
                if (nativeArea.NoNonWalkPolys(x, y, x + dx * StepLength, y + dy * StepLength,
                        groundHeight - BelowGround, groundHeight + AboveGround, 0.0f) == 0)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// The walkable points baked for an area, the same points random spawns are drawn from.
        /// Empty when the area was not baked.
        /// </summary>
        /// <param name="area">The area to retrieve walkable points for.</param>
        public static IReadOnlyList<Vector3> GetWalkablePoints(uint area)
        {
            return _walkmeshesByArea.TryGetValue(GetResRef(area), out var points)
                ? points
                : Array.Empty<Vector3>();
        }

        /// <summary>
        /// Retrieves a random location for a randomly placed placeable (resource node, terminal). These points also
        /// leave room to walk around the placeable, so it cannot block a passage. An area without such points falls
        /// back to the ordinary random spawn points.
        /// </summary>
        /// <param name="area">The area to retrieve a random location for.</param>
        /// <returns>A random location within an area.</returns>
        public static Location GetRandomPlaceableLocation(uint area)
        {
            var points = GetPlaceableSpawnPoints(area);
            if (points.Count <= 0)
                return GetRandomLocation(area);

            var position = points[Random.Next(points.Count)];
            return Location(area, position, 0.0f);
        }

        /// <summary>
        /// Returns the baked points of an area where a placeable leaves room to be walked around. The startup bake works
        /// them out for every area with a spawn table; any other area works them out on its first placeable spawn.
        /// </summary>
        /// <param name="area">The area to retrieve the points for.</param>
        /// <returns>The subset of the area's random spawn points that suit placeables.</returns>
        public static IReadOnlyList<Vector3> GetPlaceableSpawnPoints(uint area)
        {
            var resref = GetResRef(area);
            if (!_placeableSpawnPointsByArea.TryGetValue(resref, out var points))
                _placeableSpawnPointsByArea[resref] = points = BakePlaceablePoints(area);

            return points;
        }

        private static bool HasSpawnTable(uint area)
        {
            foreach (var variable in _spawnTableVariables)
            {
                if (!string.IsNullOrWhiteSpace(GetLocalString(area, variable)))
                    return true;
            }

            return false;
        }

        private static List<Vector3> BakePlaceablePoints(uint area)
        {
            var points = new List<Vector3>();
            var nativeArea = NWNXLib.g_pAppManager.m_pServerExoApp.GetAreaByGameObjectID(area);
            if (nativeArea == null || !_walkmeshesByArea.TryGetValue(GetResRef(area), out var baked))
                return points;

            var grid = new WalkableGrid(
                GetAreaSize(Dimension.Width, area) * 10f,
                GetAreaSize(Dimension.Height, area) * 10f,
                (x, y) => SampleGround(area, x, y));
            foreach (var position in baked)
            {
                if (LeavesWalkingRoom(nativeArea, grid, position))
                    points.Add(position);
            }

            return points;
        }

        private static (bool Walkable, float Height) SampleGround(uint area, float x, float y)
        {
            var location = Location(area, Vector3(x, y), 0.0f);
            var material = GetSurfaceMaterial(location);
            if (!_surfaceMaterialIsWalkable.TryGetValue(material, out var walkable))
                _surfaceMaterialIsWalkable[material] = walkable = Get2DAString("surfacemat", "Walk", material) == "1";

            return (walkable, GetGroundHeight(location));
        }

        /// <summary>
        /// Returns true when a node placed at the point leaves the ground around it connected (see
        /// <see cref="PlaceableSpawnRoom"/>). A line is walkable when the tile walkmesh carries it (cave walls and cliffs
        /// block it, see <see cref="WalkableGrid"/>) and it crosses no placeable walkmesh. NoNonWalkPolys alone sees
        /// only placeables: it reports a line through a cave wall as clear.
        /// </summary>
        private static bool LeavesWalkingRoom(CNWSArea nativeArea, WalkableGrid grid, Vector3 position)
        {
            const float BelowGround = 1.0f;
            const float AboveGround = 2.0f;
            var minZ = position.Z - BelowGround;
            var maxZ = position.Z + AboveGround;

            return PlaceableSpawnRoom.LeavesWalkingRoom(position.X, position.Y,
                (fromX, fromY, toX, toY) =>
                    grid.IsLineWalkable(fromX, fromY, toX, toY) &&
                    nativeArea.NoNonWalkPolys(fromX, fromY, toX, toY, minZ, maxZ, 0.0f) != 0);
        }

        /// <summary>
        /// Queues a random walk for the calling creature: a move to a random walk point near it (see
        /// <see cref="RandomWalkDestination"/>). With no walk point in range the creature stays put: the engine's own
        /// random walk ignores map edges, and once started the AI never interrupts it.
        /// </summary>
        public static void ActionRandomWalkInBounds()
        {
            var creature = OBJECT_SELF;
            var area = GetArea(creature);
            var position = GetPosition(creature);
            var homeLocation = GetLocalLocation(creature, "HOME_LOCATION");
            Vector3? home = GetAreaFromLocation(homeLocation) == area ? GetPositionFromLocation(homeLocation) : null;

            // A creature may wander inside the No Spawn Zones it spawned in (a camp spawned from a waypoint), judged
            // from its home rather than where it stands: a creature whose path strays into an edge zone would
            // otherwise be free to walk anywhere in it, up to the edge line.
            var allowedZones = GetNoSpawnZonesAt(area, home ?? position);

            // A creature that returns home walks only within its leash: the AI does not interrupt a move to send it home.
            var leashCenter = AI.GetAIFlag(creature).HasFlag(AIFlag.ReturnHome) ? home : null;

            var grid = CreateWalkGrid(area);
            if (RandomWalkDestination.TryPick(AreaBakeStep, position, Random.Next,
                    (int x, int y, out Vector3 point) => TryGetWalkPoint(area, x, y, allowedZones, out point), out var destination,
                    leashCenter, AI.ReturnHomeRadius, (from, to) => CanWalkStraight(area, grid, from, to)))
                ActionMoveToLocation(Location(area, destination, Random.Next(360)));
        }

        /// <summary>
        /// Creates a grid that samples an area's tile walkmesh on demand, for <see cref="CanWalkStraight"/>.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <returns>The grid; it keeps its samples, so reuse it for lines near each other.</returns>
        public static WalkableGrid CreateWalkGrid(uint area) => new(
            GetAreaSize(Dimension.Width, area) * 10f,
            GetAreaSize(Dimension.Height, area) * 10f,
            (x, y) => SampleGround(area, x, y));

        /// <summary>
        /// Returns true when a creature can walk the straight line between two points: the tile walkmesh carries it
        /// (see <see cref="WalkableGrid"/>) and it crosses no placeable walkmesh.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="grid">A grid from <see cref="CreateWalkGrid"/> for the same area.</param>
        /// <param name="from">The start of the line.</param>
        /// <param name="to">The end of the line.</param>
        /// <returns>True when nothing blocks the line.</returns>
        public static bool CanWalkStraight(uint area, WalkableGrid grid, Vector3 from, Vector3 to)
        {
            const float BelowGround = 1.0f;
            const float AboveGround = 2.0f;
            if (!grid.IsLineWalkable(from.X, from.Y, to.X, to.Y))
                return false;

            var nativeArea = NWNXLib.g_pAppManager.m_pServerExoApp.GetAreaByGameObjectID(area);
            return nativeArea.NoNonWalkPolys(from.X, from.Y, to.X, to.Y,
                Math.Min(from.Z, to.Z) - BelowGround, Math.Max(from.Z, to.Z) + AboveGround, 0.0f) != 0;
        }

        /// <summary>
        /// Returns the No Spawn Zones containing a position, as a bit per zone (see <see cref="TryGetWalkPoint"/>).
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="position">The position.</param>
        /// <returns>The zones containing the position.</returns>
        public static ulong GetNoSpawnZonesAt(uint area, Vector3 position)
        {
            // One bit per zone; the most any area has is 35.
            var zones = GetWalkNoSpawnZones(area);
            var mask = 0UL;
            for (var index = 0; index < zones.Count && index < 64; index++)
            {
                if (ObjectPlugin.GetPositionIsInTrigger(zones[index], position))
                    mask |= 1UL << index;
            }

            return mask;
        }

        /// <summary>
        /// Returns the walk point of a spawn bake lattice cell: the spawn bake's checks (inside the edge margin,
        /// walkable surface, room to stand, outside No Spawn Zones) without its distance from objects, which keeps
        /// spawns apart but would leave interiors with nowhere to walk. A walker may not walk into a No Spawn Zone, but
        /// one already inside a zone (a camp whose creatures spawn on waypoints inside it) may wander within it. Worked
        /// out on first use and cached.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="cellX">The cell's column (meters divided by the bake step).</param>
        /// <param name="cellY">The cell's row.</param>
        /// <param name="allowedZones">The No Spawn Zones the walker spawned in, from <see cref="GetNoSpawnZonesAt"/>.</param>
        /// <param name="point">The walk point, on the ground.</param>
        /// <returns>False when the cell is no walk point for this walker.</returns>
        public static bool TryGetWalkPoint(uint area, int cellX, int cellY, ulong allowedZones, out Vector3 point)
        {
            if (!_walkPointsByArea.TryGetValue(area, out var cells))
                _walkPointsByArea[area] = cells = new Dictionary<(int X, int Y), (Vector3? Point, ulong Zones)>();

            if (!cells.TryGetValue((cellX, cellY), out var cell))
            {
                var found = FindWalkPoint(area, cellX, cellY);
                cells[(cellX, cellY)] = cell = (found, found.HasValue ? GetNoSpawnZonesAt(area, found.Value) : 0UL);
            }

            point = cell.Point ?? default;
            return cell.Point.HasValue && (cell.Zones & ~allowedZones) == 0;
        }

        private static List<uint> GetWalkNoSpawnZones(uint area)
        {
            if (!_walkNoSpawnZonesByArea.TryGetValue(area, out var zones))
            {
                _walkNoSpawnZonesByArea[area] = zones = new List<uint>();
                for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
                {
                    if (GetResRef(obj) == "anti_spawn_trigg")
                        zones.Add(obj);
                }
            }

            return zones;
        }

        private static Vector3? FindWalkPoint(uint area, int cellX, int cellY)
        {
            // Same lattice range as the bake: one step in from every edge.
            if (cellX < 1 || cellY < 1 ||
                cellX >= GetAreaSize(Dimension.Width, area) * (10 / AreaBakeStep) ||
                cellY >= GetAreaSize(Dimension.Height, area) * (10 / AreaBakeStep))
                return null;

            var (walkable, groundHeight) = SampleGround(area, cellX * AreaBakeStep, cellY * AreaBakeStep);
            if (!walkable)
                return null;

            var nativeArea = NWNXLib.g_pAppManager.m_pServerExoApp.GetAreaByGameObjectID(area);
            if (LacksStandingRoom(nativeArea, cellX * AreaBakeStep, cellY * AreaBakeStep, groundHeight))
                return null;

            return Vector3(cellX * AreaBakeStep, cellY * AreaBakeStep, groundHeight);
        }

        /// <summary>
        /// Retrieves a random location from the walkmeshes in an area.
        /// </summary>
        /// <param name="area">The area to retrieve a random location for.</param>
        /// <returns>A random location within an area.</returns>
        public static Location GetRandomLocation(uint area)
        {
            return GetRandomLocation(area, GetResRef(area));
        }

        /// <summary>
        /// A random walkable location in <paramref name="area"/> from the walkmesh baked for <paramref name="templateResref"/>.
        /// An instance made from a template (Area.CreateInstance) gets a generated resref such as "nw_3" that was never
        /// baked, so callers placing things in an instance pass the template's resref (W11r).
        /// </summary>
        public static Location GetRandomLocation(uint area, string templateResref)
        {
            var resref = templateResref;
            if (string.IsNullOrEmpty(resref) || !_walkmeshesByArea.ContainsKey(resref))
                return Location(area, Vector3.Zero, 0.0f);

            var count = _walkmeshesByArea[resref].Count;
            if (count <= 0)
                return Location(area, Vector3.Zero, 0.0f);

            var index = Random.Next(count);
            var position = _walkmeshesByArea[resref][index];
            return Location(area, position, 0.0f);
        }

    }
}
