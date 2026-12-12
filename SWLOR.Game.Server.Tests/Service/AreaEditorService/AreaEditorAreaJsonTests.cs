using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorAreaJsonTests
{
    private const string LinkPrefix = "AREAEDIT_LINK_";
    private const string MistTag = "WEATHER_MIST";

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
        var json = AreaEditorAreaJson.PrepareForSave(Template, "Saved Name", "AREAEDIT_Y", LinkPrefix, MistTag);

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
        AreaEditorAreaJson.PrepareForSave("{\"a\":1}", "A", "T", LinkPrefix, MistTag).Should().BeEmpty();
    }

    /// <summary>Checks the mist the weather places is not stored, while mist a builder placed is kept.</summary>
    [Test]
    public void PrepareForSave_DropsWeatherMistAndKeepsBuilderMist()
    {
        var live = JObject.Parse(Template);
        var placeables = List(Git(Template), "Placeable List");
        placeables.Add(Placeable("x3_plc_mist", MistTag));
        placeables.Add(Placeable("x3_plc_mist", MistTag));
        placeables.Add(Placeable("x3_plc_mist", "MarshMist"));
        live["GIT"]!["value"]!["Placeable List"]!["value"] = placeables;

        var json = AreaEditorAreaJson.PrepareForSave(live.ToString(), "Saved", "AREAEDIT_Y", LinkPrefix, MistTag);

        List(Git(json), "Placeable List").Select(item => item["Tag"]!["value"]!.Value<string>())
            .Should().Equal("chair", "MarshMist");
    }

    /// <summary>Checks JSON that parses but is not shaped like an area reads as "not an area" and never throws.</summary>
    [TestCase("{\"ARE\":0,\"GIT\":{\"value\":{}}}")]
    [TestCase("{\"ARE\":[1],\"GIT\":{\"value\":{}}}")]
    [TestCase("{\"ARE\":{\"value\":{}},\"GIT\":\"text\"}")]
    [TestCase("{\"ARE\":{\"value\":7},\"GIT\":{\"value\":[]}}")]
    [TestCase("[1,2]")]
    public void EveryReader_RefusesJsonThatIsNotAnArea(string json)
    {
        AreaEditorAreaJson.PrepareForSave(json, "A", "T", LinkPrefix, MistTag).Should().BeEmpty();
        AreaEditorAreaJson.BuildNew(json, "A", "T", "ttd01", 2, 2, new AreaEditorTile(1, 0, 0), true).Should().BeEmpty();
        AreaEditorAreaJson.ReadInfo(json).Should().BeNull();
        AreaEditorAreaJson.ReadGrid(json).Should().BeNull();
        AreaEditorAreaJson.CountObjects(json).Should().BeEmpty();
        AreaEditorAreaJson.ToModuleFiles(json, "a", "b", "c").Should().BeNull();
    }

    /// <summary>Checks an area whose fields hold the wrong kind of value is read without throwing.</summary>
    [Test]
    public void EveryReader_ToleratesFieldsOfTheWrongKind()
    {
        var damaged = JObject.Parse(Template);
        damaged["ARE"]!["value"]!["Name"] = 5;
        damaged["ARE"]!["value"]!["Width"] = "wide";
        damaged["ARE"]!["value"]!["Tile_List"] = new JArray(1, 2);
        damaged["GIT"]!["value"]!["Creature List"] = 3;
        damaged["GIT"]!["value"]!["WaypointList"] = "none";
        var json = damaged.ToString();

        AreaEditorAreaJson.PrepareForSave(json, "A", "T", LinkPrefix, MistTag).Should().NotBeEmpty();
        AreaEditorAreaJson.BuildNew(json, "A", "T", "ttd01", 2, 2, new AreaEditorTile(1, 0, 0), true).Should().BeEmpty();
        AreaEditorAreaJson.ReadInfo(json).Width.Should().Be(0);
        AreaEditorAreaJson.ReadGrid(json).Should().BeNull();
        AreaEditorAreaJson.CountObjects(json)["WaypointList"].Should().Be(0);
        AreaEditorAreaJson.ToModuleFiles(json, "a", "b", "c").Should().NotBeNull();
    }

    private static JObject Placeable(string resref, string tag) => new()
    {
        ["__struct_id"] = 9,
        ["TemplateResRef"] = new JObject { ["type"] = "resref", ["value"] = resref },
        ["Tag"] = new JObject { ["type"] = "cexostring", ["value"] = tag }
    };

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

    /// <summary>
    /// Checks each comment row carries the struct Id of the instance it belongs to, as the module's own
    /// GIC files do (9 for a placeable, 5 for a waypoint, 1 for a trigger, 8 for a door).
    /// </summary>
    [Test]
    public void ToModuleFiles_GivesCommentRowsTheirInstanceStructIds()
    {
        var area = JObject.Parse(Template);
        // An instance without a struct Id of its own gets the one its list always has.
        ((JArray)area["GIT"]!["value"]!["Door List"]!["value"]!).Add(new JObject
        {
            ["Tag"] = new JObject { ["type"] = "cexostring", ["value"] = "door" }
        });

        var gic = JObject.Parse(AreaEditorAreaJson.ToModuleFiles(area.ToString(), "my_cave", "My Cave", "MY_CAVE").Gic);

        StructIds(gic, "Placeable List").Should().Equal(9);
        StructIds(gic, "WaypointList").Should().Equal(5, 5);
        StructIds(gic, "TriggerList").Should().Equal(1);
        StructIds(gic, "Door List").Should().Equal(8);
    }

    /// <summary>
    /// Checks a stored object that is not a struct makes the input unusable rather than throwing.
    /// </summary>
    [Test]
    public void ToModuleFiles_InstanceThatIsNotAStruct_ReturnsNull()
    {
        var area = JObject.Parse(Template);
        ((JArray)area["GIT"]!["value"]!["TriggerList"]!["value"]!).Add(1);

        AreaEditorAreaJson.ToModuleFiles(area.ToString(), "my_cave", "My Cave", "MY_CAVE").Should().BeNull();
    }

    private static List<int> StructIds(JObject owner, string field) =>
        List(owner, field).Select(row => (int)row["__struct_id"]!).ToList();

    /// <summary>
    /// Checks exported text is written as single Windows-1252 bytes, including the letters Latin-1 lacks:
    /// the game shows anything else as the wrong letter.
    /// </summary>
    [Test]
    public void ModuleFiles_AreWrittenAsWindows1252()
    {
        var encoding = AreaEditorModuleFiles.TextEncoding;
        encoding.GetBytes("C\u0153ur caf\u00E9").Should().Equal(0x43, 0x9C, 0x75, 0x72, 0x20, 0x63, 0x61, 0x66, 0xE9);

        var files = AreaEditorAreaJson.ToModuleFiles(Template, "my_cave", "C\u0153ur", "MY_CAVE");
        var bytes = encoding.GetBytes(files.Are);
        bytes.Should().Contain((byte)0x9C).And.NotContain((byte)0xC5, "UTF-8 would write the letter as two bytes");
        ((string)JObject.Parse(encoding.GetString(bytes))["Name"]!["value"]!["0"]!).Should().Be("C\u0153ur");
    }

    /// <summary>
    /// Checks a name is only usable when the game's character set holds every character of it: anything
    /// else would be written to a module file as a question mark.
    /// </summary>
    [TestCase("Cantina", true)]
    [TestCase("C\u0153ur caf\u00E9", true)]
    [TestCase("", true)]
    [TestCase("Cave \u03A9", false)]
    [TestCase("\u6D1E\u7A74", false)]
    public void CanEncode_AcceptsOnlyTheGamesCharacterSet(string text, bool expected)
    {
        AreaEditorModuleFiles.CanEncode(text).Should().Be(expected);
    }

    /// <summary>
    /// Checks a save stores the sky and fog it is given, not the ones the live area shows: while a storm
    /// passes the live area shows the storm's, and an export would carry them into the module. The engine
    /// keeps the look in the ARE part and again, as the live values, in the GIT part.
    /// </summary>
    [Test]
    public void PrepareForSave_StoresTheGivenSkyAndFog()
    {
        var live = JObject.Parse(Template);
        var are = (JObject)live["ARE"]!["value"]!;
        var properties = (JObject)live["GIT"]!["value"]!["AreaProperties"]!["value"]!;
        properties["SkyBox"] = new JObject { ["type"] = "byte", ["value"] = 9 };
        foreach (var owner in new[] { are, properties })
        {
            owner["SunFogAmount"] = new JObject { ["type"] = "byte", ["value"] = 99 };
            owner["MoonFogAmount"] = new JObject { ["type"] = "byte", ["value"] = 98 };
            owner["SunFogColor"] = new JObject { ["type"] = "dword", ["value"] = 1 };
            owner["MoonFogColor"] = new JObject { ["type"] = "dword", ["value"] = 2 };
        }

        var look = new SWLOR.Game.Server.Service.WeatherService.WeatherAreaLook(3, 37, 61, 0x203040, 0x506070);
        var json = AreaEditorAreaJson.PrepareForSave(live.ToString(), "Saved", "AREAEDIT_Y", LinkPrefix, MistTag, look);

        var stored = JObject.Parse(json);
        var storedProperties = (JObject)stored["GIT"]!["value"]!["AreaProperties"]!["value"]!;
        storedProperties["SkyBox"]!["value"]!.Value<int>().Should().Be(3);
        storedProperties["MusicDay"]!["value"]!.Value<int>().Should().Be(5, "other live values are kept");
        foreach (var owner in new[] { (JObject)stored["ARE"]!["value"]!, storedProperties })
        {
            owner["SunFogAmount"]!["value"]!.Value<int>().Should().Be(37);
            owner["MoonFogAmount"]!["value"]!.Value<int>().Should().Be(61);
            owner["SunFogColor"]!["value"]!.Value<int>().Should().Be(0x403020, "area data stores colours as 0xBBGGRR");
            owner["MoonFogColor"]!["value"]!.Value<int>().Should().Be(0x706050);
        }

        ((JObject)stored["ARE"]!["value"]!).ContainsKey("SkyBox").Should().BeFalse("a field the engine did not write is not added");

        var untouched = AreaEditorAreaJson.PrepareForSave(live.ToString(), "Saved", "AREAEDIT_Y", LinkPrefix, MistTag);
        JObject.Parse(untouched)["ARE"]!["value"]!["SunFogAmount"]!["value"]!.Value<int>().Should().Be(99,
            "without a look the live values are kept");
    }

    // The template with the fields an engine area always has for its weather, and with area variables.
    private static string WithWeatherAndVariables()
    {
        var area = JObject.Parse(Template);
        var are = (JObject)area["ARE"]!["value"]!;
        are["ChanceRain"] = new JObject { ["type"] = "int", ["value"] = 0 };
        are["ChanceSnow"] = new JObject { ["type"] = "int", ["value"] = 0 };
        var variables = new JArray();
        foreach (var name in new[] { "AREA_EDITOR_WEATHER", "VAR_WEATHER_CLIMATE", "TINT_MAP_COMPAT_REFRESHED" })
        {
            variables.Add(new JObject
            {
                ["__struct_id"] = 0,
                ["Name"] = new JObject { ["type"] = "cexostring", ["value"] = name },
                ["Type"] = new JObject { ["type"] = "dword", ["value"] = 1 },
                ["Value"] = new JObject { ["type"] = "int", ["value"] = 1 }
            });
        }

        ((JObject)area["GIT"]!["value"]!)["VarTable"] = new JObject { ["type"] = "list", ["value"] = variables };
        return area.ToString();
    }

    /// <summary>
    /// Checks the weather chosen for an area, which a loaded area holds as live state, is exported as
    /// the module area's chance of rain or snow.
    /// </summary>
    [TestCase(AreaEditorAreaJson.WeatherClear, 0, 0)]
    [TestCase(AreaEditorAreaJson.WeatherRain, 100, 0)]
    [TestCase(AreaEditorAreaJson.WeatherSnow, 0, 100)]
    public void ToModuleFiles_WritesTheChosenWeather(int weather, int rain, int snow)
    {
        var files = AreaEditorAreaJson.ToModuleFiles(WithWeatherAndVariables(), "my_cave", "My Cave", "MY_CAVE", weather);

        var are = JObject.Parse(files.Are);
        ((int)are["ChanceRain"]!["value"]!).Should().Be(rain);
        ((int)are["ChanceSnow"]!["value"]!).Should().Be(snow);
    }

    /// <summary>
    /// Checks an export keeps only the area variables that are settings: the notes the editor and other
    /// systems keep on a loaded area would start the permanent area in a state it was never in.
    /// </summary>
    [Test]
    public void ToModuleFiles_KeepsOnlyTheVariablesThatAreSettings()
    {
        var files = AreaEditorAreaJson.ToModuleFiles(WithWeatherAndVariables(), "my_cave", "My Cave", "MY_CAVE",
            AreaEditorAreaJson.WeatherClear, new[] { "VAR_WEATHER_CLIMATE" });

        var names = List(JObject.Parse(files.Git), "VarTable").Select(row => (string)row["Name"]!["value"]!);
        names.Should().Equal("VAR_WEATHER_CLIMATE");
    }

    /// <summary>Checks an export asked to keep every variable drops none.</summary>
    [Test]
    public void ToModuleFiles_WithoutAListOfVariables_KeepsThemAll()
    {
        var files = AreaEditorAreaJson.ToModuleFiles(WithWeatherAndVariables(), "my_cave", "My Cave", "MY_CAVE");

        List(JObject.Parse(files.Git), "VarTable").Should().HaveCount(3);
    }
}
