using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.ItemDefinition;
using SWLOR.Game.Server.Feature.LootTableDefinition;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service.FactionAgentService;
using SWLOR.Game.Server.Service.FactionService;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Rift Runs (plan section 31): the Rift Keys and where they drop, the pocket template and who enters it, the chambers
/// in sequence, the timer, the payout and the collapse. Numbers come from tools/SpaceRevampBalance/events.py
/// (RiftRunTuning).
/// </summary>
public class RiftRunTests
{
    private static readonly DateTime Start = new(2026, 10, 28, 12, 0, 0, DateTimeKind.Utc);

    private static string Root()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        directory.Should().NotBeNull();
        return directory!.FullName;
    }

    private static string ReadSource(params string[] relativePath) =>
        File.ReadAllText(relativePath.Aggregate(Path.Combine(Root(), "SWLOR.Game.Server"), Path.Combine));

    private static JsonDocument Module(string kind, string resref) =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root(), "Module", kind, $"{resref}.{kind}.json")));

    private static Func<int, int> Rolls(params int[] values)
    {
        var index = 0;
        return max => Math.Min(values[Math.Min(index++, values.Length - 1)], max - 1);
    }

    private static RiftRun Run(int tierTenths = 30, int ships = 1) =>
        new() { Key = RiftRunTuning.Keys.Single(x => x.TierTenths == tierTenths), Ships = ships, StartedAt = Start, NextAt = Start.AddSeconds(5) };

    // Keys

    [Test]
    public void Keys_ComeInTiersOneToFiveAndFivePointFive()
    {
        RiftRunTuning.Keys.Select(x => x.TierTenths).Should().Equal(10, 20, 30, 40, 50, 55);
        RiftRunTuning.Keys.Select(x => x.Resref).Should().Equal("rift_key_t1", "rift_key_t2", "rift_key_t3", "rift_key_t4", "rift_key_t5", "rift_key_t55");
        RiftRunTuning.Keys.Last().Resref.Should().Be(WildSpaceTuning.RiftKeyResref);
        RiftRunTuning.Keys.Select(x => x.TierLabel).Should().Equal("1", "2", "3", "4", "5", "5.5");
        RiftRunTuning.Keys.Select(x => x.CreaturePrefix).Should().Equal("t1", "t2", "t3", "t4", "t5", "rr");
        RiftRunTuning.Keys.Last().LootTable.Should().Be("SPACE_ELITE_WS");

        var models = new HashSet<int>();
        foreach (var key in RiftRunTuning.Keys)
        {
            using var uti = Module("uti", key.Resref);
            var root = uti.RootElement;
            root.GetProperty("LocalizedName").GetProperty("value").GetProperty("0").GetString().Should().Be(key.Name);
            root.GetProperty("BaseItem").GetProperty("value").GetInt32().Should().Be(24, "a miscellaneous small item, as the tier 5.5 key");
            models.Add(root.GetProperty("ModelPart1").GetProperty("value").GetInt32()).Should().BeTrue("each key has its own keycard model");
            root.TryGetProperty("VarTable", out _).Should().BeFalse("keys drop and are sold, so they are not NO_ECONOMY");
            var property = root.GetProperty("PropertiesList").GetProperty("value").EnumerateArray().Single();
            property.GetProperty("PropertyName").GetProperty("value").GetInt32().Should().Be(15, "an Activate Item property to use it");
            root.GetProperty("Cost").GetProperty("value").GetInt32().Should().BePositive();
            key.BaseCredits.Should().BePositive();
        }

        new RiftKeyItemDefinition().BuildItems().Keys.Should().BeEquivalentTo(RiftRunTuning.Keys.Select(x => x.Resref));
    }

    [Test]
    public void Keys_DropFromAcesWildSpaceAndSalvageAndAreSoldAtFactionStores()
    {
        RiftRunRules.KeyForTier(1).Resref.Should().Be("rift_key_t1");
        RiftRunRules.KeyForTier(5).Resref.Should().Be("rift_key_t5");
        RiftRunRules.KeyForTier(6).Resref.Should().Be("rift_key_t55");
        RiftRunRules.KeyForTier(3, true).Resref.Should().Be("rift_key_t55");
        RiftRunRules.NextKey(RiftRunRules.KeyForTier(4))!.Resref.Should().Be("rift_key_t5");
        RiftRunRules.NextKey(RiftRunRules.KeyForTier(5))!.Resref.Should().Be("rift_key_t55");
        RiftRunRules.NextKey(RiftRunRules.KeyForTier(6)).Should().BeNull();

        // Aces: their tier's key in their own table.
        var aceTables = new SpaceAceLootTableDefinition().BuildLootTables();
        foreach (var ace in SWLOR.Game.Server.Feature.ShipRewardDefinition.RevampAceCatalog.Aces)
            aceTables[ace.LootTable].Should().Contain(x => x.Resref == (ace.WildSpace ? "rift_key_t55" : RiftRunRules.KeyForTier(ace.Tier).Resref), ace.Tag);
        foreach (var key in RiftRunTuning.Keys.Take(5))
            aceTables.Values.SelectMany(x => x).Should().Contain(x => x.Resref == key.Resref, "every tier 1-5 key has an ace source");

        // Wild Space: the W12c tables already drop the tier 5.5 key.
        new SpaceLootTableDefinition().BuildLootTables()["SPACE_BASIC_WS_RARES"].Should().Contain(x => x.Resref == "rift_key_t55");

        // Salvage: after every other rare-find share (elite design 20, ship 5, torpedo 0), the next 5 are the key.
        ShipRareFindRules.Roll(3, WreckDifficulty.Elite, Rolls(25)).Should().Equal("rift_key_t3");
        ShipRareFindRules.Roll(3, WreckDifficulty.Elite, Rolls(29)).Should().Equal("rift_key_t3");
        ShipRareFindRules.Roll(3, WreckDifficulty.Elite, Rolls(30)).Should().BeEmpty();
        ShipRareFindRules.Roll(6, WreckDifficulty.Elite, Rolls(27)).Should().Equal("rift_key_t55");
        // Boss: design 25, ship 10, torpedo 15, then the key 10.
        ShipRareFindRules.Roll(2, WreckDifficulty.Boss, Rolls(55)).Should().Equal("rift_key_t2");
        ShipRareFindRules.Roll(2, WreckDifficulty.Boss, Rolls(60)).Should().BeEmpty();
        // Wild Space: after the Module Schematic and Prototype Tech shares.
        ShipRareFindRules.Roll(5, WreckDifficulty.Boss, Rolls(75), true).Should().Equal("rift_key_t55");

        // Faction stores: each faction sells the keys up to its highest dock tier, gated by standing that rises with the tier.
        FactionAgentTuning.StoreRiftKeys[FactionType.Czerka].Should().Equal("rift_key_t1", "rift_key_t2", "rift_key_t3", "rift_key_t55");
        FactionAgentTuning.StoreRiftKeys[FactionType.RepublicMilitary].Should().Equal(RiftRunTuning.Keys.Select(x => x.Resref));
        ((int)FactionAgentTuning.RiftKeyGates["rift_key_t1"]).Should().BeLessThan((int)FactionAgentTuning.RiftKeyGates["rift_key_t5"]);
        var store = FactionAgentRules.GetStoreItems(FactionType.SithMilitary).Where(x => x.Category == FactionTokenStoreCategory.RiftKey).ToList();
        store.Select(x => x.Resref).Should().Equal(FactionAgentTuning.StoreRiftKeys[FactionType.SithMilitary]);
        store.Should().OnlyContain(x => x.Tokens == FactionAgentTuning.RiftKeyPrices[x.Resref] && x.MinimumTier == FactionAgentTuning.RiftKeyGates[x.Resref]);
    }

    // The pocket

    [Test]
    public void Pocket_IsATemplateAreaWithThreeChambers()
    {
        using (var git = Module("git", RiftRunTuning.TemplateResref))
        {
            var locals = git.RootElement.GetProperty("VarTable").GetProperty("value").EnumerateArray()
                .Select(x => x.GetProperty("Name").GetProperty("value").GetString()).ToList();
            locals.Should().Equal("SPACE");
            var waypoints = git.RootElement.GetProperty("WaypointList").GetProperty("value").EnumerateArray()
                .ToDictionary(x => x.GetProperty("Tag").GetProperty("value").GetString()!, x => x);
            waypoints.Keys.Should().BeEquivalentTo("STUCK_WAYPOINT", "RIFT_ROOM_1", "RIFT_ROOM_2", "RIFT_ROOM_3");
            for (var room = 0; room < 3; room++)
            {
                var waypoint = waypoints[$"{RiftRunTuning.RoomWaypointPrefix}{room + 1}"];
                waypoint.GetProperty("XPosition").GetProperty("value").GetSingle().Should().Be(RiftRunTuning.RoomPoints[room].X);
                waypoint.GetProperty("YPosition").GetProperty("value").GetSingle().Should().Be(RiftRunTuning.RoomPoints[room].Y);
            }

            git.RootElement.GetProperty("Creature List").GetProperty("value").GetArrayLength().Should().Be(0);
        }

        using (var are = Module("are", RiftRunTuning.TemplateResref))
            are.RootElement.GetProperty("ResRef").GetProperty("value").GetString().Should().Be(RiftRunTuning.TemplateResref);
        File.Exists(Path.Combine(Root(), "Module", "gic", $"{RiftRunTuning.TemplateResref}.gic.json")).Should().BeTrue();
        File.ReadAllText(Path.Combine(Root(), "Module", "ifo", "module.ifo.json"), System.Text.Encoding.Latin1).Should().Contain("\"space_riftpocket\"");

        for (var i = 0; i < RiftRunTuning.RoomPoints.Count; i++)
        for (var j = i + 1; j < RiftRunTuning.RoomPoints.Count; j++)
        {
            var (a, b) = (RiftRunTuning.RoomPoints[i], RiftRunTuning.RoomPoints[j]);
            Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2)).Should().BeGreaterThan(100, "chambers stand far apart");
        }

        ReadSource("Service", "Area.cs").Should().Contain("foreach (var template in SpaceService.RiftRunTuning.Keys.Select(x => x.Template).Distinct())")
            .And.Contain("AreasByResref.Remove(template);");
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");
        runs.Should().Contain("Area.CreateInstance(key.Template").And.Contain("DestroyArea(run.Area)")
            .And.Contain("Item.ReduceItemStack(item, 1);");
    }

    [Test]
    public void ASpentRiftKey_IsSavedBeforeAnyShipEntersThePocket()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs");
        var start = runs[runs.IndexOf("public static void StartRiftRun(", StringComparison.Ordinal)..];
        start = start[..start.IndexOf("private static bool OpenRiftRun(", StringComparison.Ordinal)];

        start.IndexOf("ObjectPlugin.SetString(user, PendingRiftKeyVariable, resref, true);", StringComparison.Ordinal)
            .Should().BeLessThan(start.IndexOf("Item.ReduceItemStack(item, 1);", StringComparison.Ordinal), "the pending mark rides in a logout save");
        var open = start[start.IndexOf("private static void OpenSpentRiftKey(", StringComparison.Ordinal)..];
        open = open[..open.IndexOf("public static void ReturnPendingRiftKey(", StringComparison.Ordinal)];
        var firstSave = open.IndexOf("CharacterCheckpoint.Save(user)", StringComparison.Ordinal);
        firstSave.Should().BeLessThan(open.IndexOf("OpenRiftRun(user, key, spentKey: true)", StringComparison.Ordinal),
            "no ship enters, and no reward can be recorded, until the spent key is saved");
        firstSave.Should().BeLessThan(open.IndexOf("ObjectPlugin.DeleteString(user, PendingRiftKeyVariable);", StringComparison.Ordinal),
            "the spent key is saved with its pending mark, so a failed opening or a server stop after it still returns the key");
        open.IndexOf("OpenRiftRun(user, key, spentKey: true)", StringComparison.Ordinal)
            .Should().BeLessThan(open.IndexOf("ObjectPlugin.DeleteString(user, PendingRiftKeyVariable);", StringComparison.Ordinal),
                "the mark clears only once the pocket is open");
        open.Should().Contain("ReturnRiftKey(user, resref);", "a refused or failed opening hands the key back");
        Regex.Matches(open, @"^[ \t]*CharacterCheckpoint\.Save\(", RegexOptions.Multiline).Should().BeEmpty("no checkpoint result is ignored");

        start.Should().Contain("[NWNEventHandler(ScriptName.OnModuleEnter)]").And.Contain("ReturnRiftKey(player, resref);",
            "a player who left before the key was settled gets it back at login");
        var refund = start[start.IndexOf("private static void ReturnRiftKey(", StringComparison.Ordinal)..];
        refund.IndexOf("ObjectPlugin.SetString(player, PendingRiftKeyVariable, resref, true);", StringComparison.Ordinal)
            .Should().BeLessThan(refund.IndexOf("var key = CreateItemOnObject(resref, player);", StringComparison.Ordinal),
                "the mark stays until the key is delivered and saved");
        refund.Should().Contain("if (!GetIsObjectValid(key) || GetItemPossessor(key) != player)",
            "a key that does not reach the inventory keeps the refund pending");
        refund.IndexOf("ObjectPlugin.DeleteString(player, PendingRiftKeyVariable);", StringComparison.Ordinal)
            .Should().BeLessThan(refund.IndexOf("if (!CharacterCheckpoint.Save(player))", StringComparison.Ordinal),
                "the returned key and the cleared mark are saved together before the key can be banked");
        refund.Should().Contain("DestroyObject(key);",
            "a failed save takes the key back and keeps the mark, so the key is never returned twice");
        runs.Should().Contain(": \"Your last Rift Key is still opening or being returned.\"", "a second key waits for the first to settle");

        open.Should().Contain("SetLocalString(user, RiftKeySpendUnsavedVariable, resref);",
            "a cleared mark that failed to save is remembered, since the saved file still refunds the key");
        var pay = runs[runs.IndexOf("private static void PayRiftRun(", StringComparison.Ordinal)..];
        pay = pay[..pay.IndexOf("SaveIncursions();", StringComparison.Ordinal)];
        runs.Should().Contain("KeyUser = spentKey ? user : OBJECT_INVALID,", "the run remembers who spent the key");
        new RiftRun().KeyUser.Should().Be(SWLOR.NWN.API.NWScript.NWScript.OBJECT_INVALID, "a run opened without a key has no key user");
        runs.Should().Contain("KeyUserId = spentKey ? GetObjectUUID(user) : string.Empty,", "the spend is kept by the key user's character id");
        var gate = pay.IndexOf("if (spend == RiftKeySpend.Refunded)", StringComparison.Ordinal);
        gate.Should().BeGreaterThan(0);
        pay.IndexOf("return;", gate, StringComparison.Ordinal)
            .Should().BeLessThan(pay.IndexOf("CapitalBattleRules.AddPending(", StringComparison.Ordinal),
                "no ship's spoils are recorded when the key that opened the run is refunded");
        pay.Should().Contain("var payouts = spend == RiftKeySpend.Saved ? state.PendingRiftPayouts : new Dictionary<string, IncursionPayout>();",
            "an unconfirmed spend computes the spoils apart from the payable ones");
        var whole = runs[runs.IndexOf("private static void PayRiftRun(", StringComparison.Ordinal)..];
        whole = whole[..whole.IndexOf("public static void DeliverPendingRiftRunPayout(", StringComparison.Ordinal)];
        whole.IndexOf("state.HeldRiftPayouts[run.KeyUserId] = held", StringComparison.Ordinal)
            .Should().BeInRange(0, whole.IndexOf("CollectPendingPayout(player, state.PendingRiftPayouts", StringComparison.Ordinal),
                "a run whose key user left before the spend saved holds its spoils for that user's login");
        var release = runs[runs.IndexOf("private static void SettleHeldRiftPayouts(", StringComparison.Ordinal)..];
        release.Should().Contain("CapitalBattleRules.AddPending(state.PendingRiftPayouts, playerId, payout);")
            .And.Contain("if (spendSaved)")
            .And.Contain("DelayCommand(6f, () => CollectPendingPayout(recipient,", "the delayed delivery captures its own player, not the loop variable");
        var settled = runs[runs.IndexOf("private static RiftKeySpend GetRiftKeySpend(", StringComparison.Ordinal)..];
        settled.IndexOf("if (string.IsNullOrEmpty(resref) || CharacterCheckpoint.Save(player))", StringComparison.Ordinal)
            .Should().BeLessThan(settled.IndexOf("ObjectPlugin.SetString(player, PendingRiftKeyVariable, resref, true);", StringComparison.Ordinal),
                "the spend is saved again first, and only a second failure turns the spoils into the key's refund");
        settled.Should().Contain("if (!GetIsObjectValid(player) || GetObjectUUID(player) != run.KeyUserId)",
            "a key user who disconnected before a save held the spend never confirms it");
        var login = runs[runs.IndexOf("public static void ReturnPendingRiftKey(", StringComparison.Ordinal)..];
        login.Should().Contain("foreach (var run in _riftRuns.Values.Where(x => x.KeyUserId == playerId && !x.KeySpendSaved && !x.KeyRefunded))",
                "the key user's login settles the spend from what their saved file holds")
            .And.Contain("run.KeySpendSaved = true;")
            .And.Contain("run.KeyRefunded = true;")
            .And.Contain("SettleHeldRiftPayouts(playerId, spendSaved: string.IsNullOrEmpty(resref));");
        open.Should().Contain("run.KeySpendSaved = true;", "the save after the opening confirms the spend");
    }

    [Test]
    public void Pocket_EachKeyTierHasItsOwnTemplateWithItsOwnSkyMusicAndChambers()
    {
        RiftRunTuning.Keys.Select(x => x.Template).Should().Equal("space_riftpkt_t1", "space_riftpkt_t2", "space_riftpkt_t3",
            "space_riftpkt_t4", "space_riftpkt_t5", RiftRunTuning.TemplateResref);
        RiftRunTuning.TemplateRoomPoints.Keys.Should().BeEquivalentTo(RiftRunTuning.Keys.Select(x => x.Template).Where(x => x != RiftRunTuning.TemplateResref));
        var ifo = File.ReadAllText(Path.Combine(Root(), "Module", "ifo", "module.ifo.json"), System.Text.Encoding.Latin1);
        var planet = ReadSource("Service", "Planet.cs");
        int Sky(JsonDocument are) => are.RootElement.GetProperty("SkyBox").GetProperty("value").GetInt32();
        int Music(JsonDocument git) => git.RootElement.GetProperty("AreaProperties").GetProperty("value").GetProperty("MusicDay").GetProperty("value").GetInt32();
        var skies = new HashSet<int>();
        var music = new HashSet<int>();
        using (var are = Module("are", RiftRunTuning.TemplateResref)) skies.Add(Sky(are));
        using (var git = Module("git", RiftRunTuning.TemplateResref)) music.Add(Music(git));
        using var source = Module("git", RiftRunTuning.TemplateResref);
        var sourcePlaceables = source.RootElement.GetProperty("Placeable List").GetProperty("value").EnumerateArray()
            .Select(x => (X: x.GetProperty("X").GetProperty("value").GetSingle(), Y: x.GetProperty("Y").GetProperty("value").GetSingle())).ToList();

        foreach (var (template, points) in RiftRunTuning.TemplateRoomPoints)
        {
            ifo.Should().Contain($"\"{template}\"");
            planet.Should().Contain($"\"{template}\"");
            RiftRunRules.IsPocketTemplate(template).Should().BeTrue();
            File.Exists(Path.Combine(Root(), "Module", "gic", $"{template}.gic.json")).Should().BeTrue();
            using (var are = Module("are", template))
            {
                are.RootElement.GetProperty("ResRef").GetProperty("value").GetString().Should().Be(template);
                are.RootElement.GetProperty("Tag").GetProperty("value").GetString().Should().Be(template);
                skies.Add(Sky(are)).Should().BeTrue($"{template} has a sky of its own");
            }

            using var git = Module("git", template);
            music.Add(Music(git)).Should().BeTrue($"{template} has music of its own");
            git.RootElement.GetProperty("VarTable").GetProperty("value").EnumerateArray()
                .Select(x => x.GetProperty("Name").GetProperty("value").GetString()).Should().Equal("SPACE");
            git.RootElement.GetProperty("Creature List").GetProperty("value").GetArrayLength().Should().Be(0);
            var waypoints = git.RootElement.GetProperty("WaypointList").GetProperty("value").EnumerateArray()
                .ToDictionary(x => x.GetProperty("Tag").GetProperty("value").GetString()!, x => x);
            waypoints.Keys.Should().BeEquivalentTo("STUCK_WAYPOINT", "RIFT_ROOM_1", "RIFT_ROOM_2", "RIFT_ROOM_3");
            points.Should().HaveCount(3);
            for (var room = 0; room < 3; room++)
            {
                var waypoint = waypoints[$"{RiftRunTuning.RoomWaypointPrefix}{room + 1}"];
                waypoint.GetProperty("XPosition").GetProperty("value").GetSingle().Should().Be(points[room].X);
                waypoint.GetProperty("YPosition").GetProperty("value").GetSingle().Should().Be(points[room].Y);
                RiftRunRules.RoomPoint(template, room).Should().Be(points[room]);
                sourcePlaceables.Min(p => Math.Sqrt(Math.Pow(p.X - points[room].X, 2) + Math.Pow(p.Y - points[room].Y, 2)))
                    .Should().BeGreaterThan(40, "a chamber stands clear of the pocket's decor");
                for (var other = room + 1; other < 3; other++)
                    Math.Sqrt(Math.Pow(points[room].X - points[other].X, 2) + Math.Pow(points[room].Y - points[other].Y, 2))
                        .Should().BeGreaterThan(100, "chambers stand far apart");
            }
        }

        RiftRunRules.RoomPoint(RiftRunTuning.TemplateResref, 1).Should().Be(RiftRunTuning.RoomPoints[1]);
        RiftRunRules.IsPocketTemplate(RiftRunTuning.TemplateResref).Should().BeTrue();
        RiftRunRules.IsPocketTemplate("space_wsblkhole").Should().BeFalse();
        ReadSource("Service", "SpaceRiftRuns.cs").Should().Contain("RiftRunRules.IsPocketTemplate(GetResRef(area))")
            .And.Contain("GetLocalBool(area, RiftPocketVariable)", "a live pocket instance has a generated resref, so it is marked at creation")
            .And.Contain("SetLocalBool(area, RiftPocketVariable, true);")
            .And.Contain("RiftRunRules.RoomPoint(run.Key.Template, room)");
        ReadSource("Service", "SpaceDmTools.cs").Should().Contain("OpenRiftRun", "the DM pocket tools open pockets through the shared opener");
    }

    [Test]
    public void Party_IsTheUserAndUpToTwoNearbyShips()
    {
        RiftRunRules.PickParty(1u, Array.Empty<(uint, float)>()).Should().Equal(1u);
        RiftRunRules.PickParty(1u, new (uint, float)[] { (2, 10f), (3, 31f), (4, 5f), (5, 20f), (1, 0f) })
            .Should().Equal(1u, 4u, 2u);
        RiftRunRules.PickParty(1u, new (uint, float)[] { (2, RiftRunTuning.JoinMeters) }).Should().Equal(1u, 2u);
        RiftRunTuning.MaxShips.Should().Be(3);

        var key = RiftRunRules.KeyForTier(2);
        RiftRunRules.GetStartRefusal(key, true, false, false, false, 0).Should().Be(RiftRunRefusal.None);
        RiftRunRules.GetStartRefusal(null, true, false, false, false, 0).Should().Be(RiftRunRefusal.UnknownKey);
        RiftRunRules.GetStartRefusal(key, false, false, false, false, 0).Should().Be(RiftRunRefusal.NotPiloting);
        RiftRunRules.GetStartRefusal(key, true, false, true, false, 0).Should().Be(RiftRunRefusal.InCombat);
        RiftRunRules.GetStartRefusal(key, true, false, false, true, 0).Should().Be(RiftRunRefusal.AlreadyInRun);
        RiftRunRules.GetStartRefusal(key, true, true, false, false, 0).Should().Be(RiftRunRefusal.Cloaked);
        RiftRunRules.GetStartRefusal(key, true, false, false, false, RiftRunTuning.MaxRuns).Should().Be(RiftRunRefusal.TooManyRuns);
        RiftRunRules.Message(RiftRunRefusal.InCombat).Should().NotBeEmpty();
    }

    [Test]
    public void PartyShips_PassTheKeyUsersEntryChecks()
    {
        // The entry checks are the key user's own, without the key and the pocket count, which only the user answers for.
        RiftRunRules.GetEntryRefusal(true, false, false, false).Should().Be(RiftRunRefusal.None);
        RiftRunRules.GetEntryRefusal(false, false, false, false).Should().Be(RiftRunRefusal.NotPiloting);
        RiftRunRules.GetEntryRefusal(true, false, false, true).Should().Be(RiftRunRefusal.AlreadyInRun);
        RiftRunRules.GetEntryRefusal(true, true, false, false).Should().Be(RiftRunRefusal.Cloaked);
        RiftRunRules.GetEntryRefusal(true, false, true, false).Should().Be(RiftRunRefusal.InCombat);
        RiftRunRules.GetOpenRefusal(null, 0).Should().Be(RiftRunRefusal.UnknownKey);
        RiftRunRules.GetOpenRefusal(RiftRunRules.KeyForTier(2), RiftRunTuning.MaxRuns).Should().Be(RiftRunRefusal.TooManyRuns);
        RiftRunRules.GetOpenRefusal(RiftRunRules.KeyForTier(2), 0).Should().Be(RiftRunRefusal.None);

        // A refused ship stays behind with its reason and the next nearest takes its place; ships past the cap are
        // never checked, so their pilots hear nothing.
        var refusals = new Dictionary<uint, string> { [4] = "held", [5] = "fighting" };
        var checkedShips = new List<uint>();
        var (party, leftOut) = RiftRunRules.PickParty(1u,
            new (uint, float)[] { (2, 10f), (3, 31f), (4, 5f), (5, 20f), (6, 25f), (7, 28f), (1, 0f) },
            ship =>
            {
                checkedShips.Add(ship);
                return refusals.GetValueOrDefault(ship, string.Empty);
            });

        party.Should().Equal(1u, 2u, 6u);
        leftOut.Should().Equal((4u, "held"), (5u, "fighting"));
        checkedShips.Should().Equal(4u, 2u, 5u, 6u);

        // Opening checks every ship that enters, not only the key user.
        var runs = ReadSource("Service", "SpaceRiftRuns.cs").Replace("\r\n", "\n");
        runs.Should().Contain("var (pilots, leftOut) = RiftRunRules.PickParty(user, nearby, GetRiftEntryRefusal);")
            .And.Contain("SendMessageToPC(pilot, ColorToken.Red(refusal));")
            .And.NotContain("RiftRunRules.PickParty(user, nearby);");
        // Crew at a station or viewport keep an active ship but fly aboard the pilot's: they are not party ships.
        ReadSource("Service", "Space.cs").Should().Contain("public static bool IsFlyingOwnShip(uint player) => IsPlayerInSpaceMode(player) && IsShipInSpace(player);");
        runs.Should().Contain("!IsFlyingOwnShip(member)")
            .And.Contain("RiftRunRules.GetEntryRefusal(\n                IsFlyingOwnShip(pilot),")
            .And.NotContain("!IsPlayerInSpaceMode(member)");
        var open = runs.Substring(runs.IndexOf("private static string GetRiftOpenRefusal(", StringComparison.Ordinal));
        open.Substring(0, open.IndexOf("\n        }", StringComparison.Ordinal))
            .Should().Contain("GetRiftEntryRefusal(user)", "the key user and the party ships share one set of entry checks");
        var entry = runs.Substring(runs.IndexOf("private static string GetRiftEntryRefusal(", StringComparison.Ordinal));
        entry.Substring(0, entry.IndexOf("\n        }", StringComparison.Ordinal))
            .Should().Contain("GetInterdictionRefusal(pilot)").And.Contain("IsShipInCombat(pilot)",
                "the ship combat window covers player fights, which Enmity leaves out");
    }

    // Chambers

    [Test]
    public void Chambers_ScaleWithTheParty()
    {
        var key = RiftRunRules.KeyForTier(4);
        RiftRunRules.RoomWaves(key, 0, 1).Should().BeEquivalentTo(new[] { new[] { "fighter", "interceptor" }, new[] { "fighter", "interceptor" } },
            o => o.WithStrictOrdering());
        RiftRunRules.RoomWaves(key, 1, 3)[0].Should().Equal("sniper", "ewar", "interceptor", "interceptor");
        RiftRunRules.RoomWaves(key, 2, 2).Single().Should().Equal("platform", "gunship");
        RiftRunRules.WaveTags(key, 2, 0, 1).Should().Equal("t4platform");
        var tierTwo = RiftRunRules.KeyForTier(2);
        RiftRunRules.RoomWaves(tierTwo, 2, 1).Single().Should().Equal(new[] { "gunship", "gunship" },
            "tier 2's Rift Heart is a gunship pair: its Elite platform beat the solo legal T2 pilot too often");
        RiftRunRules.RoomWaves(tierTwo, 2, 2).Single().Should().Equal("gunship", "gunship", "gunship");
        RiftRunRules.WaveTags(tierTwo, 2, 0, 1).Should().Equal("t2gunship", "t2gunship");
        var raiders = RiftRunRules.KeyForTier(6);
        RiftRunRules.RoomWaves(raiders, 0, 1).Should().HaveCount(4).And.OnlyContain(x => x.Count == 1, "Rift Raiders come one at a time");
        RiftRunRules.WaveTags(raiders, 2, 1, 2).Should().Equal("rrlogistics", "rrgunship");
        RiftRunRules.WaveTags(key, 0, 5, 1).Should().BeEmpty();

        var presets = RevampNpcShipCatalog.Ships.Select(x => x.CreatureTag).ToHashSet();
        foreach (var k in RiftRunTuning.Keys)
        for (var room = 0; room < RiftRunTuning.Rooms.Count; room++)
        for (var ships = 1; ships <= RiftRunTuning.MaxShips; ships++)
        for (var wave = 0; wave < RiftRunRules.RoomWaves(k, room, ships).Count; wave++)
            presets.Should().Contain(RiftRunRules.WaveTags(k, room, wave, ships), $"{k.Resref} room {room} wave {wave}");
    }

    [Test]
    public void Chambers_RunInSequenceAndTheRunPays()
    {
        var run = Run();
        var t = Start;
        RiftRunRules.Step(run, 0, 1, t).Should().Be(RiftRunAction.None, "the first wave comes after the delay");
        t = run.NextAt;
        RiftRunRules.Step(run, 0, 1, t).Should().Be(RiftRunAction.SpawnWave);
        RiftRunRules.Step(run, 2, 1, t.AddSeconds(30)).Should().Be(RiftRunAction.None, "the wave still fights");

        var rooms = new List<int>();
        for (var guard = 0; guard < 50 && run.Phase != RiftRunPhase.Returning; guard++)
        {
            t = t.AddSeconds(30);
            var action = RiftRunRules.Step(run, 0, 1, t);
            if (action == RiftRunAction.PullToNextRoom)
                rooms.Add(run.Room);
            if (run.Phase is RiftRunPhase.Waiting or RiftRunPhase.Advancing && t < run.NextAt)
                t = run.NextAt;
            if (run.Phase == RiftRunPhase.Waiting)
                RiftRunRules.Step(run, 0, 1, t).Should().Be(RiftRunAction.SpawnWave);
        }

        rooms.Should().Equal(1, 2);
        run.Phase.Should().Be(RiftRunPhase.Returning);
        run.FinishedSecondsLeft.Should().Be(RiftRunRules.SecondsLeft(Start, t));
        RiftRunRules.Step(run, 0, 1, t).Should().Be(RiftRunAction.None);
        RiftRunRules.Step(run, 0, 1, run.NextAt).Should().Be(RiftRunAction.ReturnHome);
        run.Phase.Should().Be(RiftRunPhase.Closing);
        RiftRunRules.Step(run, 0, 1, run.NextAt.AddSeconds(5)).Should().Be(RiftRunAction.None);
    }

    [Test]
    public void Timer_WarnsAndTheCollapseEjectsEveryone()
    {
        RiftRunRules.SecondsLeft(Start, Start).Should().Be(RiftRunTuning.TimerSeconds);
        RiftRunRules.SecondsLeft(Start, Start.AddMinutes(14)).Should().Be(60);
        RiftRunRules.SecondsLeft(Start, Start.AddMinutes(20)).Should().Be(0);
        RiftRunRules.FormatTimer(605).Should().Be("10:05");

        var run = Run();
        RiftRunRules.DueWarnings(run, 400).Should().BeEmpty();
        RiftRunRules.DueWarnings(run, 299).Should().Equal(300);
        RiftRunRules.DueWarnings(run, 250).Should().BeEmpty("each warning once");
        RiftRunRules.DueWarnings(run, 9).Should().Equal(new[] { 10 }, "only the most urgent of several due at once");

        var fighting = Run();
        fighting.Phase = RiftRunPhase.Fighting;
        RiftRunRules.Step(fighting, 3, 2, Start.AddSeconds(RiftRunTuning.TimerSeconds)).Should().Be(RiftRunAction.Collapse);
        fighting.Phase.Should().Be(RiftRunPhase.Closing);
        fighting.Failed.Should().BeTrue("ships whose pilots logged out take the collapse's losses too");

        var empty = Run();
        RiftRunRules.Step(empty, 0, 0, Start.AddSeconds(2)).Should().NotBe(RiftRunAction.Abandon, "ships are still arriving");
        RiftRunRules.Step(empty, 0, 0, Start.AddSeconds(RiftRunRules.ArrivalGraceSeconds)).Should().Be(RiftRunAction.Abandon);
        empty.Failed.Should().BeTrue("a run every pilot left unfinished has failed");

        var runs = ReadSource("Service", "SpaceRiftRuns.cs");
        var collapse = runs.Substring(runs.IndexOf("private static void CollapseRiftPocket", StringComparison.Ordinal));
        collapse.Substring(0, collapse.IndexOf("Log.Write", StringComparison.Ordinal)).Should().Contain("EffectDeath()",
            "destroying the ship runs the normal escape pods and XP debt (Space.ApplyDeath)");
        ReadSource("Service", "SpaceDeath.cs").Should().Contain("Death.ApplyPenalties");
    }

    [Test]
    public void Payout_ScalesWithTierAndTimeLeft()
    {
        var key = RiftRunRules.KeyForTier(3);
        RiftRunRules.Multiplier(0).Should().Be(RiftRunTuning.MinimumMultiplier);
        RiftRunRules.Multiplier(RiftRunTuning.TimerSeconds).Should().Be(RiftRunTuning.MinimumMultiplier + RiftRunTuning.TimeSlope);
        RiftRunRules.Credits(key, 450).Should().Be((int)Math.Round(key.BaseCredits * (RiftRunTuning.MinimumMultiplier + RiftRunTuning.TimeSlope / 2), MidpointRounding.AwayFromZero));
        RiftRunRules.Credits(key, 600).Should().BeGreaterThan(RiftRunRules.Credits(key, 100));
        RiftRunRules.Pulls(0).Should().Be(RiftRunTuning.RunPulls);
        RiftRunRules.Pulls(RiftRunTuning.TimerSeconds / 2).Should().Be(RiftRunTuning.RunPulls + 1);

        RiftRunTuning.Keys.Select(x => x.BaseCredits).Should().OnlyContain(x => x > 0);
        RiftRunTuning.Keys.Last().BaseCredits.Should().BeGreaterThan(RiftRunTuning.Keys.First().BaseCredits);

        RiftRunRules.ShareCredits(100, new[] { "pilot", "gunner", "engineer" }).Should().Equal(("pilot", 34), ("gunner", 33), ("engineer", 33));
        RiftRunRules.ShareCredits(100, Array.Empty<string>()).Should().BeEmpty();
    }

    [Test]
    public void ThePlan_ListsWhatTheUpdateAdded()
    {
        var plan = ReadSource("Readmes", "SpaceRevampPlan.md");
        var section = plan.Substring(plan.IndexOf("## 31. Rift Runs", StringComparison.Ordinal));
        section.Substring(0, section.IndexOf("## 32.", StringComparison.Ordinal)).Should().Contain("Added by the incursions and Rift Runs update (W15b)");
    }

    [Test]
    public void AShipDockedAboard_UndocksIntoAPocketOnlyWhenTheRunCountsIt()
    {
        RiftRunRules.CanUndockInto(false, false).Should().BeTrue("outside a pocket any docked ship may undock");
        RiftRunRules.CanUndockInto(true, false).Should().BeFalse("a ship the run never enrolled would fly the pocket outside the run");
        RiftRunRules.CanUndockInto(true, true).Should().BeTrue("a ship waiting in this run rejoins it on launch");

        var docking = ReadSource("Service", "SpaceDocking.cs").Replace("\r\n", "\n");
        var undock = docking.Substring(docking.IndexOf("public static bool UndockShip(", StringComparison.Ordinal));
        undock = undock.Substring(0, undock.IndexOf("private static void CompleteUndockLaunch(", StringComparison.Ordinal));
        var pocket = undock.IndexOf("RiftRunRules.CanUndockInto(IsRiftPocket(hostArea), FindRejoinableRiftRun(visitor.Id)?.Area == hostArea)", StringComparison.Ordinal);
        pocket.Should().BeGreaterThan(0);
        pocket.Should().BeLessThan(undock.IndexOf("BeginShipLaunch(player, visitor.Id", StringComparison.Ordinal), "the pocket is refused before the launch");
    }

    [Test]
    public void ACollapsingPocket_WrecksTheShipsDockedAboardADestroyedHost()
    {
        var run = new RiftRun { Phase = RiftRunPhase.Fighting };
        RiftRunRules.WrecksDockedShips(run).Should().BeFalse("a host lost in a fight lets its docked ships launch and rejoin");
        RiftRunRules.WrecksDockedShips(null).Should().BeFalse();

        run.StartedAt = DateTime.UtcNow.AddSeconds(-RiftRunTuning.TimerSeconds - 1);
        run.NextAt = DateTime.UtcNow.AddHours(1);
        RiftRunRules.Step(run, 3, 1, DateTime.UtcNow).Should().Be(RiftRunAction.Collapse);
        RiftRunRules.WrecksDockedShips(run).Should().BeTrue("the collapse destroys the host while the run is already closing");

        var cleared = new RiftRun { Phase = RiftRunPhase.Closing, Failed = false };
        RiftRunRules.WrecksDockedShips(cleared).Should().BeFalse("only a failed run's collapse wrecks ships");

        var docking = ReadSource("Service", "SpaceDocking.cs").Replace("\r\n", "\n");
        var detach = docking.Substring(docking.IndexOf("public static HashSet<uint> DetachDockedShips(", StringComparison.Ordinal));
        detach = detach.Substring(0, detach.IndexOf("private static void PlaceShipInSpace(", StringComparison.Ordinal));
        var collapse = detach.IndexOf("var collapse = FindCollapsingRiftRun(GetArea(hostPilot));", StringComparison.Ordinal);
        collapse.Should().BeGreaterThan(0);
        collapse.Should().BeLessThan(detach.IndexOf("PlaceShipInSpace(visitor, visitorProperty, location);", StringComparison.Ordinal),
            "no docked ship is launched into a collapsing pocket");
        detach.Should().Contain("WreckShipsDockedInCollapse(collapse, visitors, hostLocation, aboardById.Keys, wreckedRiders);\n                return returned;",
            "nobody is sent back to a wrecked ship, so the host's crew all ride its escape pods");

        var runs = ReadSource("Service", "SpaceRiftRuns.cs").Replace("\r\n", "\n");
        var wreck = runs.Substring(runs.IndexOf("private static void WreckShipsDockedInCollapse(", StringComparison.Ordinal));
        wreck = wreck.Substring(0, wreck.IndexOf("private static void ReturnFromRiftPocket(", StringComparison.Ordinal));
        wreck.Should().Contain("riders.Add(player);", "players in a wrecked ship's interior ride the host's pods");
        wreck.Should().Contain("WreckShipInPocket(visitor, location);");
        wreck.Should().Contain("ClearDockedState(visitor);");
        wreck.Should().Contain("property.Positions.Remove(PropertyLocationType.CurrentPosition)", "the wreck is towed to its last dock");
        wreck.Should().Contain("RiftRunRules.Forget(run, visitor.Id);");
        wreck.Should().Contain("if (pilotId != null && !podded)\n                    OweAwayShipLoss(run, visitor.Id);",
            "a pilot who rides no pod still takes the XP debt, once");

        var death = ReadSource("Service", "SpaceDeath.cs").Replace("\r\n", "\n");
        death.IndexOf("passengers.AddRange(wreckedRiders.Where(x => GetIsObjectValid(x) && !returnedToDockedShips.Contains(x)));", StringComparison.Ordinal)
            .Should().BeGreaterThan(death.IndexOf("var wreckedRiders = new List<uint>();", StringComparison.Ordinal))
            .And.BeLessThan(death.IndexOf("EscapePodRules.BuildManifest(", StringComparison.Ordinal));
    }

    [Test]
    public void ALoggedOutHostLostInACollapse_EjectsEveryoneAboardAndWrecksItsCarriedShips()
    {
        var runs = ReadSource("Service", "SpaceRiftRuns.cs").Replace("\r\n", "\n");
        var close = runs.Substring(runs.IndexOf("private static void CloseRiftPocket(", StringComparison.Ordinal));
        close = close.Substring(0, close.IndexOf("private static void MessageRiftRun(", StringComparison.Ordinal));
        close.Should().Contain("if (run.Failed && dbShip != null)\n                    ForfeitAwayShip(run, dbShip, GetLocation(clone));",
            "the forfeited host's occupants and carried ships share the collapse, as with a host destroyed online");

        var forfeit = runs.Substring(runs.IndexOf("private static void ForfeitAwayShip(", StringComparison.Ordinal));
        forfeit = forfeit.Substring(0, forfeit.IndexOf("private static void WreckShipInPocket(", StringComparison.Ordinal));
        var aboard = forfeit.IndexOf("riders.AddRange(GetPlayersInArea(instance.Area).Where(GetIsObjectValid));", StringComparison.Ordinal);
        var wreck = forfeit.IndexOf("WreckShipsDockedInCollapse(run, visitors, location, riders.Select(GetObjectUUID).ToList(), riders);", StringComparison.Ordinal);
        var deferred = forfeit.IndexOf("var deferred = RiftRunRules.OwesDeferredLoss(pilotId, riders.Select(GetObjectUUID).ToList());", StringComparison.Ordinal);
        var owe = forfeit.IndexOf("if (deferred)\n                OweAwayShipLoss(run, ship.Id);", StringComparison.Ordinal);
        var pods = forfeit.IndexOf("EjectAwayShipRiders(ship, riders);", StringComparison.Ordinal);
        aboard.Should().BeGreaterThan(0, "everyone in the host's interior rides the pods, its own crew included");
        forfeit.Substring(0, aboard).Should().NotContain("return;", "a host with no docked ships still ejects its occupants");
        wreck.Should().BeGreaterThan(aboard);
        forfeit.Should().Contain("if (visitors.Count > 0)\n                WreckShipsDockedInCollapse(");
        deferred.Should().BeGreaterThan(wreck, "a pilot in a docked ship's interior is a rider too");
        owe.Should().BeGreaterThan(deferred, "the deferred debt is recorded only for a pilot who rides no pod");
        forfeit.IndexOf("OweAwayShipLoss(", StringComparison.Ordinal).Should().Be(forfeit.LastIndexOf("OweAwayShipLoss(", StringComparison.Ordinal),
            "the pilot's deferred debt is recorded in one place, behind the pod check");
        pods.Should().BeGreaterThan(owe);

        var eject = runs.Substring(runs.IndexOf("private static void EjectAwayShipRiders(", StringComparison.Ordinal));
        eject = eject.Substring(0, eject.IndexOf("private static void CloseRiftPocket(", StringComparison.Ordinal));
        eject.Should().Contain("TryResolveEscapePodDestination(hostProperty, out var podLocation, out var podType)")
            .And.Contain("EjectEscapePods(riders, OBJECT_INVALID, podLocation, podType);");
    }

    [Test]
    public void APilotRidingThePods_IsNeverAlsoChargedAtLogin()
    {
        RiftRunRules.OwesDeferredLoss("pilot", new List<string> { "crew", "pilot" })
            .Should().BeFalse("a host pilot who logged back in and stayed aboard takes the debt in the escape pod");
        RiftRunRules.OwesDeferredLoss("pilot", new List<string> { "crew" }).Should().BeTrue("a pilot still logged out takes it at login");
        RiftRunRules.OwesDeferredLoss("pilot", new List<string>()).Should().BeTrue();
        RiftRunRules.OwesDeferredLoss("pilot", null).Should().BeTrue();
        RiftRunRules.OwesDeferredLoss(null, new List<string> { "crew" }).Should().BeFalse("a ship with no known pilot owes nobody");
        RiftRunRules.OwesDeferredLoss(string.Empty, new List<string>()).Should().BeFalse();
    }

    [Test]
    public void ARunsShipDockedAboard_WaitsInTheRunAndUndocksBackIntoIt()
    {
        var run = new RiftRun { Phase = RiftRunPhase.Fighting };
        run.Pilots.Add(7u);
        run.ShipIds[7u] = "enrolled";

        // Docking marks the ship as waiting, as logging out does, so it may undock into the pocket and rejoin.
        RiftRunRules.MarkAway(run, 7u);
        RiftRunRules.CanRejoin(run, "enrolled").Should().BeTrue();
        RiftRunRules.CanUndockInto(true, RiftRunRules.CanRejoin(run, "enrolled")).Should().BeTrue();
        RiftRunRules.CanUndockInto(true, RiftRunRules.CanRejoin(run, "visitor")).Should().BeFalse("a ship the run never enrolled stays aboard");
        RiftRunRules.Rejoin(run, 8u, "enrolled").Should().BeTrue("whoever undocks it flies it back into the run");
        run.ShipIds[8u].Should().Be("enrolled");

        // Undocking outside the pocket (the host left it) takes the ship out of the run for good.
        RiftRunRules.MarkAway(run, 8u);
        RiftRunRules.Forget(run, "enrolled");
        RiftRunRules.CanRejoin(run, "enrolled").Should().BeFalse();

        // Leaving the controls (/exit) keeps the ship waiting in the run too, before the pilot leaves space mode.
        var space = ReadSource("Service", "Space.cs").Replace("\r\n", "\n");
        var warp = space.Substring(space.IndexOf("public static void WarpPlayerInsideShip(uint player)", StringComparison.Ordinal));
        warp.IndexOf("MarkRiftRunPilotAway(player);", StringComparison.Ordinal).Should()
            .BeGreaterThan(0).And.BeLessThan(warp.IndexOf("ExitSpaceMode(player);", StringComparison.Ordinal),
                "/exit between waves must leave a rejoin location, since the pocket template cannot be found by resref");

        var docking = ReadSource("Service", "SpaceDocking.cs").Replace("\r\n", "\n");
        var dock = docking.Substring(docking.IndexOf("public static bool DockWithTarget(", StringComparison.Ordinal));
        dock = dock.Substring(0, dock.IndexOf("// Undocking", StringComparison.Ordinal));
        dock.IndexOf("MarkRiftRunPilotAway(player);", StringComparison.Ordinal).Should()
            .BeGreaterThan(0).And.BeLessThan(dock.IndexOf("ExitSpaceMode(player);", StringComparison.Ordinal),
                "the run still knows the pilot's ship when it is marked waiting");

        var undock = docking.Substring(docking.IndexOf("public static bool UndockShip(", StringComparison.Ordinal));
        undock = undock.Substring(0, undock.IndexOf("private static void CompleteUndockLaunch(", StringComparison.Ordinal));
        undock.Should().Contain("ForgetRiftRunShip(visitor.Id);\n                    DockAtHostStarport(visitor, hostProperty);");
        undock.Should().Contain("if (!IsRiftPocket(hostArea))\n                ForgetRiftRunShip(visitor.Id);");
    }

    [Test]
    public void AShipDetachedFromADestroyedHost_LaunchesIntoAPocketOnlyWhenTheRunCountsIt()
    {
        var docking = ReadSource("Service", "SpaceDocking.cs").Replace("\r\n", "\n");
        var detach = docking.Substring(docking.IndexOf("public static HashSet<uint> DetachDockedShips(", StringComparison.Ordinal));
        detach = detach.Substring(0, detach.IndexOf("private static void PlaceShipInSpace(", StringComparison.Ordinal));

        // A ship the run never enrolled would fly the pocket outside the run and never be sent home: it goes to its last
        // dock instead, and its players share the host's fate, as a ship with no loaded interior does.
        var waits = detach.IndexOf("var waitsInPocket = GetIsObjectValid(hostArea) && FindRejoinableRiftRun(visitor.Id)?.Area == hostArea;", StringComparison.Ordinal);
        var refuse = detach.IndexOf("!RiftRunRules.CanUndockInto(IsRiftPocket(hostArea), waitsInPocket) ||", StringComparison.Ordinal);
        var lastDock = detach.IndexOf("visitorProperty.Positions.Remove(PropertyLocationType.CurrentPosition);", StringComparison.Ordinal);
        var place = detach.IndexOf("PlaceShipInSpace(visitor, visitorProperty, location);", StringComparison.Ordinal);
        waits.Should().BeGreaterThan(0);
        refuse.Should().BeGreaterThan(waits).And.BeLessThan(lastDock, "the refused ship takes the last-dock path");
        place.Should().BeGreaterThan(lastDock, "only a ship that may launch there is placed beside the wreck");

        // A run's ship detached anywhere but its pocket has left the run, so it never launches back into the pocket later.
        detach.Should().Contain("if (!waitsInPocket)\n                    ForgetRiftRunShip(visitor.Id);");
        detach.IndexOf("ForgetRiftRunShip(visitor.Id);", StringComparison.Ordinal).Should().BeLessThan(refuse);

        var undockAll = docking.Substring(docking.IndexOf("public static void UndockAllToStarport(", StringComparison.Ordinal));
        undockAll = undockAll.Substring(0, undockAll.IndexOf("// Host destroyed", StringComparison.Ordinal));
        undockAll.IndexOf("ForgetRiftRunShip(visitor.Id);", StringComparison.Ordinal).Should()
            .BeGreaterThan(0).And.BeLessThan(undockAll.IndexOf("DockAtHostStarport(visitor, hostProperty);", StringComparison.Ordinal),
                "a ship put in the starport by an unregistered, sold or given host no longer rejoins the run it waited in");
    }

    [Test]
    public void AShipTowedHomeByAnEmergencyExit_LeavesItsRiftRun()
    {
        var space = ReadSource("Service", "Space.cs").Replace("\r\n", "\n");
        var exit = space.Substring(space.IndexOf("public static void PerformEmergencyExit(", StringComparison.Ordinal));
        exit = exit.Substring(0, exit.IndexOf("public static int GetModuleBonus(", StringComparison.Ordinal));
        var stays = exit.IndexOf("if (playerCount > 1 || isPiloted)\n                return;", StringComparison.Ordinal);
        var forget = exit.IndexOf("ForgetRiftRunShip(dbShip.Id);", StringComparison.Ordinal);
        stays.Should().BeGreaterThan(0);
        forget.Should().BeGreaterThan(stays, "only a ship actually towed home leaves the run")
            .And.BeGreaterThan(exit.IndexOf("dbProperty.Positions.Remove(PropertyLocationType.CurrentPosition);", StringComparison.Ordinal));
    }
}
