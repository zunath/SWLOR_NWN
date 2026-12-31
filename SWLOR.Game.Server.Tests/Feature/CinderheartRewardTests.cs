using System.Text;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.LootTableDefinition;
using SWLOR.Game.Server.Feature.RecipeDefinition.SmitheryRecipeDefinition;
using SWLOR.Game.Server.Service.CraftService;

namespace SWLOR.Game.Server.Tests.Feature;

public sealed class CinderheartRewardTests
{
    [Test]
    public void HoardHasOneHiddenMarkerBeyondTheCraterAndUsesTheNormalLootContainer()
    {
        var nexus = Read("Module/git/esh_cindernexus.git.json");
        var marker = nexus["WaypointList"]!["value"]!
            .Where(w => Value(w, "Tag") == CinderheartHoard.Marker).Should().ContainSingle().Which;
        marker["XPosition"]!["value"]!.Value<float>().Should().Be(100f);
        marker["YPosition"]!["value"]!.Value<float>().Should().Be(150.5f);
        marker["ZPosition"]!["value"]!.Value<float>().Should().Be(0f);
        Value(marker, "MapNoteEnabled").Should().Be("0");
        nexus["Placeable List"]!["value"]!.Should().NotContain(p => Value(p, "Appearance") == "478");

        var container = Read("Module/utp/corpse.utp.json");
        Value(container, "Tag").Should().Be("corpse");
        Value(container, "HasInventory").Should().Be("1");
        Value(container, "Useable").Should().Be("1");
        Value(container, "OnClosed").Should().Be(ScriptName.OnCorpseClosed);
        Value(container, "OnInvDisturbed").Should().Be(ScriptName.OnCorpseDisturbed);
    }

    [Test]
    public void HoardUsesTheChirodactylGemRolls()
    {
        const string gems = "DATHOMIR_CHIRODACTYL_GEMS";
        string[] GemRolls(string resref) => Read($"Module/utc/{resref}.utc.json")["VarTable"]!["value"]!
            .Where(v => Value(v, "Name").StartsWith("LOOT_TABLE_", StringComparison.Ordinal))
            .Select(v => Value(v, "Value"))
            .Where(value => value.StartsWith(gems + ",", StringComparison.Ordinal))
            .ToArray();

        var rolls = GemRolls("esh_nx_wyrm");
        rolls.Should().BeEquivalentTo(GemRolls("vdathchirodac"));
        rolls.Should().BeEquivalentTo(new[] { $"{gems},100,1", $"{gems},30,1" });

        var table = new DathomirLootTableDefinition().BuildLootTables()[gems];
        table.IsRare.Should().BeFalse();
        table.Select(item => (item.Resref, item.Weight, item.MaxQuantity, item.IsRare))
            .Should().BeEquivalentTo(new[] { ("emerald", 100, 1, true), ("chiro_shard", 50, 1, true) });
    }

    [TestCase(4, "ARKOXIT", 100, "raw_arkoxit", 2, false)]
    [TestCase(5, "BASALT", 100, "nx_basalt_ore", 1, false)]
    [TestCase(6, "BLUEPRINT", 25, "bp_basalt_gs", 1, true)]
    [TestCase(9, "SCALE", 100, "nx_wyrm_shard", 1, false)]
    public void BossHasIndependentRewardRolls(int slot, string suffix, int chance, string item, int max, bool rare)
    {
        var locals = Read("Module/utc/esh_nx_wyrm.utc.json")["VarTable"]!["value"]!
            .Where(v => Value(v, "Name").StartsWith("LOOT_TABLE_", StringComparison.Ordinal))
            .ToDictionary(v => Value(v, "Name"), v => Value(v, "Value"));
        locals.Keys.Should().BeEquivalentTo(Enumerable.Range(1, 9).Select(i => $"LOOT_TABLE_{i}"));
        locals["LOOT_TABLE_1"].Should().Be("ESHAN_CINDERHEART_WYRM,100,1");
        locals["LOOT_TABLE_2"].Should().Be("ESHAN_CINDERHEART_WYRM_MATERIALS,100,2");
        locals["LOOT_TABLE_3"].Should().Be("ESHAN_CINDERHEART_WYRM_LOCKBOX,100,1");

        var table = "ESHAN_CINDERHEART_WYRM_" + suffix;
        locals[$"LOOT_TABLE_{slot}"].Should().Be($"{table},{chance},1");
        var drops = new EshanLootTableDefinition().BuildLootTables()[table];
        drops.IsRare.Should().Be(rare);
        var reward = drops.Should().ContainSingle().Which;
        reward.Resref.Should().Be(item);
        reward.MaxQuantity.Should().Be(max);
        reward.IsRare.Should().Be(rare);
        _ = Read($"Module/uti/{item}.uti.json");
    }

    [TestCase("nx_basalt_belt")]
    [TestCase("nx_ashstep_boot")]
    [TestCase("nx_kiln_gloves")]
    [TestCase("nx_basalt_ore")]
    [TestCase("nx_wyrm_shard")]
    [TestCase("bp_basalt_gs")]
    public void IdentifiedCinderheartDropsRetainTheirLore(string resref)
    {
        var item = Read($"Module/uti/{resref}.uti.json");
        var lore = item["Description"]!["value"]!["0"]!.Value<string>()!;
        var identified = item["DescIdentified"]!["value"]!["0"]?.Value<string>();

        lore.Should().NotBeNullOrWhiteSpace();
        identified.Should().Contain(lore);
    }

    [Test]
    public void IdentifiedBasaltGreatswordShowsWyrmLoreAndCombatStats()
    {
        var blade = Read("Module/uti/nx_basalt_gs.uti.json");
        var lore = blade["Description"]!["value"]!["0"]!.Value<string>()!;
        var identified = blade["DescIdentified"]!["value"]!["0"]!.Value<string>();

        lore.Should().Contain("Cinderheart Wyrm's scales");
        identified.Should().Be($"{lore}\n\nAccuracy Stat: PER\nDamage Stat: MGT");
    }

    [Test]
    public void BasaltGreatswordRequiresItsBlueprintAndMatchesItsTierBudget()
    {
        var recipeBook = Read("Module/uti/bp_basalt_gs.uti.json");
        Value(recipeBook, "Tag").Should().Be("RECIPE");
        var unlock = recipeBook["VarTable"]!["value"]!.Should().ContainSingle().Which;
        Value(unlock, "Name").Should().Be("RECIPES");
        Value(unlock, "Value").Should().Be(((int)RecipeType.BasaltEdgeGreatsword).ToString());

        var recipes = new WeaponRecipes().BuildRecipes();
        var basalt = recipes[RecipeType.BasaltEdgeGreatsword];
        var standard = recipes[RecipeType.ChiroGreatSword];
        basalt.Resref.Should().Be("nx_basalt_gs");
        basalt.Level.Should().Be(standard.Level);
        basalt.Category.Should().Be(RecipeCategoryType.GreatSword);
        basalt.Quantity.Should().Be(1);
        basalt.EnhancementType.Should().Be(RecipeEnhancementType.Weapon);
        basalt.EnhancementSlots.Should().Be(standard.EnhancementSlots);
        basalt.Requirements.Select(r => r.GetType().Name).Should().BeEquivalentTo(standard.Requirements.Select(r => r.GetType().Name));
        var components = new Dictionary<string, int>(standard.Components);
        components.Remove("chiro_shard", out var units).Should().BeTrue();
        components.Add("nx_basalt_ore", units);
        components.Remove("ref_scordspar").Should().BeTrue();
        components.Add("nx_wyrm_shard", 2);
        basalt.Components.Should().BeEquivalentTo(components);

        var blade = Read("Module/uti/nx_basalt_gs.uti.json");
        var chiro = Read("Module/uti/chi_greatsword.uti.json");
        JToken.DeepEquals(blade["PropertiesList"], chiro["PropertiesList"]).Should().BeTrue(
            "the reward must not exceed Chiro's damage, delay, or required skill");
        Value(blade, "BaseItem").Should().Be(Value(chiro, "BaseItem"));

        var palette = Read("Module/itp/itempalcus.itp.json");
        var entries = palette.Descendants().OfType<JProperty>().Where(p => p.Name == "RESREF");
        foreach (var resref in new[] { "bp_basalt_gs", "nx_basalt_ore", "nx_wyrm_shard", "nx_basalt_gs" })
            entries.Count(e => e.Value["value"]!.Value<string>() == resref).Should().Be(1);
    }

    private static JObject Read(string path)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        var root = directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
        return JObject.Parse(File.ReadAllText(Path.Combine(root, path), Encoding.Latin1));
    }

    private static string Value(JToken token, string field) => token[field]!["value"]!.Value<string>()!;
}
