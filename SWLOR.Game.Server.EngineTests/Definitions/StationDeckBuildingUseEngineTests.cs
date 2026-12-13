using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;
using ObjectType = SWLOR.NWN.API.NWScript.Enum.ObjectType;

namespace SWLOR.Game.Server.EngineTests.Definitions;

/// <summary>
/// Every station-only building's console, and the Bank's entrance, can be used from the deck on at least three sides. Using a
/// placeable walks the user to its model's use point first, so a console whose use point lands inside its own scenery model (the
/// Shipyard's crane once stood over it) never runs its script: the player walks up and stops, and clicking it does nothing. The
/// Bank's entrance once stood deep in its building's porch, walled on two sides, and worked only from the front. Each building is
/// spawned at its slot the way <see cref="Property"/> spawns a structure, and a creature walks up to the console or entrance from
/// open floor on each side that has it and must register the use.
/// </summary>
public static class StationDeckBuildingUseEngineTests
{
    private const string ContextCreatureResref = "nw_bandit001";
    private const string WalkerResref = "civilian";
    private const float WalkSeconds = 20f;
    private const float ApproachEndDistance = 3f;
    private static readonly float[] ApproachDistances = { 6f, 8f };
    // Each side is the quarter that starts at this compass point and sweeps 67.5 degrees counter-clockwise. A console needs an
    // approach on all but one side: the building's own scenery model may stand on the last.
    private static readonly string[] Sides = { "east", "north", "west", "south" };
    private const int MinimumSides = 3;

    // Civic buildings checked here: they are entered through the door their PositionChanged event spawns beside them.
    private static readonly HashSet<StructureType> CivicBuildings = new() { StructureType.Bank };

    [EngineTest("Every station deck building's console is used by a walk from open floor on at least three sides of it",
        Category = "StationDeckUse", TimeoutSeconds = 420f)]
    public static async Task DeckBuildingConsolesCanBeWalkedUpToAndUsed(EngineTestContext ctx)
    {
        var deck = ctx.CreateInstancedArea(StationTuning.DeckAreaResref);
        var station = new WorldProperty
        {
            CustomName = "Engine Test Station",
            PropertyType = PropertyType.City,
            Layout = PropertyLayoutType.Station,
        };
        DB.Set(station);
        var created = new List<WorldProperty> { station };
        var consoles = new List<(StationDeckSlot Slot, uint Console)>();

        try
        {
            var context = ctx.SpawnCreature(ContextCreatureResref);
            await ctx.WaitFrameAsync();
            await ctx.ExecuteInCreatureContextAsync(context, () =>
            {
                foreach (var slot in StationTuning.DeckSlots.Values.Where(slot =>
                             StationBuildingRules.GetBuilding(slot.Building) != null || CivicBuildings.Contains(slot.Building)))
                {
                    var structure = new WorldProperty
                    {
                        CustomName = StationDeckRules.DescribeSlot(slot.Type),
                        PropertyType = PropertyType.Structure,
                        StructureType = slot.Building,
                        ParentPropertyId = station.Id,
                    };
                    DB.Set(structure);
                    created.Add(structure);

                    // Spawned as Property.SpawnIntoWorld spawns a structure at the position the slot gives it.
                    var detail = Property.GetStructureByType(slot.Building);
                    var placeable = CreateObject(ObjectType.Placeable, detail.Resref, Location(deck, new Vector3(slot.X, slot.Y, 0f), 0f));
                    SetPlotFlag(placeable, true);
                    Property.AssignPropertyId(placeable, structure.Id);
                    Property.ApplyStructureWorldName(placeable, structure);
                    Property.RunStructureChangedEvent(slot.Building, StructureChangeType.PositionChanged, structure, placeable);
                    consoles.Add((slot, CivicBuildings.Contains(slot.Building)
                        ? GetLocalObject(placeable, StructureChangedAction.DoorVariable)
                        : placeable));
                }
            });

            ctx.Assert(consoles.Count > CivicBuildings.Count, "The deck has a slot for at least one station-only building");
            foreach (var (slot, console) in consoles)
                ctx.Assert(GetIsObjectValid(console) && GetUseableFlag(console), $"The {StationDeckRules.DescribeSlot(slot.Type)} has a usable console");

            // Each console is approached the way a player standing near it clicks it: from open floor a few metres away on each
            // side, with a straight walk towards it that crosses no wall or scenery, so only the last steps are the engine's to
            // find. One walker at a time, so walkers never block each other.
            var grid = Walkmesh.CreateWalkGrid(deck);
            var openFloor = FindOpenFloor(deck, grid);
            ctx.Log($"{openFloor.Count} cells of open floor joined to the deck entrance");
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var results = new List<(bool Used, string Detail)>();
            foreach (var (slot, target) in consoles)
            {
                var name = StationDeckRules.DescribeSlot(slot.Type);
                var targetPosition = GetPosition(target);
                var approaches = FindApproaches(deck, grid, openFloor, targetPosition);
                if (approaches.Count < MinimumSides)
                {
                    var blocked = Enumerable.Range(0, Sides.Length).Where(side => approaches.All(approach => approach.Side != side)).Select(side => Sides[side]);
                    results.Add((false, $"{name} at ({targetPosition.X:F2}, {targetPosition.Y:F2}): open floor {ApproachDistances[0]}-{ApproachDistances[^1]} m away " +
                                        $"with a straight walk towards it on only {approaches.Count} of {Sides.Length} sides (at least {MinimumSides} needed); none from the {string.Join(", ", blocked)}"));
                }

                foreach (var (_, start) in approaches)
                {
                    var walker = CreateObject(ObjectType.Creature, WalkerResref, Location(deck, start, 0f));
                    ctx.Assert(GetIsObjectValid(walker), $"A walker spawns near the {name}");
                    ctx.Track(walker);
                    // Creatures in an area without players walk at the lowest AI level, straight into placeables.
                    SetAILevel(walker, AILevel.High);
                    server.GetPlaceableByGameObjectID(target).m_oidLastUser = OBJECT_INVALID;
                    await ctx.WaitFrameAsync();

                    AssignCommand(walker, () => ActionInteractObject(target));
                    for (var elapsed = 0f; elapsed < WalkSeconds && !Used(server, target, walker); elapsed += 0.5f)
                        await ctx.DelaySecondsAsync(0.5f);

                    var used = Used(server, target, walker);
                    var position = GetPosition(walker);
                    var detail = $"{name} at ({targetPosition.X:F2}, {targetPosition.Y:F2}): {(used ? "used" : "NOT used")} " +
                                 $"by a walker from ({start.X:F2}, {start.Y:F2}), which stopped at ({position.X:F2}, {position.Y:F2})";
                    ctx.Log(detail);
                    results.Add((used, detail));

                    AssignCommand(walker, () => ClearAllActions());
                    DestroyObject(walker);
                    await ctx.WaitFrameAsync();
                }
            }

            ctx.SetResultDetail(string.Join("; ", results.Select(result => result.Detail)));
            var unusable = results.Where(result => !result.Used).Select(result => result.Detail).ToList();
            ctx.Assert(unusable.Count == 0, $"Every deck building's console is used by a walk from open floor on at least three sides of it; unusable: {string.Join("; ", unusable)}");
        }
        finally
        {
            foreach (var structure in created)
            {
                var stateId = StationBuildingState.KeyFor(structure.Id);
                if (DB.Exists<StationBuildingState>(stateId))
                    DB.Delete<StationBuildingState>(stateId);
                if (DB.Exists<WorldProperty>(structure.Id))
                    DB.Delete<WorldProperty>(structure.Id);
            }
        }
    }

    /// <summary>
    /// The deck's open floor that players reach from where they arrive: the cells of a <see cref="WalkableGrid.CellSize"/> lattice
    /// joined to the deck entrance by straight walks between neighbouring cells. A straight walk alone cannot tell open floor from
    /// the inside of a building, because it sees only the edges of a walkmesh.
    /// </summary>
    private static HashSet<(int X, int Y)> FindOpenFloor(uint area, WalkableGrid grid)
    {
        const float Step = WalkableGrid.CellSize;
        var width = (int)(GetAreaSize(Dimension.Width, area) * 10f / Step);
        var height = (int)(GetAreaSize(Dimension.Height, area) * 10f / Step);
        var heights = new Dictionary<(int X, int Y), float>();
        Vector3 Point((int X, int Y) cell)
        {
            if (!heights.TryGetValue(cell, out var z))
                heights[cell] = z = GetGroundHeight(Location(area, new Vector3(cell.X * Step, cell.Y * Step, 0f), 0f));
            return new Vector3(cell.X * Step, cell.Y * Step, z);
        }

        var entrance = ((int)MathF.Round(StationTuning.DeckEntranceX / Step), (int)MathF.Round(StationTuning.DeckEntranceY / Step));
        var open = new HashSet<(int X, int Y)> { entrance };
        var queue = new Queue<(int X, int Y)>();
        queue.Enqueue(entrance);
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var next = (X: cell.X + dx, Y: cell.Y + dy);
                if (next.X < 1 || next.Y < 1 || next.X >= width || next.Y >= height || open.Contains(next) ||
                    !Walkmesh.CanWalkStraight(area, grid, Point(cell), Point(next)))
                    continue;

                open.Add(next);
                queue.Enqueue(next);
            }
        }

        return open;
    }

    /// <summary>
    /// Open floor near the target on each side: for each of the <see cref="Sides"/>, the first of four directions at each distance
    /// from which a straight walk to a point <see cref="ApproachEndDistance"/> metres short of the target crosses no wall or scenery,
    /// starting on open floor joined to the deck entrance. A side with no such direction has no approach.
    /// </summary>
    private static List<(int Side, Vector3 Start)> FindApproaches(uint area, WalkableGrid grid, HashSet<(int X, int Y)> openFloor, Vector3 target)
    {
        Vector3 Ground(float x, float y) => new(x, y, GetGroundHeight(Location(area, new Vector3(x, y, 0f), 0f)));
        bool OnOpenFloor(Vector3 point)
        {
            var cell = ((int)MathF.Round(point.X / WalkableGrid.CellSize), (int)MathF.Round(point.Y / WalkableGrid.CellSize));
            return openFloor.Contains(cell) &&
                   Walkmesh.CanWalkStraight(area, grid, point, Ground(cell.Item1 * WalkableGrid.CellSize, cell.Item2 * WalkableGrid.CellSize));
        }

        var approaches = new List<(int Side, Vector3 Start)>();
        for (var quarter = 0; quarter < Sides.Length; quarter++)
        {
            foreach (var distance in ApproachDistances)
            {
                var found = false;
                for (var step = 0; step < 4 && !found; step++)
                {
                    var radians = (quarter * 4 + step) * MathF.PI / 8f;
                    var (cos, sin) = (MathF.Cos(radians), MathF.Sin(radians));
                    var start = Ground(target.X + distance * cos, target.Y + distance * sin);
                    var end = Ground(target.X + ApproachEndDistance * cos, target.Y + ApproachEndDistance * sin);
                    if (!OnOpenFloor(start) || !Walkmesh.CanWalkStraight(area, grid, start, end))
                        continue;

                    approaches.Add((quarter, start));
                    found = true;
                }

                if (found)
                    break;
            }
        }

        return approaches;
    }

    private static bool Used(CServerExoApp server, uint target, uint walker) =>
        server.GetPlaceableByGameObjectID(target).m_oidLastUser == walker;
}
