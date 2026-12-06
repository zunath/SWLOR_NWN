using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorAreaJsonTests
{
    private const string LinkPrefix = "AREAEDIT_LINK_";

    // A 2 x 1 area in the engine's own JSON shape, holding one of each thing a save must treat differently.
    private const string Template = @"{
      ""ARE"": { ""type"": ""struct"", ""value"": {
        ""Width"": { ""type"": ""int"", ""value"": 2 },
        ""Height"": { ""type"": ""int"", ""value"": 1 },
        ""Tileset"": { ""type"": ""resref"", ""value"": ""TTD01"" },
        ""Name"": { ""type"": ""cexolocstring"", ""value"": { ""0"": ""Template"" } },
        ""Tag"": { ""type"": ""cexostring"", ""value"": ""TEMPLATE"" },
        ""ResRef"": { ""type"": ""resref"", ""value"": ""area_template"" },
        ""Flags"": { ""type"": ""dword"", ""value"": 0 },
        ""DayNightCycle"": { ""type"": ""byte"", ""value"": 1 },
        ""IsNight"": { ""type"": ""byte"", ""value"": 1 },
        ""OnEnter"": { ""type"": ""resref"", ""value"": ""area_enter"" },
        ""Tile_List"": { ""type"": ""list"", ""value"": [
          { ""__struct_id"": 1, ""Tile_ID"": { ""type"": ""int"", ""value"": 7 }, ""Tile_Orientation"": { ""type"": ""int"", ""value"": 2 }, ""Tile_Height"": { ""type"": ""int"", ""value"": 0 }, ""Tile_MainLight1"": { ""type"": ""byte"", ""value"": 3 } },
          { ""__struct_id"": 1, ""Tile_ID"": { ""type"": ""int"", ""value"": 9 }, ""Tile_Orientation"": { ""type"": ""int"", ""value"": 1 }, ""Tile_Height"": { ""type"": ""int"", ""value"": 1 }, ""Tile_MainLight1"": { ""type"": ""byte"", ""value"": 0 } }
        ] }
      } },
      ""GIT"": { ""type"": ""struct"", ""value"": {
        ""AreaProperties"": { ""type"": ""struct"", ""value"": { ""MusicDay"": { ""type"": ""int"", ""value"": 5 } } },
        ""Creature List"": { ""type"": ""list"", ""value"": [ { ""__struct_id"": 4, ""Tag"": { ""type"": ""cexostring"", ""value"": ""npc"" } } ] },
        ""Door List"": { ""type"": ""list"", ""value"": [] },
        ""Placeable List"": { ""type"": ""list"", ""value"": [ { ""__struct_id"": 9, ""Tag"": { ""type"": ""cexostring"", ""value"": ""chair"" } } ] },
        ""TriggerList"": { ""type"": ""list"", ""value"": [ { ""__struct_id"": 1, ""Tag"": { ""type"": ""cexostring"", ""value"": ""AREAEDIT_LINK_AB12_IN_T"" } } ] },
        ""WaypointList"": { ""type"": ""list"", ""value"": [
          { ""__struct_id"": 5, ""Tag"": { ""type"": ""cexostring"", ""value"": ""AREAEDIT_LINK_AB12_IN"" } },
          { ""__struct_id"": 5, ""Tag"": { ""type"": ""cexostring"", ""value"": ""wp_keep"" } }
        ] }
      } }
    }";

    private static JObject Are(string json) => (JObject)JObject.Parse(json)["ARE"]!["value"]!;
    private static JObject Git(string json) => (JObject)JObject.Parse(json)["GIT"]!["value"]!;
    private static JArray List(JObject owner, string field) => (JArray)owner[field]!["value"]!;

    /// <summary>Checks a new area takes the requested size, tileset, name and fill, and starts with no objects.</summary>
    [Test]
    public void BuildNew_MakesAnEmptyAreaOfTheRequestedSize()
    {
        var json = AreaEditorAreaJson.BuildNew(Template, "My Cave", "AREAEDIT_X", "tin01", 3, 2,
            new AreaEditorTile(42, 3, 1), true);

        var are = Are(json);
        ((int)are["Width"]!["value"]!).Should().Be(3);
        ((int)are["Height"]!["value"]!).Should().Be(2);
        ((string)are["Tileset"]!["value"]!).Should().Be("tin01");
        ((string)are["Name"]!["value"]!["0"]!).Should().Be("My Cave");
        ((string)are["Tag"]!["value"]!).Should().Be("AREAEDIT_X");
        ((int)are["Flags"]!["value"]!).Should().Be(1, "an interior tileset makes an interior area");
        ((int)are["DayNightCycle"]!["value"]!).Should().Be(0);
        ((int)are["IsNight"]!["value"]!).Should().Be(0);

        var tiles = List(are, "Tile_List");
        tiles.Should().HaveCount(6);
        foreach (var tile in tiles)
        {
            ((int)tile["Tile_ID"]!["value"]!).Should().Be(42);
            ((int)tile["Tile_Orientation"]!["value"]!).Should().Be(3);
            ((int)tile["Tile_Height"]!["value"]!).Should().Be(1);
            ((int)tile["Tile_MainLight1"]!["value"]!).Should().Be(3, "other tile fields come from the template's first tile");
        }

        var git = Git(json);
        List(git, "Creature List").Should().BeEmpty();
        List(git, "Placeable List").Should().BeEmpty();
        List(git, "WaypointList").Should().BeEmpty();
        List(git, "TriggerList").Should().BeEmpty();
        ((int)git["AreaProperties"]!["value"]!["MusicDay"]!["value"]!).Should().Be(5, "area properties come from the template");
    }

    /// <summary>Checks an exterior tileset makes a natural exterior that keeps the template's day and night.</summary>
    [Test]
    public void BuildNew_ExteriorKeepsTheDayNightCycle()
    {
        var are = Are(AreaEditorAreaJson.BuildNew(Template, "Field", "T", "ttr01", 1, 1, new AreaEditorTile(0, 0, 0), false));

        ((int)are["Flags"]!["value"]!).Should().Be(4);
        ((int)are["DayNightCycle"]!["value"]!).Should().Be(1);
    }

    /// <summary>Checks input that cannot make an area gives an empty string, not an exception.</summary>
    [TestCase("")]
    [TestCase("not json")]
    [TestCase("{\"ARE\":{\"value\":{}}}")]
    public void BuildNew_RefusesABadTemplate(string template)
    {
        AreaEditorAreaJson.BuildNew(template, "A", "T", "ttr01", 2, 2, new AreaEditorTile(0, 0, 0), false)
            .Should().BeEmpty();
    }

    /// <summary>Checks a zero size is refused.</summary>
    [Test]
    public void BuildNew_RefusesAZeroSize()
    {
        AreaEditorAreaJson.BuildNew(Template, "A", "T", "ttr01", 0, 2, new AreaEditorTile(0, 0, 0), false)
            .Should().BeEmpty();
    }

    /// <summary>Checks a save never stores creatures or the objects links rebuild at load, and keeps the rest.</summary>
    [Test]
    public void PrepareForSave_DropsCreaturesAndLinkObjects()
    {
        var json = AreaEditorAreaJson.PrepareForSave(Template, "Saved Name", "AREAEDIT_Y", LinkPrefix);

        var git = Git(json);
        List(git, "Creature List").Should().BeEmpty();
        List(git, "Placeable List").Should().HaveCount(1);
        List(git, "TriggerList").Should().BeEmpty();
        List(git, "WaypointList").Should().ContainSingle()
            .Which["Tag"]!["value"]!.Value<string>().Should().Be("wp_keep");

        var are = Are(json);
        ((string)are["Name"]!["value"]!["0"]!).Should().Be("Saved Name");
        ((string)are["Tag"]!["value"]!).Should().Be("AREAEDIT_Y");
        List(are, "Tile_List").Should().HaveCount(2, "tiles are stored as they are");
    }

    /// <summary>Checks input that is not area JSON gives an empty string.</summary>
    [Test]
    public void PrepareForSave_RefusesOtherJson()
    {
        AreaEditorAreaJson.PrepareForSave("{\"a\":1}", "A", "T", LinkPrefix).Should().BeEmpty();
    }

    /// <summary>Checks the listing fields are read, with the tileset in lower case.</summary>
    [Test]
    public void ReadInfo_ReadsSizeTilesetAndName()
    {
        var info = AreaEditorAreaJson.ReadInfo(Template);

        info.Name.Should().Be("Template");
        info.Tag.Should().Be("TEMPLATE");
        info.Tileset.Should().Be("ttd01");
        info.Width.Should().Be(2);
        info.Height.Should().Be(1);
        AreaEditorAreaJson.ReadInfo("nope").Should().BeNull();
    }

    /// <summary>Checks tiles are read in order, and a tile list that does not match the size is refused.</summary>
    [Test]
    public void ReadGrid_ReadsTilesInOrder()
    {
        var grid = AreaEditorAreaJson.ReadGrid(Template);

        grid.Width.Should().Be(2);
        grid.Height.Should().Be(1);
        grid.Get(0, 0).Should().Be(new AreaEditorTile(7, 2, 0));
        grid.Get(1, 0).Should().Be(new AreaEditorTile(9, 1, 1));

        var mismatched = JObject.Parse(Template);
        mismatched["ARE"]!["value"]!["Width"]!["value"] = 3;
        AreaEditorAreaJson.ReadGrid(mismatched.ToString()).Should().BeNull();
    }

    /// <summary>Checks objects are counted per kind, with zero for a kind the area lacks.</summary>
    [Test]
    public void CountObjects_CountsEachKind()
    {
        var counts = AreaEditorAreaJson.CountObjects(Template);

        counts["Creature List"].Should().Be(1);
        counts["Placeable List"].Should().Be(1);
        counts["WaypointList"].Should().Be(2);
        counts["Door List"].Should().Be(0);
        counts["SoundList"].Should().Be(0, "a list the area lacks counts as empty");
    }

    /// <summary>Checks an export is three module source files in the repository's layout.</summary>
    [Test]
    public void ToModuleFiles_WritesTheModuleSourceLayout()
    {
        var files = AreaEditorAreaJson.ToModuleFiles(Template, "my_cave", "My Cave", "MY_CAVE");

        var are = JObject.Parse(files.Are);
        are.Properties().First().Name.Should().Be("__data_type");
        ((string)are["__data_type"]!).Should().Be("ARE ");
        ((string)are["ResRef"]!["value"]!).Should().Be("my_cave");
        ((string)are["Name"]!["value"]!["0"]!).Should().Be("My Cave");
        ((string)are["Tag"]!["value"]!).Should().Be("MY_CAVE");
        ((string)are["OnEnter"]!["value"]!).Should().BeEmpty("the module assigns area scripts itself");
        var names = are.Properties().Skip(1).Select(property => property.Name).ToList();
        names.Should().BeInAscendingOrder(StringComparer.Ordinal);
        files.Are.Should().EndWith("\n");

        var git = JObject.Parse(files.Git);
        ((string)git["__data_type"]!).Should().Be("GIT ");
        List(git, "Creature List").Should().BeEmpty("creatures are never exported");
        List(git, "Placeable List").Should().HaveCount(1);

        var gic = JObject.Parse(files.Gic);
        ((string)gic["__data_type"]!).Should().Be("GIC ");
        List(gic, "Placeable List").Should().HaveCount(1, "every exported object has a comment entry");
        List(gic, "WaypointList").Should().HaveCount(2);
        List(gic, "Creature List").Should().BeEmpty();

        AreaEditorAreaJson.ToModuleFiles("nope", "a", "b", "c").Should().BeNull();
    }
}
