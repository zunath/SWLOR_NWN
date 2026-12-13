using System.Reflection;
using NpcAI = SWLOR.Game.Server.Service.AI;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanFarmlandsLifeTests
{
    [TestCase(0, 0, 0)]
    [TestCase(6, 0, 0)]
    [TestCase(7, 1, 2)]
    [TestCase(11, 1, 2)]
    [TestCase(12, 2, 1)]
    [TestCase(17, 2, 1)]
    [TestCase(18, 0, 0)]
    [TestCase(23, 0, 0)]
    public void FarmResidentsSwapChoresAtMidday(int hour, int mara, int lumi)
    {
        var stop = typeof(EshanFarmlandsLife).GetMethod("GetStop", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<int, bool, int>>();
        stop(hour, true).Should().Be(mara);
        stop(hour, false).Should().Be(lumi);
    }

    [Test]
    public void FarmStopsAndResidentsMatchTheExistingPlot()
    {
        using var git = Read("git");
        using var gic = Read("gic");
        var creatures = Value(git.RootElement, "Creature List").EnumerateArray().ToArray();
        var runtime = Value(git.RootElement, "WaypointList").EnumerateArray().ToArray();
        var editor = Value(gic.RootElement, "WaypointList").EnumerateArray().ToArray();
        editor.Length.Should().Be(runtime.Length);
        foreach (var stop in runtime.Where(p => Text(p, "Tag").StartsWith("es_if_") &&
                                                !Text(p, "Tag").EndsWith("_home")))
        {
            var tag = Text(stop, "Tag");
            var homeTag = tag[..tag.IndexOf('_', "es_if_".Length)] + "_home";
            var home = runtime.Single(p => Text(p, "Tag") == homeTag);
            var dx = Number(stop, "XPosition") - Number(home, "XPosition");
            var dy = Number(stop, "YPosition") - Number(home, "YPosition");
            Math.Sqrt(dx * dx + dy * dy).Should().BeLessThan(NpcAI.ReturnHomeRadius);
        }

        var marie = creatures.Single(c => Value(c, "FirstName").GetProperty("0").GetString() == "Marie");
        Text(marie, "Tag").Should().Be("Nerf");
        foreach (var name in new[] { "mara", "lumi" })
        {
            var actor = creatures.Single(c => Text(c, "Tag") == "esh_fam_" + name);
            foreach (var stop in new[] { "home", "pen", "field" })
            {
                var point = runtime.Single(p => Text(p, "Tag") == $"es_if_{name}_{stop}");
                Value(point, "HasMapNote").GetInt32().Should().Be(0);
                Number(point, "ZPosition").Should().Be(10);
                Text(editor[Array.IndexOf(runtime, point)], "Comment").Should().EndWith(" - " + stop);
                if (stop == "home")
                {
                    Number(point, "XPosition").Should().BeApproximately(Number(actor, "XPosition"), 0.000001);
                    Number(point, "YPosition").Should().BeApproximately(Number(actor, "YPosition"), 0.000001);
                }
                else if (stop == "pen")
                {
                    Number(point, "XPosition").Should().BeInRange(84, 85);
                    Number(point, "YPosition").Should().BeInRange(126.5, 128);
                }
                else
                {
                    Number(point, "XPosition").Should().BeInRange(90, 94);
                    Number(point, "YPosition").Should().BeInRange(128, 134);
                }
            }
        }

        foreach (var (name, tag, z) in new[]
                 {
                     ("dalen", "esh_fam_dalen", 10d),
                     ("sela", "esh_farm_sela", 5d),
                     ("corven", "esh_farm_corven", 5d)
                 })
        {
            var actor = creatures.Single(c => Text(c, "Tag") == tag);
            var home = runtime.Single(p => Text(p, "Tag") == $"es_if_{name}_home");
            Number(home, "XPosition").Should().BeApproximately(Number(actor, "XPosition"), 0.000001);
            Number(home, "YPosition").Should().BeApproximately(Number(actor, "YPosition"), 0.000001);
            foreach (var row in new[] { "row_a", "row_b" })
            {
                var point = runtime.Single(p => Text(p, "Tag") == $"es_if_{name}_{row}");
                Value(point, "HasMapNote").GetInt32().Should().Be(0);
                Number(point, "ZPosition").Should().Be(z);
                Text(editor[Array.IndexOf(runtime, point)], "Comment").Should().EndWith(" - " + row);
            }
        }
    }

    [Test]
    public void NerfPenHasAnOpenAisleBetweenTheEastFenceEnds()
    {
        using var git = Read("git");
        const double panelHalfLength = 2.25; // ASWTOR_034 stock collision mesh.
        var fences = Value(git.RootElement, "Placeable List").EnumerateArray()
            .Where(p => Number(p, "Appearance") == 31934 && Number(p, "X") is > 83 and < 87 &&
                        Number(p, "Y") is > 122 and < 132)
            .ToArray();
        var eastEdge = fences.Where(p => Math.Abs(Number(p, "Bearing")) > 1.5)
            .OrderBy(p => Number(p, "Y"))
            .ToArray();
        eastEdge.Should().HaveCount(2);
        var southEnd = Number(eastEdge[0], "Y") + panelHalfLength;
        var northEnd = Number(eastEdge[1], "Y") - panelHalfLength;
        (northEnd - southEnd).Should().BeGreaterThan(3);

        var returnPanel = fences.Single(p => Math.Abs(Number(p, "Bearing")) < 0.01);
        (Number(returnPanel, "X") + panelHalfLength).Should().BeApproximately(Number(eastEdge[0], "X"), 0.05);
        Number(returnPanel, "Y").Should().BeLessThan(southEnd);
        var stops = Value(git.RootElement, "WaypointList").EnumerateArray()
            .Where(p => Text(p, "Tag") is "es_if_mara_pen" or "es_if_lumi_pen").ToArray();
        stops.Should().HaveCount(2);
        foreach (var stop in stops)
            Number(stop, "YPosition").Should().BeInRange(southEnd + 0.4, northEnd - 0.4);
    }

    private static JsonElement Value(JsonElement e, string key) => e.GetProperty(key).GetProperty("value");
    private static string Text(JsonElement e, string key) => Value(e, key).GetString()!;
    private static double Number(JsonElement e, string key) => Value(e, key).GetDouble();

    private static JsonDocument Read(string kind)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        return JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root!.FullName, $"Module/{kind}/sc_eshfarmland.{kind}.json"), Encoding.Latin1));
    }
}
