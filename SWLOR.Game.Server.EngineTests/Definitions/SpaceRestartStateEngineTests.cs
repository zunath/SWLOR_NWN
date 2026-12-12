using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.Game.Server.Service.TradeService;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.EngineTests.Definitions;

/// <summary>
/// What a restart owes a player, saved and reloaded through the database the live server uses (SpaceRevampPlan sections
/// 13 and 31, restart state update): a Rift Run the restart cut short refunds its key at login, once; a freight contract
/// on time when the server went down gets its whole window again, once; a ship at a lost Wild Space station goes to the
/// station's home port through the real boot cleanup.
/// </summary>
public static class SpaceRestartStateEngineTests
{
    private const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;

    private static void InvokeSpace(string method, params object[] arguments) =>
        typeof(Space).GetMethod(method, Private)!.Invoke(null, arguments);

    /// <summary>A restart drops the in-memory incursion record; the next read loads it from the database.</summary>
    private static void ReloadIncursionRecord()
    {
        InvokeSpace("SaveIncursions");
        typeof(Space).GetField("_incursionState", Private)!.SetValue(null, null);
    }

    private static IncursionState SavedIncursions() => DB.Get<IncursionState>(IncursionState.RecordId);

    private static int CountItems(uint creature, string resref)
    {
        var count = 0;
        for (var item = GetFirstItemInInventory(creature); GetIsObjectValid(item); item = GetNextItemInInventory(creature))
        {
            if (GetResRef(item) == resref)
                count += GetItemStackSize(item);
        }

        return count;
    }

    [EngineTest("A Rift Run cut short by a restart gives its key back at the next login, once", Category = "SpaceRestartState", TimeoutSeconds = 60f)]
    public static async Task RiftRunKeyRefundSurvivesARestart(EngineTestContext ctx)
    {
        using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
        var key = RiftRunTuning.Keys.Single(x => x.TierTenths == 20);
        var run = new RiftRun { Key = key, KeyUserId = fixture.Id, KeySpendSaved = true, StartedAt = DateTime.UtcNow };
        CharacterCheckpoint.SetSaveOverride(_ => true);
        try
        {
            var before = CountItems(fixture.Creature, key.Resref);

            // The pocket opened and its spend was saved: the run is saved as open.
            await ctx.ExecuteInCreatureContextAsync(fixture.Creature, () => InvokeSpace("RecordOpenRiftRun", run));
            await ctx.WaitFrameAsync();
            ctx.Assert(SavedIncursions().OpenRiftRuns?.ContainsKey(run.Id) == true, "the open run is saved");

            // The server stops with the run open. The boot reads the saved record and owes the key user their key.
            ReloadIncursionRecord();
            await ctx.ExecuteInCreatureContextAsync(fixture.Creature, Space.RefundInterruptedRiftRuns);
            await ctx.WaitFrameAsync();
            var saved = SavedIncursions();
            ctx.Assert(saved.OpenRiftRuns?.ContainsKey(run.Id) != true, "the boot forgets the run it refunds");
            ctx.Assert(saved.PendingRiftKeyRefunds?.TryGetValue(fixture.Id, out var owed) == true && owed.Items.SequenceEqual(new[] { key.Resref }),
                "the key user is owed exactly the spent key");

            // A second boot before the login owes nothing more.
            ReloadIncursionRecord();
            await ctx.ExecuteInCreatureContextAsync(fixture.Creature, Space.RefundInterruptedRiftRuns);
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(1, SavedIncursions().PendingRiftKeyRefunds[fixture.Id].Items.Count, "keys owed after a second boot");

            // The login hands the key over and clears the debt; later logins and boots give nothing more.
            for (var cycle = 1; cycle <= 3; cycle++)
            {
                ReloadIncursionRecord();
                await ctx.ExecuteInCreatureContextAsync(fixture.Creature, () => Space.CollectRiftKeyRefund(fixture.Creature));
                await ctx.ExecuteInCreatureContextAsync(fixture.Creature, Space.RefundInterruptedRiftRuns);
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(before + 1, CountItems(fixture.Creature, key.Resref), $"cycle {cycle}: keys in the inventory");
                ctx.Assert(SavedIncursions().PendingRiftKeyRefunds?.ContainsKey(fixture.Id) != true, $"cycle {cycle}: no refund is still owed");
            }

            ctx.SetResultDetail($"An open tier 2 run saved in SPACE_INCURSIONS became a pending {key.Resref} refund at a simulated boot, a second boot added nothing, and three login and boot cycles gave exactly one key.");
        }
        finally
        {
            CharacterCheckpoint.SetSaveOverride(null);
            var state = SavedIncursions();
            if (state != null)
            {
                state.OpenRiftRuns?.Remove(run.Id);
                state.PendingRiftKeyRefunds?.Remove(fixture.Id);
                DB.Set(state);
            }

            typeof(Space).GetField("_incursionState", Private)!.SetValue(null, null);
        }
    }

    [EngineTest("A freight contract on time when the server went down gets its whole window again at login, once", Category = "SpaceRestartState", TimeoutSeconds = 60f)]
    public static async Task FreightDeadlineRestartsAfterARestart(EngineTestContext ctx)
    {
        using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
        var now = DateTime.UtcNow;
        var lastAlive = now.AddMinutes(-3);
        var boot = now.AddMinutes(-1);
        var onTime = new FreightContract
        {
            Id = "engine-restart-on-time", Origin = TradeExchangeType.Viscara, Destination = TradeExchangeType.Hutlar,
            AcceptedAt = now.AddMinutes(-30), Deadline = now.AddMinutes(10),
        };
        var late = new FreightContract
        {
            Id = "engine-restart-late", Origin = TradeExchangeType.Viscara, Destination = TradeExchangeType.MonCala,
            AcceptedAt = now.AddMinutes(-60), Deadline = now.AddMinutes(-20),
        };
        var dbPlayer = DB.Get<Player>(fixture.Id);
        dbPlayer.FreightContracts.Add(onTime);
        dbPlayer.FreightContracts.Add(late);
        DB.Set(dbPlayer);

        for (var cycle = 1; cycle <= 3; cycle++)
        {
            await ctx.ExecuteInCreatureContextAsync(fixture.Creature, () => Trade.RestartFreightDeadlines(fixture.Creature, lastAlive, boot));
            await ctx.WaitFrameAsync();
            var contracts = DB.Get<Player>(fixture.Id).FreightContracts;
            var restarted = contracts.Single(x => x.Id == onTime.Id);
            ctx.Assert(Math.Abs((restarted.Deadline - boot.AddMinutes(40)).TotalSeconds) < 1,
                $"cycle {cycle}: the on-time contract is due 40 minutes after the boot, not {restarted.Deadline:O}");
            ctx.Assert(Math.Abs((restarted.DeadlineRestartedAt - boot).TotalSeconds) < 1, $"cycle {cycle}: the restart is recorded");
            ctx.Assert(Math.Abs((contracts.Single(x => x.Id == late.Id).Deadline - late.Deadline).TotalSeconds) < 1,
                $"cycle {cycle}: the contract already late when the server went down stays late");
        }

        ctx.SetResultDetail("A contract accepted 30 minutes before a restart with 10 minutes left became due 40 minutes after the boot, saved and reloaded three times without growing; a contract already late when the server went down kept its deadline.");
    }

    [EngineTest("A restart sends a ship from a lost Wild Space station to the station's home port", Category = "SpaceRestartState", TimeoutSeconds = 90f)]
    public static async Task LostWildSpaceStationShipGoesToTheHomePort(EngineTestContext ctx)
    {
        var anchor = StationTuning.Anchors.First(x => x.IsWildSpace);
        var homePlanet = Planet.GetPlanetByType(anchor.HomePlanet);
        var homeLanding = GetWaypointByTag(homePlanet.LandingWaypointTag);
        var homeOrbit = GetWaypointByTag(homePlanet.SpaceOrbitWaypointTag);
        var faraway = Planet.GetPlanetByType(anchor.HomePlanet == PlanetType.Viscara ? PlanetType.Korriban : PlanetType.Viscara);
        var farawayLanding = GetWaypointByTag(faraway.LandingWaypointTag);
        var farawayOrbit = GetWaypointByTag(faraway.SpaceOrbitWaypointTag);
        foreach (var waypoint in new[] { homeLanding, homeOrbit, farawayLanding, farawayOrbit })
            ctx.Assert(GetIsObjectValid(waypoint), $"waypoint {GetTag(waypoint)} resolves in the packed module");
        ctx.Assert(GetIsObjectValid(Area.GetAreaByResref(anchor.AreaResref)), $"{anchor.AreaResref} is in the packed module");

        var property = new WorldProperty
        {
            CustomName = "Engine Test Wild Space Starship",
            PropertyType = PropertyType.Starship,
            Positions = new Dictionary<PropertyLocationType, PropertyLocation>
            {
                [PropertyLocationType.DockPosition] = new() { InstancePropertyId = Guid.NewGuid().ToString(), X = 3f, Y = 4f },
                [PropertyLocationType.SpacePosition] = new() { AreaResref = anchor.AreaResref, X = anchor.X + 6f, Y = anchor.Y - 4f },
                [PropertyLocationType.LastNPCDockPosition] = ToPropertyLocation(GetLocation(farawayLanding)),
                [PropertyLocationType.LastNPCSpacePosition] = ToPropertyLocation(GetLocation(farawayOrbit)),
            },
        };
        DB.Set(property);
        var context = ctx.SpawnCreature("nw_bandit001");
        try
        {
            await ctx.WaitFrameAsync();
            for (var cycle = 1; cycle <= 2; cycle++)
            {
                await ctx.ExecuteInCreatureContextAsync(context, () =>
                    typeof(Property).GetMethod("CleanUpData", Private)!.Invoke(null, null));
                await ctx.WaitFrameAsync();
                var positions = DB.Get<WorldProperty>(property.Id).Positions;
                AssertAt(ctx, positions[PropertyLocationType.DockPosition], homeLanding, $"cycle {cycle}: dock at {anchor.HomePlanet}");
                AssertAt(ctx, positions[PropertyLocationType.SpacePosition], homeOrbit, $"cycle {cycle}: orbit at {anchor.HomePlanet}");
                AssertAt(ctx, positions[PropertyLocationType.LastNPCDockPosition], homeLanding, $"cycle {cycle}: the home port is the safe dock");
                ctx.Assert(string.IsNullOrEmpty(positions[PropertyLocationType.DockPosition].InstancePropertyId), $"cycle {cycle}: no player starport");
            }

            ctx.SetResultDetail($"Property.CleanUpData (the module-load cleanup) moved a ship docked at a lost station by anchor {anchor.Id} in {anchor.AreaResref}, whose last NPC dock was {GetResRef(GetArea(farawayLanding))}, to its home port {anchor.HomePlanet} ({GetResRef(GetArea(homeLanding))}), and a second boot left it there.");
        }
        finally
        {
            DB.Delete<WorldProperty>(property.Id);
        }
    }

    private static PropertyLocation ToPropertyLocation(Location location)
    {
        var position = GetPositionFromLocation(location);
        return new PropertyLocation
        {
            AreaResref = GetResRef(GetAreaFromLocation(location)),
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            Orientation = GetFacingFromLocation(location),
        };
    }

    private static void AssertAt(EngineTestContext ctx, PropertyLocation actual, uint waypoint, string label)
    {
        var expected = GetLocation(waypoint);
        var position = GetPositionFromLocation(expected);
        ctx.Assert(actual != null, $"{label}: the position is recorded");
        ctx.AssertEqual(GetResRef(GetAreaFromLocation(expected)), actual.AreaResref, $"{label}: area");
        ctx.Assert(Math.Abs(actual.X - position.X) < 0.01f && Math.Abs(actual.Y - position.Y) < 0.01f,
            $"{label}: position ({actual.X:F2}, {actual.Y:F2}) matches ({position.X:F2}, {position.Y:F2})");
    }
}
