using System.Reflection;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

public class HighcrestLibraryPupilsTests
{
    private const BindingFlags ControllerMembers = BindingFlags.Static | BindingFlags.NonPublic;

    [TestCase(0, false)]
    [TestCase(5, false)]
    [TestCase(6, true)]
    [TestCase(12, true)]
    [TestCase(17, true)]
    [TestCase(18, false)]
    [TestCase(23, false)]
    public void Schedule_UsesWorldDawnAndDusk(int hour, bool daylight)
    {
        var schedule = typeof(HighcrestLibraryPupils).GetMethod("IsPracticeHours", ControllerMembers);
        ((bool)schedule!.Invoke(null, new object[] { hour })!).Should().Be(daylight);
    }

    [TestCase(0, new[] { 6, 9, 14, 16 }, new[] { 0, 1, 2, 3 })]
    [TestCase(12, new[] { 12, 14, 16 }, new[] { 1, 2, 3 })]
    [TestCase(13, new[] { 14, 16 }, new[] { 2, 3 })]
    [TestCase(18, new int[] { }, new int[] { })]
    public void Coaching_OnlyOffersTheCurrentRemarkOncePerLessonSlot(
        int tutorFreeFromHour, int[] expectedHours, int[] expectedRemarks)
    {
        var nextRemark = typeof(HighcrestLibraryPupils).GetMethod("GetNextCoachingIndex", ControllerMembers)!
            .CreateDelegate<Func<int, int, int>>();
        var spoken = new List<(int Hour, int Remark)>();
        var lastRemark = -1;
        for (var minute = 0; minute < 24 * 60; minute++)
        {
            var hour = minute / 60;
            var remark = nextRemark(hour, lastRemark);
            if (remark < 0 || hour < tutorFreeFromHour)
                continue;

            spoken.Add((hour, remark));
            lastRemark = remark;
        }

        spoken.Select(line => line.Hour).Should().Equal(expectedHours);
        spoken.Select(line => line.Remark).Should().Equal(expectedRemarks);
        nextRemark(6, -1).Should().Be(0, "a fresh lesson starts with the morning remark again");
    }

    [Test]
    public void BothPupils_TravelThroughTheThreeAreasToSeparateMatPositions()
    {
        var areas = new[] { "pw_ar_sc_eshanci", "pw_ar_sc_eshancm", "pw_sc_hclibrary" };
        var waypoints = areas
            .SelectMany(area => ReadList($"Module/git/{area}.git.json", "WaypointList")
                .Select(waypoint => (Area: area, Tag: Value(waypoint, "Tag").GetString()!)))
            .ToLookup(waypoint => waypoint.Tag, StringComparer.OrdinalIgnoreCase);
        var commonRoute = (IReadOnlyList<string>)typeof(HighcrestLibraryPupils)
            .GetProperty("StreetAndHallRoute", ControllerMembers)!.GetValue(null)!;

        for (var pupil = 1; pupil <= 2; pupil++)
        {
            var route = new[] { $"hc_pupil_home_{pupil}" }
                .Concat(commonRoute)
                .Append($"hc_pupil_mat_{pupil}");
            var routeAreas = route.Select(tag => waypoints[tag].Single().Area).ToArray();
            var crossings = routeAreas.Where((area, index) => index == 0 || area != routeAreas[index - 1]);

            crossings.Should().Equal(areas);
        }
    }

    [Test]
    public void BothMatPositions_AreWithinTalkingDistanceOfTutorVenn()
    {
        const string library = "Module/git/pw_sc_hclibrary.git.json";
        var tutor = ReadList(library, "Creature List")
            .Single(creature => Value(creature, "Tag").GetString() == "hc_lib_tutor");
        var waypoints = ReadList(library, "WaypointList");
        foreach (var tag in new[] { "hc_pupil_mat_1", "hc_pupil_mat_2" })
        {
            var mat = waypoints.Single(waypoint => Value(waypoint, "Tag").GetString() == tag);
            var distance = Math.Sqrt(new[] { "XPosition", "YPosition", "ZPosition" }.Sum(field =>
                Math.Pow(Value(tutor, field).GetDouble() - Value(mat, field).GetDouble(), 2)));
            (distance + 0.8).Should().BeLessThanOrEqualTo(20,
                $"a pupil arriving within 0.8 meters of {tag} must be able to hear Marek at normal volume");
        }
    }

    [Test]
    public void Pupils_AreSafeToStageAndOnlyCreatedByTheirSchedule()
    {
        var routes = new[] { "pw_ar_sc_eshanci", "pw_ar_sc_eshancm", "pw_sc_hclibrary" };
        var placed = routes.SelectMany(area => ReadList($"Module/git/{area}.git.json", "Creature List"))
            .Select(creature => Value(creature, "Tag").GetString())
            .ToArray();
        foreach (var resref in new[] { "hc_pupil_neris", "hc_pupil_davin" })
        {
            using var blueprint = Read($"Module/utc/{resref}.utc.json");
            Value(blueprint.RootElement, "Tag").GetString().Should().Be(resref);
            Value(blueprint.RootElement, "TemplateResRef").GetString().Should().Be(resref);
            Value(blueprint.RootElement, "Plot").GetInt32().Should().Be(1);
            Value(blueprint.RootElement, "IsImmortal").GetInt32().Should().Be(1);
            placed.Should().NotContain(resref);
        }
    }

    private static JsonElement[] ReadList(string path, string field)
    {
        using var document = Read(path);
        return Value(document.RootElement, field).EnumerateArray().Select(value => value.Clone()).ToArray();
    }

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;

        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path), Encoding.Latin1));
    }

    private static JsonElement Value(JsonElement element, string field) => element.GetProperty(field).GetProperty("value");
}
