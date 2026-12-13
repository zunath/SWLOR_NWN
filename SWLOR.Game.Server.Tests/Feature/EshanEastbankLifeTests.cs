using System.Reflection;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanEastbankLifeTests
{
    [TestCase(6, 0, 0)]
    [TestCase(7, 1, 1)]
    [TestCase(10, 1, 1)]
    [TestCase(11, 1, 2)]
    [TestCase(12, 2, 2)]
    [TestCase(17, 2, 3)]
    [TestCase(18, 0, 3)]
    [TestCase(19, 0, 0)]
    public void EastbankChoresRespectTheDayAndDusk(int hour, int house, int yard)
    {
        int Stop(string method) => typeof(EshanEastbankLife)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<int, int>>()(hour);

        Stop("GetHouseholdStop").Should().Be(house);
        Stop("GetStockStop").Should().Be(yard);
    }

    [Test]
    public void HouseholdUsesItsOwnRealHomeAndNamedDaytimeStops()
    {
        using var mod = Read("ifo", "module");
        using var outside = Read("git", "sc_eshfarmland");
        using var inside = Read("git", "esh_veyr_house");
        using var outsideEditor = Read("gic", "sc_eshfarmland");
        using var insideEditor = Read("gic", "esh_veyr_house");
        Value(mod.RootElement, "Mod_Area_list").EnumerateArray()
            .Count(area => Text(area, "Area_Name") == "esh_veyr_house").Should().Be(1);

        foreach (var (area, editor) in new[] { (outside.RootElement, outsideEditor.RootElement),
                     (inside.RootElement, insideEditor.RootElement) })
            foreach (var list in new[] { "Placeable List", "WaypointList", "Creature List" })
                Value(area, list).GetArrayLength().Should().Be(Value(editor, list).GetArrayLength());

        var outdoorPoints = Tags(outside.RootElement, "WaypointList");
        var indoorPoints = Tags(inside.RootElement, "WaypointList");
        for (var index = 1; index <= 2; index++)
        {
            outdoorPoints.Should().Contain(new[] { $"es_eb_dummy{index}", $"es_eb_line{index}", $"es_eb_porch{index}" });
            indoorPoints.Should().Contain(new[] { $"es_eb_room{index}", $"es_eb_entry{index}" });
        }

        CheckDoor(outside.RootElement, "es_eb_front", "es_eb_arr_in", indoorPoints);
        CheckDoor(inside.RootElement, "es_eb_exit", "es_eb_arr_out", outdoorPoints);
        Tags(outside.RootElement, "Creature List").Count(tag => tag == "es_eb_rellan").Should().Be(1);
        foreach (var resref in new[] { "es_eb_sena", "es_eb_tovin" })
        {
            using var utc = Read("utc", resref);
            Text(utc.RootElement, "Conversation").Should().Be(resref);
            Tags(outside.RootElement, "Creature List").Should().NotContain(resref);
            Tags(inside.RootElement, "Creature List").Should().NotContain(resref);
            Value(utc.RootElement, "VarTable").EnumerateArray()
                .Single(v => Text(v, "Name") == "AI_FLAGS").GetProperty("Value").GetProperty("value")
                .GetInt32().Should().Be(0); // The authored routine, not static home-return AI, owns these walkers.
        }
    }

    private static void CheckDoor(JsonElement area, string tag, string landing, string[] points)
    {
        var door = Value(area, "Placeable List").EnumerateArray().Single(p => Text(p, "Tag") == tag);
        Text(door, "TemplateResRef").Should().Be("tele_obj");
        Value(door, "Appearance").GetInt32().Should().Be(479);
        var variables = Value(door, "VarTable").EnumerateArray().ToDictionary(v => Text(v, "Name"));
        Text(variables["DESTINATION"], "Value").Should().Be(landing);
        Value(variables["TELEPORT_PARTY_MEMBERS"], "Value").GetInt32().Should().Be(0);
        points.Count(point => point == landing).Should().Be(1);
    }

    private static string[] Tags(JsonElement e, string list) =>
        Value(e, list).EnumerateArray().Select(o => Text(o, "Tag")).ToArray();
    private static JsonElement Value(JsonElement e, string key) => e.GetProperty(key).GetProperty("value");
    private static string Text(JsonElement e, string key) => Value(e, key).GetString()!;

    private static JsonDocument Read(string type, string resref)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        return JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root!.FullName, $"Module/{type}/{resref}.{type}.json"), Encoding.Latin1));
    }
}
