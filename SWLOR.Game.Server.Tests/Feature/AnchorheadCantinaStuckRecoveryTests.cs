using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

public class AnchorheadCantinaStuckRecoveryTests
{
    private const string Area = "tat_anc_junix";

    [Test]
    public void StuckRecovery_ReturnsToThePublicStreetEntrance()
    {
        using var git = Read("git");
        var waypoints = git.RootElement.GetProperty("WaypointList").GetProperty("value").EnumerateArray().ToArray();
        var recovery = waypoints.Should().ContainSingle(w => Text(w, "Tag") == "STUCK_WAYPOINT").Subject;
        Text(recovery, "TemplateResRef").Should().Be("wp_stuck");

        var doors = git.RootElement.GetProperty("Door List").GetProperty("value").EnumerateArray().ToArray();
        var entrance = doors.Single(d => Text(d, "Tag") == "anchor_cantina_southdis");
        Number(entrance, "Locked").Should().Be(0, "the Anchorhead street door is the public way in");
        var distance = Distance(recovery, "XPosition", "YPosition", entrance, "X", "Y");
        distance.Should().BeLessThan(4,
            "/stuck must land at the public street entrance, not inside the keycard-locked cartel wing");

        // Every keycard door must be farther away than the street door, so the
        // recovery point cannot sit on the cartel side of one.
        foreach (var keyed in doors.Where(d => Number(d, "KeyRequired") == 1))
            Distance(recovery, "XPosition", "YPosition", keyed, "X", "Y").Should().BeGreaterThan(distance * 4,
                $"{Text(keyed, "Tag")} guards a restricted room");
    }

    [Test]
    public void StuckRecovery_KeepsToolsetCommentsAligned()
    {
        using var git = Read("git");
        using var gic = Read("gic");
        var waypoints = git.RootElement.GetProperty("WaypointList").GetProperty("value").EnumerateArray().ToArray();
        var comments = gic.RootElement.GetProperty("WaypointList").GetProperty("value");
        comments.GetArrayLength().Should().Be(waypoints.Length, "toolset comments must remain aligned with waypoint instances");
        var index = Array.FindIndex(waypoints, w => Text(w, "Tag") == "STUCK_WAYPOINT");
        Text(comments[index], "Comment").Should().Contain("STUCK_WAYPOINT").And.Contain("public street entrance");
    }

    private static double Distance(JsonElement a, string ax, string ay, JsonElement b, string bx, string by)
    {
        var dx = Number(a, ax) - Number(b, bx);
        var dy = Number(a, ay) - Number(b, by);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static JsonDocument Read(string kind) => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(FindRoot(), "Module", kind, Area + "." + kind + ".json")));

    private static string Text(JsonElement element, string field) => element.GetProperty(field).GetProperty("value").GetString()!;

    private static double Number(JsonElement element, string field) => element.GetProperty(field).GetProperty("value").GetDouble();

    private static string FindRoot()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        return root?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
