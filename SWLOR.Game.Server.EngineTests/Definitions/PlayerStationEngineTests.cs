using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions;

public static class PlayerStationEngineTests
{
    private const string ContextCreatureResref = "nw_bandit001";

    [EngineTest("Every station anchor site is a waypoint in its space area", Category = "PlayerStation")]
    public static Task AnchorsArePlacedInTheModule(EngineTestContext ctx)
    {
        foreach (var anchor in StationTuning.Anchors)
        {
            var waypoint = GetWaypointByTag(anchor.Tag);
            ctx.Assert(GetIsObjectValid(waypoint), $"{anchor.Tag} exists");
            ctx.AssertEqual(anchor.AreaResref, GetResRef(GetArea(waypoint)), $"{anchor.Tag} area");
        }

        ctx.Assert(GetIsObjectValid(Area.GetAreaByResref(StationTuning.DeckAreaResref)) ||
                   Property.GetAllInstanceAreaResrefs().Contains(StationTuning.DeckAreaResref),
            "the station deck is an instance template");
        return Task.CompletedTask;
    }

    [EngineTest("A station's exterior stands beside its anchor with a docking point for its Starports", Category = "PlayerStation")]
    public static async Task ExteriorSpawnsAtTheAnchor(EngineTestContext ctx)
    {
        var anchor = StationRules.GetAnchor("Dantooine1");
        var station = CreateStation(anchor.Id);

        try
        {
            await RunInScriptContextAsync(ctx, () => Station.SpawnExterior(station));

            var anchorWaypoint = GetWaypointByTag(anchor.Tag);
            var dockingPoint = GetNearestObjectByTag("spc_dock", anchorWaypoint);
            ctx.Assert(GetIsObjectValid(dockingPoint), "a docking point stands at the anchor");
            ctx.AssertEqual(station.Id, GetLocalString(dockingPoint, Station.StationCityVariable), "the docking point names the station");
            ctx.AssertEqual(anchor.Tag, GetLocalString(dockingPoint, "STARPORT_TELEPORT_WAYPOINT"), "ships launch at the anchor");
            ctx.AssertEqual((int)anchor.HomePlanet, GetLocalInt(dockingPoint, "PLANET_TYPE_ID"), "the docking point serves the home port");
            ctx.Assert(GetDistanceBetween(dockingPoint, anchorWaypoint) < 1f, "the docking point is at the anchor");

            var model = GetNearestObjectByTag(StationTuning.ExteriorTag, anchorWaypoint);
            ctx.Assert(GetIsObjectValid(model), "the station model stands near the anchor");
            ctx.AssertEqual(station.CustomName, GetName(model), "the station model carries the station's name");
            ctx.Assert(Station.GetStationAtAnchor(anchor.Id)?.Id == station.Id, "the anchor site is taken");
        }
        finally
        {
            await RunInScriptContextAsync(ctx, () => Station.DespawnExterior(station.Id));
            DeleteAll(new[] { station });
        }
    }

    [EngineTest("Retrieving a station's Starport returns ships with no safe dock to the station's home port", Category = "PlayerStation")]
    public static async Task StarportRetrievalUsesTheHomePort(EngineTestContext ctx)
    {
        var station = CreateStation("Tatooine2");
        var building = CreateProperty(PropertyType.Structure, station.Id);
        building.StructureType = StructureType.Starport;
        var interior = CreateProperty(PropertyType.Starport, building.Id);
        building.ChildPropertyIds[PropertyChildType.Interior] = new List<string> { interior.Id };
        DB.Set(building);
        var ship = CreateProperty(PropertyType.Starship, string.Empty);
        ship.ChildPropertyIds[PropertyChildType.RegisteredStarport] = new List<string> { interior.Id };
        ship.Positions[PropertyLocationType.DockPosition] = new PropertyLocation { InstancePropertyId = interior.Id };
        ship.Positions[PropertyLocationType.SpacePosition] = new PropertyLocation { AreaResref = "tatooineorbit" };
        DB.Set(ship);
        interior.ChildPropertyIds[PropertyChildType.Starship] = new List<string> { ship.Id };
        DB.Set(interior);
        var created = new List<WorldProperty> { station, building, interior, ship };

        try
        {
            await RunInScriptContextAsync(ctx, () =>
                Property.RunStructureChangedEvent(StructureType.Starport, StructureChangeType.Retrieved, building, OBJECT_INVALID));

            var tatooine = Planet.GetPlanetByType(PlanetType.Tatooine);
            var landing = GetResRef(GetArea(GetWaypointByTag(tatooine.LandingWaypointTag)));
            ctx.AssertEqual(landing, DB.Get<WorldProperty>(ship.Id).Positions[PropertyLocationType.DockPosition].AreaResref,
                "a ship with no safe dock goes to the station's home port");
        }
        finally
        {
            DeleteAll(created);
        }
    }

    private const RecipeType CapitalDeed = RecipeType.ShipDeedCzerkaArmoredTransport;
    private const string ConsoleResref = "plc_invisobj";

    [EngineTest("A Capital hull's craft starts its construction, deposits pay its days, and its claimed deed survives two save and reloads",
        Category = "PlayerStation", TimeoutSeconds = 240f)]
    public static async Task CapitalConstructionBuildsAndDeliversTheDeed(EngineTestContext ctx)
    {
        var station = CreateStation("Tatooine2");
        var shipyard = CreateProperty(PropertyType.Structure, station.Id);
        shipyard.StructureType = StructureType.Shipyard;
        DB.Set(shipyard);
        var created = new List<WorldProperty> { station, shipyard };
        var detail = Craft.GetRecipe(CapitalDeed);
        string jobId = null;
        byte[] characterFile = null;
        Player record = null;
        string deedName = null;

        try
        {
            using (var fixture = await PlayerAbilityFixture.CreateAsync(ctx))
            {
                var player = fixture.Creature;
                fixture.Update(saved =>
                {
                    saved.Skills[SkillType.Engineering].Rank = 50;
                    saved.CitizenPropertyId = station.Id;
                });

                // The Shipyard console beside the builder, linked to the Shipyard building.
                var console = CreateObject(ObjectType.Placeable, ConsoleResref, ctx.GetArenaLocation(1f), false, StationBuildings.ShipyardTag);
                ctx.Track(console);
                SetLocalString(console, "PROPERTY_ID", shipyard.Id);

                await ctx.ExecuteInCreatureContextAsync(player, () =>
                {
                    foreach (var (resref, quantity) in detail.Components)
                    {
                        for (var count = 0; count < quantity; count++)
                            CreateItemOnObject(resref, player);
                    }

                    GiveGoldToCreature(player, 5_000_000);
                });
                await ctx.WaitFrameAsync();

                // The craft: its success saves the deed in a job instead of the inventory.
                CraftSession session = null;
                await ctx.ExecuteInCreatureContextAsync(player, () =>
                {
                    ctx.AssertEqual(string.Empty, StationBuildings.GetShipyardError(player), "the builder stands at a Shipyard that admits them");
                    var start = CraftSessionService.Start(player, new CraftSessionStartRequest(CapitalDeed, OBJECT_INVALID, new uint[0]));
                    ctx.Assert(start.Succeeded, $"the Capital deed starts: {start.Message}");
                    session = start.Session;
                });
                await ctx.WaitFrameAsync();

                await ctx.ExecuteInCreatureContextAsync(player, () =>
                {
                    var success = CraftSessionService.Succeed(player, session, new MinigameMeter(100, 100), 10);
                    ctx.Assert(success is { ConstructionStarted: true }, "the success starts the hull's construction");
                    ctx.AssertEqual(0, CountItems(player, detail.Resref), "the deed is not in the inventory yet");

                    var job = CapitalConstruction.GetJob(fixture.Id);
                    ctx.Assert(job != null, "the builder has a construction job");
                    jobId = job.Id;
                    ctx.AssertEqual(shipyard.Id, job.ShipyardBuildingId, "the job is at the Shipyard the craft used");
                    ctx.AssertEqual(CapitalConstructionStatus.Paused, job.Status, "a new job waits for a deposit");
                    ctx.AssertEqual(700, job.RequiredProgress, "a Standard hull takes seven work-days");

                    var again = CraftSessionService.Start(player, new CraftSessionStartRequest(CapitalDeed, OBJECT_INVALID, new uint[0]));
                    ctx.Assert(!again.Succeeded, "a second Capital craft is refused while the first is under construction");
                });

                // A deposit short of a day: the escrow takes it once the character file holds the payment, and the job stays paused.
                await DepositAsync(ctx, player, jobId, 400_000);
                await ctx.WaitUntilAsync(() => DB.Get<CapitalConstructionJob>(jobId).Escrow == 400_000, 10f, "the escrow takes the first deposit");
                ctx.AssertEqual(CapitalConstructionStatus.Paused, DB.Get<CapitalConstructionJob>(jobId).Status, "400,000 does not pay a day");

                // The deposit that covers a day starts it at once.
                await DepositAsync(ctx, player, jobId, 305_000);
                await ctx.WaitUntilAsync(() => DB.Get<CapitalConstructionJob>(jobId).Status == CapitalConstructionStatus.Building, 10f,
                    "the job starts a day once the escrow covers one");
                var building = DB.Get<CapitalConstructionJob>(jobId);
                ctx.AssertEqual(0L, building.Escrow, "the day's charge left the escrow");
                ctx.AssertEqual(705_000L, building.TotalCharged, "one day was charged");

                // The rest of the hull.
                await DepositAsync(ctx, player, jobId, 4_230_000);
                await ctx.WaitUntilAsync(() => DB.Get<CapitalConstructionJob>(jobId).Escrow == 4_230_000, 10f, "the escrow takes the rest");

                await ctx.ExecuteInCreatureContextAsync(player, () =>
                {
                    CapitalConstruction.ShiftForTest(player, 3);
                    var job = DB.Get<CapitalConstructionJob>(jobId);
                    ctx.AssertEqual(300, job.Progress, "three days passed");
                    ctx.AssertEqual(CapitalConstructionStatus.Building, job.Status, "the fourth day is paid and running");

                    CapitalConstruction.ShiftForTest(player, 4);
                    job = DB.Get<CapitalConstructionJob>(jobId);
                    ctx.AssertEqual(CapitalConstructionStatus.Complete, job.Status, "seven paid days build the hull");
                    ctx.AssertEqual(4_935_000L, job.TotalCharged, "the hull cost its seven work-days");
                    ctx.AssertEqual(65_000, GetGold(player), "the builder paid 4,935,000 of 5,000,000");

                    ctx.AssertEqual(string.Empty, CapitalConstruction.Claim(player, jobId, shipyard.Id), "the builder claims the deed");
                    ctx.Assert(!DB.Exists<CapitalConstructionJob>(jobId), "a claimed job is gone");
                    var deed = Snapshot(player).First(item => GetResRef(item) == detail.Resref);
                    ctx.Assert(GetLocalBool(deed, Item.PlayerProducedItemVariable), "the claimed deed is the crafted one");
                    deedName = GetName(deed);
                });

                ctx.Assert(!DB.Exists<CapitalConstructionReceipt>(CapitalConstructionReceipt.KeyFor(jobId)), "a job whose deposits all settled leaves no receipt");

                // Two deposits settle against the claimed hull: one it never took comes back whole, and one it credited before a stop
                // (its receipt) returns only what the escrow did not take. Each refund stays journaled until a character file holds it.
                await ctx.ExecuteInCreatureContextAsync(player, () =>
                {
                    DB.Set(new CapitalConstructionReceipt
                    {
                        Id = CapitalConstructionReceipt.KeyFor(jobId),
                        CreditedDeposits = new Dictionary<string, long> { ["credited-deposit"] = 3_000 },
                    });
                    var dbPlayer = DB.Get<Player>(fixture.Id);
                    dbPlayer.PendingConstructionDeposits ??= new List<PendingConstructionDeposit>();
                    var sequence = NwnCraftSessionWorld.Instance.ExportedSequence(player);
                    dbPlayer.PendingConstructionDeposits.Add(new PendingConstructionDeposit { Id = "orphan-deposit", JobId = jobId, Amount = 20_000, Sequence = sequence });
                    dbPlayer.PendingConstructionDeposits.Add(new PendingConstructionDeposit { Id = "credited-deposit", JobId = jobId, Amount = 10_000, Sequence = sequence });
                    DB.Set(dbPlayer);

                    ctx.Assert(CapitalConstruction.CreditDeposits(player), "the deposits for the claimed hull settle");
                    ctx.AssertEqual(88_000, GetGold(player), "the uncredited deposit comes back whole, the credited one only its excess");
                    var kept = DB.Get<Player>(fixture.Id).PendingConstructionDeposits;
                    ctx.AssertEqual(2, kept.Count, "both refunds are kept until a character file holds them");
                    ctx.Assert(kept.All(x => x.RefundSequence > NwnCraftSessionWorld.Instance.ExportedSequence(player)),
                        "each refund carries a sequence the character file does not hold yet");
                });

                await ctx.WaitUntilAsync(() => !DB.Exists<CapitalConstructionReceipt>(CapitalConstructionReceipt.KeyFor(jobId)), 15f,
                    "once the character file holds the refunds, the deposits and the receipt are gone");
                ctx.AssertEqual(0, DB.Get<Player>(fixture.Id).PendingConstructionDeposits.Count, "no deposit is left after the export");

                await ctx.ExecuteInCreatureContextAsync(player, () => characterFile = SavedCharacterMigration.SaveFile(player));
                record = SavedCharacterMigration.CopyRecord(DB.Get<Player>(fixture.Id));
            }

            // The deed is an ordinary item now: it stays through two saves and reloads.
            for (var reload = 1; reload <= 2; reload++)
            {
                using var login = await PlayerAbilityFixture.CreateFromCharacterAsync(ctx, characterFile, record, 3f);
                var character = login.Creature;
                var label = $"reload {reload}";
                await ctx.ExecuteInCreatureContextAsync(character, () =>
                {
                    CapitalConstruction.RecoverAtLogin(character);
                    CapitalConstruction.CreditDeposits(character, atLogin: true);
                    ctx.Assert(DB.Get<Player>(login.Id).PendingConstructionDeposits?.Count is null or 0,
                        $"{label}: a refund the file holds is forgotten, not given again");
                    ctx.AssertEqual(1, CountItems(character, detail.Resref), $"{label}: the deed is in the inventory once");
                    var deed = Snapshot(character).First(item => GetResRef(item) == detail.Resref);
                    ctx.AssertEqual(deedName, GetName(deed), $"{label}: the deed keeps its name");
                    ctx.Assert(GetLocalBool(deed, Item.PlayerProducedItemVariable), $"{label}: the deed is still the crafted one");
                    ctx.Assert(CapitalConstruction.GetJob(login.Id) == null, $"{label}: no job comes back");
                    ctx.AssertEqual(88_000, GetGold(character), $"{label}: the gold paid stays paid, and the refunds stay given");
                    characterFile = SavedCharacterMigration.SaveFile(character);
                });
                record = SavedCharacterMigration.CopyRecord(DB.Get<Player>(login.Id));

                if (reload == 2)
                {
                    // A refund given just before a stop that the loaded file lacks is given again at login.
                    await ctx.ExecuteInCreatureContextAsync(character, () =>
                    {
                        var dbPlayer = DB.Get<Player>(login.Id);
                        dbPlayer.PendingConstructionDeposits ??= new List<PendingConstructionDeposit>();
                        dbPlayer.PendingConstructionDeposits.Add(new PendingConstructionDeposit
                        {
                            Id = "lost-refund",
                            JobId = jobId,
                            Amount = 5_000,
                            Sequence = 1,
                            Refund = 5_000,
                            RefundSequence = NwnCraftSessionWorld.Instance.LoadedSequence(character) + 1,
                        });
                        DB.Set(dbPlayer);

                        ctx.Assert(CapitalConstruction.CreditDeposits(character, atLogin: true), "the lost refund settles");
                        ctx.AssertEqual(93_000, GetGold(character), "a refund the loaded file lacks is given again");
                    });
                }
            }
        }
        finally
        {
            if (jobId != null && DB.Exists<CapitalConstructionJob>(jobId))
                DB.Delete<CapitalConstructionJob>(jobId);
            if (jobId != null && DB.Exists<CapitalConstructionReceipt>(CapitalConstructionReceipt.KeyFor(jobId)))
                DB.Delete<CapitalConstructionReceipt>(CapitalConstructionReceipt.KeyFor(jobId));
            var stateId = StationBuildingState.KeyFor(shipyard.Id);
            if (DB.Exists<StationBuildingState>(stateId))
                DB.Delete<StationBuildingState>(stateId);
            DeleteAll(created);
        }
    }

    private static async Task DepositAsync(EngineTestContext ctx, uint player, string jobId, int amount)
    {
        await ctx.ExecuteInCreatureContextAsync(player, () =>
            ctx.AssertEqual(string.Empty, CapitalConstruction.Deposit(player, jobId, amount), $"the deposit of {amount} is accepted"));
    }

    private static List<uint> Snapshot(uint creature)
    {
        var items = new List<uint>();
        for (var item = GetFirstItemInInventory(creature); GetIsObjectValid(item); item = GetNextItemInInventory(creature))
            items.Add(item);
        return items;
    }

    private static int CountItems(uint creature, string resref) =>
        Snapshot(creature).Where(item => GetResRef(item) == resref).Sum(item => Math.Max(1, GetItemStackSize(item)));

    private static WorldProperty CreateStation(string anchorId)
    {
        var anchor = StationRules.GetAnchor(anchorId);
        var station = new WorldProperty
        {
            CustomName = "Engine Test Station",
            PropertyType = PropertyType.City,
            Layout = PropertyLayoutType.Station,
            ParentPropertyId = anchor.AreaResref,
            StationAnchorId = anchor.Id,
        };
        station.Upgrades[PropertyUpgradeType.CityLevel] = 2;
        DB.Set(station);
        return station;
    }

    private static async Task RunInScriptContextAsync(EngineTestContext ctx, Action action)
    {
        var creature = ctx.SpawnCreature(ContextCreatureResref);
        await ctx.WaitFrameAsync();
        await ctx.ExecuteInCreatureContextAsync(creature, action);
    }

    private static WorldProperty CreateProperty(PropertyType type, string parentPropertyId)
    {
        var property = new WorldProperty
        {
            CustomName = $"Engine Test {type}",
            PropertyType = type,
            ParentPropertyId = parentPropertyId
        };
        DB.Set(property);
        return property;
    }

    private static void DeleteAll(IEnumerable<WorldProperty> properties)
    {
        foreach (var property in properties)
        {
            if (DB.Exists<WorldProperty>(property.Id))
                DB.Delete<WorldProperty>(property.Id);
        }
    }
}
