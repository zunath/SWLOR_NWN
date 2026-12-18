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

    private static ScriptedMinigameRandom SuccessfulRoll(int roll = 0) =>
        new(100, ScavengeQuickSearch.BaseDc, 1, roll, 20);
}
