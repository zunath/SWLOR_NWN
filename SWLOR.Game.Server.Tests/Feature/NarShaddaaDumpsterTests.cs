using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.LootTableDefinition;
using SWLOR.Game.Server.Service.LootService;
using SWLOR.Game.Server.Service.ScavengeService;
using SWLOR.Game.Server.Tests.Service;
using SWLOR.Game.Server.Tests.Service.Search;

namespace SWLOR.Game.Server.Tests.Feature;

public class NarShaddaaDumpsterTests
{
    private const string Sewer = "pw_ar_undrnasha";
    private const string Bin = "ns_dumpster_01";
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private static readonly LootTable Salvage =
        new NarShaddaaLootTableDefinition().BuildLootTables()[NarShaddaaDumpster.LootTableName];

    [Test]
    public void OnlySewerBinsAreEligible()
    {
        NarShaddaaDumpster.IsSewerDumpster("smug_housings", Bin).Should().BeFalse();
        NarShaddaaDumpster.IsSewerDumpster(Sewer, "ns_dumpster_04").Should().BeFalse();
        NarShaddaaDumpster.IsSewerDumpster(Sewer, "").Should().BeFalse();
    }

    [Test]
    public void SewerHasThreeUsableBinsWithDistinctCooldownsAndNoSharedInventory()
    {
        var path = Path.Combine(TestRepository.FindRoot(), "Module", "git", Sewer + ".git.json");
        using var area = JsonDocument.Parse(File.ReadAllText(path, Encoding.Latin1));
        var bins = area.RootElement.GetProperty("Placeable List").GetProperty("value").EnumerateArray()
            .Where(placeable => Value(placeable, "OnUsed").GetString() == ScriptName.OnNarShaddaaDumpsterUsed)
            .ToArray();
        bins.Should().HaveCount(3);
        bins.Select(bin => Value(bin, "Tag").GetString()).Should().OnlyHaveUniqueItems();
        foreach (var bin in bins)
        {
            NarShaddaaDumpster.IsSewerDumpster(Sewer, Value(bin, "Tag").GetString()).Should().BeTrue();
            Value(bin, "Useable").GetInt32().Should().Be(1);
            Value(bin, "Static").GetInt32().Should().Be(0);
            Value(bin, "Plot").GetInt32().Should().Be(1);
            Value(bin, "HasInventory").GetInt32().Should().Be(0);
            Value(bin, "OnHeartbeat").GetString().Should().BeEmpty();
        }

        static JsonElement Value(JsonElement element, string field) => element.GetProperty(field).GetProperty("value");
    }

    [Test]
    public void EmptySearchConsumesTheHourAndRepeatClicksCannotRerollOrExtendIt()
    {
        var player = new Player("scavenger") { EncounterCooldowns = null };
        var empty = NarShaddaaDumpster.Search(player, Bin, Now, Salvage,
            new ScriptedMinigameRandom(100, ScavengeQuickSearch.BaseDc - 1, 1));
        empty.RetryAfter.Should().Be(TimeSpan.Zero);
        empty.Find.Should().BeNull();
        player.ScavengeFindsAwaitingRoom.Should().BeEmpty();

        var reloaded = new Player("scavenger")
        {
            EncounterCooldowns = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(
                JsonSerializer.Serialize(player.EncounterCooldowns))
        };
        var blocked = NarShaddaaDumpster.Search(reloaded, Bin, Now.AddMinutes(59), Salvage, new ScriptedMinigameRandom());
        blocked.RetryAfter.Should().Be(TimeSpan.FromMinutes(1));
        blocked.Find.Should().BeNull();
        var next = NarShaddaaDumpster.Search(reloaded, Bin, Now.AddHours(1), Salvage, SuccessfulRoll());
        next.RetryAfter.Should().Be(TimeSpan.Zero);
        next.Find.Should().NotBeNull();
        reloaded.EncounterCooldowns.Should().ContainSingle();
    }

    [Test]
    public void AFindDoesNotLockOutOtherCharactersOrOtherBins()
    {
        var player = new Player("first");
        player.EncounterCooldowns["other_encounter"] = Now.AddDays(1);
        NarShaddaaDumpster.Search(player, Bin, Now, Salvage, SuccessfulRoll()).Find.Should().NotBeNull();
        NarShaddaaDumpster.Search(player, Bin, Now, Salvage, new ScriptedMinigameRandom()).RetryAfter
            .Should().Be(TimeSpan.FromHours(1));
        NarShaddaaDumpster.Search(player, "ns_dumpster_02", Now, Salvage, SuccessfulRoll()).Find.Should().NotBeNull();
        NarShaddaaDumpster.Search(new Player("second"), Bin, Now, Salvage, SuccessfulRoll()).Find.Should().NotBeNull();
        player.EncounterCooldowns["other_encounter"].Should().Be(Now.AddDays(1));
    }

    [TestCase(0, "scrap_metal", 1)]
    [TestCase(29, "scrap_metal", 1)]
    [TestCase(30, "elec_imperfect", 1)]
    [TestCase(39, "elec_imperfect", 1)]
    [TestCase(40, ScavengeLoot.GoldResref, 20)]
    [TestCase(49, ScavengeLoot.GoldResref, 20)]
    public void OneUnboostedRollUsesLocalScavengerLoot(int roll, string resref, int maximum)
    {
        var result = NarShaddaaDumpster.Search(new Player("first"), Bin, Now, Salvage, SuccessfulRoll(roll));
        result.Find.Should().Be(new ScavengeFind(resref, maximum, false));
    }

    [TestCase(0)]
    [TestCase(30)]
    [TestCase(40)]
    public void SavedSearchSurvivesRestartBeforeDeliveryAndCannotBeRolledAgain(int roll)
    {
        var player = new Player("first") { ScavengeFindsAwaitingRoom = null };
        var find = NarShaddaaDumpster.Search(player, Bin, Now, Salvage, SuccessfulRoll(roll)).Find;
        var saved = Newtonsoft.Json.JsonConvert.SerializeObject(player);
        var reloaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Player>(saved)!;

        NarShaddaaDumpster.Search(reloaded, Bin, Now.AddMinutes(1), Salvage, new ScriptedMinigameRandom())
            .RetryAfter.Should().Be(TimeSpan.FromMinutes(59));
        var recovery = ScavengeReturn.Merge(reloaded.PendingScavengeFinds, reloaded.ScavengeFindsAwaitingRoom);
        recovery.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, int>(find.Resref, find.Quantity));
        DeliverWaitingFind(reloaded, find, (_, quantity) => quantity).Should().Be(find.Quantity);
        DeliverWaitingFind(reloaded, find, (_, _) => throw new AssertionException("duplicate award"))
            .Should().Be(0);
    }

    [TestCase(21)]
    [TestCase(35)]
    [TestCase(40)]
    [TestCase(null)]
    public void HeldReceiptCannotConsumeAnotherBinsCredits(int? recorded)
    {
        var player = new Player("first");
        var credits = ScavengeLoot.GoldResref;
        var balance = 0;
        string file = null;
        string saved = null;
        void Save(Player row) => saved = Newtonsoft.Json.JsonConvert.SerializeObject(row);
        void Login()
        {
            player = Newtonsoft.Json.JsonConvert.DeserializeObject<Player>(saved)!;
            ScavengeReceipt.Load(player.Id, file);
        }

        ScavengeReturnSplit Collect(ScavengeFind find = null) =>
            ScavengeReturn.ReturnFinds(player, _ => balance, (_, n) => balance += n, Save,
                () => file = ScavengeReceipt.ForExport(player.Id), find);

        var first = NarShaddaaDumpster.Search(player, Bin, Now, Salvage, SuccessfulRoll(40)).Find;
        Collect(first);
        balance.Should().Be(20);
        var claim = player.ScavengeReturnId;
        var damaged = recorded.HasValue
            ? JsonSerializer.Serialize(new ScavengeReceipt(claim, new() { [credits] = recorded.Value }))
            : "{";
        file = damaged;
        Login();
        Collect().Should().BeNull();

        const string secondBin = "ns_dumpster_02";
        var second = NarShaddaaDumpster.Search(player, secondBin, Now, Salvage, SuccessfulRoll(40)).Find;
        Save(player);
        Login();
        player.ScavengeFindsAwaitingRoom[credits].Should().Be(20);
        Collect(second).Delivered[credits].Should().Be(20);
        Collect().Should().BeNull();
        Login();
        Collect().Should().BeNull();
        balance.Should().Be(40);
        player.ScavengeFindsAwaitingRoom.Should().BeEmpty();
        var held = player.HeldScavengeReturns.Should().ContainSingle().Which;
        held.ReturnId.Should().Be(claim);
        held.Receipt.Should().Be(damaged);
        held.Finds.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, int>(credits, 20));
        NarShaddaaDumpster.Search(player, secondBin, Now.AddMinutes(1), Salvage, new ScriptedMinigameRandom())
            .RetryAfter.Should().Be(TimeSpan.FromMinutes(59));
    }

    [TestCase(0)]
    [TestCase(6)]
    [TestCase(20)]
    public void OnlyNewlyReceivedQuantityLeavesTheWaitingList(int received)
    {
        var player = new Player("first");
        player.ScavengeFindsAwaitingRoom[ScavengeLoot.GoldResref] = 7;
        player.ScavengeFindsAwaitingRoom["scrap_metal"] = 2;
        var find = NarShaddaaDumpster.Search(player, Bin, Now, Salvage, SuccessfulRoll(40)).Find;

        DeliverWaitingFind(player, find, (_, quantity) =>
        {
            quantity.Should().Be(20);
            return received;
        }).Should().Be(received);
        var retry = ScavengeReturn.ReturnFinds(player, _ => 0, (_, _) => { }, _ => { }, () => { });
        retry.Remainder[ScavengeLoot.GoldResref].Should().Be(27 - received);
        retry.Remainder["scrap_metal"].Should().Be(2);
    }

    [TestCase(0)]
    [TestCase(9)]
    public void BoardFindsAndPendingExportsAreNeverOverwritten(int sequence)
    {
        var player = new Player("first") { PendingScavengeReturnSequence = sequence };
        player.PendingScavengeFinds["scrap_metal"] = 3;
        var find = NarShaddaaDumpster.Search(player, Bin, Now, Salvage, SuccessfulRoll()).Find;

        DeliverWaitingFind(player, find, (_, _) => throw new AssertionException("pending slot in use"))
            .Should().Be(0);
        player.PendingScavengeReturnSequence.Should().Be(sequence);
        player.PendingScavengeFinds["scrap_metal"].Should().Be(3);
        player.ScavengeFindsAwaitingRoom["scrap_metal"].Should().Be(1);
    }

    private static ScriptedMinigameRandom SuccessfulRoll(int roll = 0) =>
        new(100, ScavengeQuickSearch.BaseDc, 1, roll, 20);

    private static int DeliverWaitingFind(Player player, ScavengeFind find, Func<string, int, int> deliver)
    {
        var count = 0;
        var split = ScavengeReturn.ReturnFinds(player, _ => count, (key, n) => count += deliver(key, n),
            _ => { }, () => { }, find);
        return split?.Delivered.GetValueOrDefault(find.Resref) ?? 0;
    }

    [TearDown]
    public void ClearReceipt() => ScavengeReceipt.Load("first", null);
}
