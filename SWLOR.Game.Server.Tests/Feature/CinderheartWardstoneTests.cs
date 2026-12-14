using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

public class CinderheartWardstoneTests
{
    [TestCase(0, 4353, false)]
    [TestCase(0, 4352, true)]
    [TestCase(1, 2009, false)]
    [TestCase(1, 2008, true)]
    [TestCase(2, 1, false)]
    [TestCase(0, 0, false)]
    public void WardPhases_UseTheActualMaxHpAndDoNotRepeat(int completed, int hp, bool links)
    {
        CinderheartWardstones.ShouldLink(completed, hp, 6696).Should().Be(links);
    }

    private const int Ready = 1;
    private const int Charging = 2;
    private const int Overloading = 3;
    private const int Open = 4;

    [TestCase(Charging, false, Ready)]
    [TestCase(Overloading, false, Ready)]
    [TestCase(Open, false, 0)]
    [TestCase(Charging, true, Overloading)]
    [TestCase(Overloading, true, Ready)]
    [TestCase(Open, true, 0)]
    public void Expiry_ClosesTheWindowEvenWhenFightersLeaveBeforeHeartbeat(int state, bool hasFighters, int next)
    {
        CinderheartWardstones.StateAfterExpiry((7, state), (7, state), hasFighters).Should().Be(next);
    }

    [TestCase(8, Overloading, true)]
    [TestCase(8, Overloading, false)]
    [TestCase(7, Charging, true)]
    [TestCase(7, Open, false)]
    public void LatePulse_CannotRearmANewerAttemptOrAnotherWindow(int attempt, int state, bool hasFighters)
    {
        CinderheartWardstones.StateAfterExpiry((attempt, state), (7, Overloading), hasFighters).Should().BeNull();
    }

    [Test]
    public void Nexus_HasTwoFlankingSpawnMarkersButNoPreplacedWardstones()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Module")))
            root = root.Parent;

        root.Should().NotBeNull();
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root!.FullName, "Module", "git", "esh_cindernexus.git.json")));
        var markers = document.RootElement.GetProperty("WaypointList").GetProperty("value")
            .EnumerateArray()
            .Where(p => Field(p, "Tag").GetString()!.StartsWith("eu_nx_ward_", StringComparison.Ordinal))
            .ToDictionary(p => Field(p, "Tag").GetString()!);

        markers.Keys.Should().BeEquivalentTo(new[] { "eu_nx_ward_w_wp", "eu_nx_ward_e_wp" });
        Field(markers["eu_nx_ward_w_wp"], "XPosition").GetSingle().Should().Be(90f);
        Field(markers["eu_nx_ward_e_wp"], "XPosition").GetSingle().Should().Be(110f);
        foreach (var marker in markers.Values)
        {
            Field(marker, "YPosition").GetSingle().Should().Be(94f);
            Field(marker, "ZPosition").GetSingle().Should().Be(0f);
        }

        var placed = document.RootElement.GetProperty("Placeable List").GetProperty("value").EnumerateArray();
        placed.Should().NotContain(p => Field(p, "Tag").GetString()!.StartsWith("eu_nx_ward_", StringComparison.Ordinal) ||
            Field(p, "TemplateResRef").GetString() == CinderheartWardstones.WardstoneResref);

        using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName, "Module", "utp", $"{CinderheartWardstones.WardstoneResref}.utp.json")));
        var stone = blueprint.RootElement;
        Field(stone, "OnClick").GetString().Should().Be(ScriptName.OnPlaceableCinderheartWardstoneClick);
        Field(stone, "OnUsed").GetString().Should().Be(ScriptName.OnPlaceableCinderheartWardstoneUse);
        Field(stone, "Useable").GetInt32().Should().Be(1);
        Field(stone, "Static").GetInt32().Should().Be(0);
        Field(stone, "Plot").GetInt32().Should().Be(1);
    }

    private static JsonElement Field(JsonElement obj, string key) => obj.GetProperty(key).GetProperty("value");
}
