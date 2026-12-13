using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.NWN.API.NWScript.Enum;
using ObjectType = SWLOR.NWN.API.NWScript.Enum.ObjectType;

namespace SWLOR.Game.Server.EngineTests.Definitions;

/// <summary>
/// Every starship interior can be walked from its entrance to its ship computer. The pilot and the crew arrive at the entrance and
/// must reach the bridge on foot. A player's walk stops at a closed door (the client plans it to end there), so a starship interior
/// opens its unlocked doors when it is created. The test creates each interior, runs its layout's spawn action, and walks a creature
/// that cannot open doors from the entrance to the ship computer.
/// </summary>
public static class StarshipInteriorWalkEngineTests
{
    private const string WalkerResref = "civilian";
    private const string EntranceTag = "PROPERTY_ENTRANCE";
    private const string ShipComputerTag = "ShipComputer";
    private const float WalkSeconds = 90f;
    private const float ArriveDistance = 3f;
    private const float LegArriveDistance = 1.5f;
    private const float PollSeconds = 0.5f;
    private const float StillSeconds = 5f;

    // The engine plans no single walk along the Corvette's route: it leaves the entrance heading away from the bridge, through two
    // doors south of it, before turning north. A player walks it in two clicks, and so does the test.
    private static readonly Dictionary<string, Vector3[]> Legs = new()
    {
        ["ship_corv_v"] = new[] { new Vector3(65f, 75f, 0f) },
    };

    [EngineTest("Every starship interior is walked from its entrance to its ship computer, through its doors",
        Category = "StarshipInteriorWalk", TimeoutSeconds = 900f)]
    public static async Task StarshipInteriorsCanBeWalkedFromTheEntranceToTheShipComputer(EngineTestContext ctx)
    {
        // The interiors of the hulls players can own (the legacy starship1_int is only the shuttle's fallback).
        var layouts = RevampShipCatalog.Hulls
            .Select(hull => Property.GetLayoutByType(hull.Layout))
            .Where(layout => !string.IsNullOrWhiteSpace(layout.AreaInstanceResref))
            .GroupBy(layout => layout.AreaInstanceResref)
            .OrderBy(group => group.Key)
            .Select(group => group.First())
            .ToList();
        ctx.Assert(layouts.Count > 0, "At least one starship layout has an interior");

        var results = new List<(bool Arrived, string Detail)>();
        foreach (var layout in layouts)
        {
            var resref = layout.AreaInstanceResref;
            var area = ctx.CreateInstancedArea(resref);
            await ctx.WaitFrameAsync();
            // The spawn action the property system runs when it creates the interior.
            layout.OnSpawnAction?.Invoke(area);
            // Doors take a moment to swing open.
            await ctx.DelaySecondsAsync(2f);

            var entrance = FindByTag(area, ObjectType.Waypoint, EntranceTag);
            var computer = FindByTag(area, ObjectType.Placeable, ShipComputerTag);
            if (!GetIsObjectValid(entrance) || !GetIsObjectValid(computer))
            {
                results.Add((false, $"{resref}: no {(GetIsObjectValid(entrance) ? ShipComputerTag : EntranceTag)}"));
                continue;
            }

            var start = GetPosition(entrance);
            var walker = CreateObject(ObjectType.Creature, WalkerResref, Location(area, start, 0f));
            ctx.Assert(GetIsObjectValid(walker), $"A walker spawns at the {resref} entrance");
            ctx.Track(walker);
            // Creatures in an area without players walk at the lowest AI level, straight into walls and doors.
            SetAILevel(walker, AILevel.High);
            // Like a player's walk, the walker stops at a closed door: without a blocked script it never opens one.
            SetEventScript(walker, EventScript.Creature_OnBlockedByDoor, string.Empty);
            await ctx.WaitFrameAsync();

            if (Legs.TryGetValue(resref, out var legs))
            {
                foreach (var leg in legs)
                {
                    var point = Location(area, leg, 0f);
                    AssignCommand(walker, () => ActionMoveToLocation(point));
                    await WalkAsync(ctx, walker, () => System.Numerics.Vector3.Distance(GetPosition(walker), leg) <= LegArriveDistance);
                }
            }

            AssignCommand(walker, () => ActionMoveToObject(computer, false, 1.5f));
            await WalkAsync(ctx, walker, () => GetDistanceBetween(walker, computer) <= ArriveDistance);

            var arrived = GetDistanceBetween(walker, computer) <= ArriveDistance;
            var stop = GetPosition(walker);
            var target = GetPosition(computer);
            var doors = DescribeDoors(area);
            var detail = $"{resref}: {(arrived ? "reached" : "did NOT reach")} the ship computer at ({target.X:F1}, {target.Y:F1}) " +
                         $"from the entrance at ({start.X:F1}, {start.Y:F1}), stopping at ({stop.X:F1}, {stop.Y:F1}); doors: {doors}";
            ctx.Log(detail);
            results.Add((arrived, detail));

            AssignCommand(walker, () => ClearAllActions());
            DestroyObject(walker);
            await ctx.WaitFrameAsync();
        }

        ctx.SetResultDetail(string.Join("; ", results.Select(result => result.Detail)));
        var stuck = results.Where(result => !result.Arrived).Select(result => result.Detail).ToList();
        ctx.Assert(stuck.Count == 0, $"Every starship interior is walked from its entrance to its ship computer; stuck: {string.Join("; ", stuck)}");
    }

    /// <summary>
    /// Waits until the walker arrives, stands still for <see cref="StillSeconds"/> (stopped at a door or a wall), or runs out of time.
    /// </summary>
    private static async Task WalkAsync(EngineTestContext ctx, uint walker, Func<bool> arrived)
    {
        var last = GetPosition(walker);
        var still = 0f;
        for (var elapsed = 0f; elapsed < WalkSeconds && still < StillSeconds && !arrived(); elapsed += PollSeconds)
        {
            await ctx.DelaySecondsAsync(PollSeconds);
            var now = GetPosition(walker);
            still = System.Numerics.Vector3.Distance(now, last) < 0.2f ? still + PollSeconds : 0f;
            last = now;
        }
    }

    private static uint FindByTag(uint area, ObjectType type, string tag)
    {
        for (var obj = GetFirstObjectInArea(area, type); GetIsObjectValid(obj); obj = GetNextObjectInArea(area, type))
        {
            if (GetTag(obj) == tag)
                return obj;
        }

        return OBJECT_INVALID;
    }

    private static string DescribeDoors(uint area)
    {
        var doors = new List<string>();
        for (var door = GetFirstObjectInArea(area, ObjectType.Door); GetIsObjectValid(door); door = GetNextObjectInArea(area, ObjectType.Door))
        {
            var position = GetPosition(door);
            doors.Add($"{GetTag(door)} ({position.X:F1}, {position.Y:F1}) {(GetLocked(door) ? "locked" : "unlocked")} {(GetIsOpen(door) ? "open" : "closed")}");
        }

        return doors.Count == 0 ? "none" : string.Join(", ", doors);
    }
}
