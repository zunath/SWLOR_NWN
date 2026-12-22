using System.Text;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.LootTableDefinition;
using SWLOR.Game.Server.Feature.SpawnDefinition;
using SWLOR.Game.Server.Service.ScavengeService;
using SWLOR.Game.Server.Tests.Service;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public sealed class EshanUnderwaysEncounterTests
{
    [TestCase("esh_sluicemkt", "eu_sn_smuggler:1,eu_sn_hauler:1,eu_sn_cache:1,eu_sn_sentry:1")]
    [TestCase("esh_ruindescent", "eu_vd_wolf:2,eu_vd_cache:1")]
    [TestCase("esh_prismgrotto", "eu_dp_echaolm:2,eu_dp_cache:1")]
    public void EncounterUsesOnlyFixedRoomMarkers(string area, string expected)
    {
        var git = Read($"Module/git/{area}.git.json");
        var are = Read($"Module/are/{area}.are.json");
        var waypoints = (JArray)(git["WaypointList"] ?? git["Waypoint List"])!["value"]!;
        var spawnTables = new EshanSpawnDefinition().BuildSpawnTables();
        var markers = waypoints.Where(waypoint => spawnTables.ContainsKey(Value(waypoint, "Tag"))).ToArray();
        markers.GroupBy(marker => Value(marker, "Tag")).Select(group => $"{group.Key}:{group.Count()}")
            .Should().BeEquivalentTo(expected.Split(','));

        var arrivals = waypoints.Where(waypoint =>
            Value(waypoint, "Tag").StartsWith("eu_w_", StringComparison.Ordinal) ||
            Value(waypoint, "Tag") == "STUCK_WAYPOINT").ToArray();
        var teleporters = git["Placeable List"]!["value"]!
            .Where(placeable => Value(placeable, "TemplateResRef") == "tele_obj").ToArray();
        arrivals.Should().NotBeEmpty();

        foreach (var marker in markers)
        {
            var x = Coordinate(marker, "XPosition");
            var y = Coordinate(marker, "YPosition");
            x.Should().BeInRange(0.01, 10 * Coordinate(are, "Width") - 0.01);
            y.Should().BeInRange(0.01, 10 * Coordinate(are, "Height") - 0.01);
            foreach (var arrival in arrivals)
                DistanceSquared(x, y, arrival, "XPosition", "YPosition").Should().BeGreaterThan(100, Value(arrival, "Tag"));
            foreach (var teleporter in teleporters)
                DistanceSquared(x, y, teleporter, "X", "Y").Should().BeGreaterThan(100, Value(teleporter, "Tag"));
        }
    }

    [TestCase("eu_sn_smuggler", "esh_scrap_smug", ObjectType.Creature)]
    [TestCase("eu_sn_hauler", "fdy_hauler", ObjectType.Creature)]
    [TestCase("eu_sn_sentry", "fdy_sentry", ObjectType.Creature)]
    [TestCase("eu_vd_wolf", "esh_veinwolf", ObjectType.Creature)]
    [TestCase("eu_dp_echaolm", "esh_echaolm", ObjectType.Creature)]
    [TestCase("eu_sn_cache", "cz220_cache", ObjectType.Placeable)]
    [TestCase("eu_vd_cache", "cz220_cache", ObjectType.Placeable)]
    [TestCase("eu_dp_cache", "cz220_cache", ObjectType.Placeable)]
    public void EachMarkerHasOneStockBlueprint(string table, string resref, ObjectType type)
    {
        var spawn = new EshanSpawnDefinition().BuildSpawnTables()[table].Spawns.Should().ContainSingle().Subject;
        spawn.Resref.Should().Be(resref);
        spawn.Type.Should().Be(type);
        var extension = type == ObjectType.Creature ? "utc" : "utp";
        File.Exists(Path.Combine(Root(), $"Module/{extension}/{resref}.{extension}.json")).Should().BeTrue();
    }

    [TestCase("ESHAN_SLUICE_HAULER", "elec_flawed")]
    [TestCase("ESHAN_SLUICE_SENTRY", "elec_flawed")]
    [TestCase("ESHAN_VEILED_SALVAGE", "emerald")]
    [TestCase("ESHAN_PRISM_SURVEY", "ref_keromber")]
    public void NewLootUsesOnlyItsIntendedMaterial(string table, string resref)
    {
        var item = new EshanLootTableDefinition().BuildLootTables()[table].Should().ContainSingle().Subject;
        item.Resref.Should().Be(resref);
        item.MaxQuantity.Should().Be(1);
        item.IsRare.Should().BeFalse();
    }

    [Test]
    public void SluiceRationCache_UsesStockCookingIngredients()
    {
        var table = new EshanLootTableDefinition().BuildLootTables()["ESHAN_SLUICE_FARMLANDS"];
        table.Select(item => (item.Resref, item.MaxQuantity, item.IsRare))
            .Should().BeEquivalentTo(new[] { ("bread_flour", 1, false), ("esh_egg", 3, false) });
        ScavengeLoot.Roll(table, 0, 0, false, new ScriptedMinigameRandom(0, 1))
            .Should().Be(new ScavengeFind("bread_flour", 1, false));
        ScavengeLoot.Roll(table, 0, 0, false, new ScriptedMinigameRandom(99, 3))
            .Should().Be(new ScavengeFind("esh_egg", 3, false));
        foreach (var item in table)
            File.Exists(Path.Combine(Root(), $"Module/uti/{item.Resref}.uti.json")).Should().BeTrue();

        var eggs = Read("Module/uti/esh_egg.uti.json");
        eggs["DescIdentified"]!["value"]!["0"]!.Value<string>()!.Should().Contain("Farmlands");
    }

    [TestCase("esh_nx_ashveil", "ESHAN_CINDERHEART_ASHVEIL,10,1")]
    [TestCase("esh_nx_emberclaw", "ESHAN_CINDERHEART_EMBERCLAW,10,1")]
    public void CinderheartWyrmling_KeepsRareGearAndAddsOneOreRoll(string resref, string rareRoll)
    {
        var git = Read("Module/git/esh_cindernexus.git.json");
        var placed = git["Creature List"]!["value"]!
            .Where(creature => Value(creature, "TemplateResRef") == resref)
            .Should().ContainSingle().Subject;
        var blueprint = Read($"Module/utc/{resref}.utc.json");

        foreach (var creature in new[] { placed, blueprint })
        {
            var locals = creature["VarTable"]!["value"]!
                .Where(local => Value(local, "Name").StartsWith("LOOT_TABLE_", StringComparison.Ordinal))
                .ToDictionary(local => Value(local, "Name"), local => Value(local, "Value"));
            locals.Should().HaveCount(2)
                .And.Contain("LOOT_TABLE_1", rareRoll)
                .And.Contain("LOOT_TABLE_2", "ESHAN_CINDERHEART_WYRMLING_MATERIALS,100,1");
        }
    }

    [Test]
    public void CinderheartWyrmlingMaterials_UsesOneUnitOfStockRawOre()
    {
        var table = new EshanLootTableDefinition().BuildLootTables()["ESHAN_CINDERHEART_WYRMLING_MATERIALS"];

        table.IsRare.Should().BeFalse();
        table.Select(item => (item.Resref, item.Weight, item.MaxQuantity, item.IsRare)).Should()
            .BeEquivalentTo(new[] { ("raw_keromber", 75, 1, false), ("raw_jasioclase", 25, 1, false) });
        foreach (var item in table)
            File.Exists(Path.Combine(Root(), $"Module/uti/{item.Resref}.uti.json")).Should().BeTrue();
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private static JObject Read(string path) => JObject.Parse(File.ReadAllText(Path.Combine(Root(), path), Encoding.Latin1));
    private static string Value(JToken token, string field) => token[field]!["value"]!.Value<string>()!;
    private static double DistanceSquared(double x, double y, JToken token, string xField, string yField) =>
        Math.Pow(x - Coordinate(token, xField), 2) + Math.Pow(y - Coordinate(token, yField), 2);

    private static double Coordinate(JToken token, string field) => token[field]!["value"]!.Value<double>();
}
