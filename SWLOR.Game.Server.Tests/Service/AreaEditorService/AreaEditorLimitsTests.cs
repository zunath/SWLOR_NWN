using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorLimitsTests
{
    private static List<string> Areas(int count) =>
        Enumerable.Range(1, count).Select(number => $"area-{number}").ToList();

    /// <summary>
    /// Checks the areas loaded when the server starts, those events arrive in and those marked to load
    /// at start, may together be as many as can be loaded at once and no more.
    /// </summary>
    [Test]
    public void FitsAtStartup_AllowsOnlyAsManyAreasAsCanBeLoaded()
    {
        var oneLeft = Areas(AreaEditorLimits.MaxLoadedAreas - 1);
        var full = Areas(AreaEditorLimits.MaxLoadedAreas);

        AreaEditorLimits.FitsAtStartup("new-area", oneLeft).Should().BeTrue();
        AreaEditorLimits.FitsAtStartup("new-area", full).Should().BeFalse();
        AreaEditorLimits.FitsAtStartup("new-area", new List<string>()).Should().BeTrue();
    }

    /// <summary>
    /// Checks an area that already loads at startup is always allowed, and is counted once however
    /// often it is named: an event may arrive in an area that is also marked to load at start.
    /// </summary>
    [Test]
    public void FitsAtStartup_AnAreaAlreadyLoadedAtStartup_IsAllowedAndCountedOnce()
    {
        var full = Areas(AreaEditorLimits.MaxLoadedAreas);
        var oneLeftNamedTwice = Areas(AreaEditorLimits.MaxLoadedAreas - 1);
        oneLeftNamedTwice.AddRange(Areas(AreaEditorLimits.MaxLoadedAreas - 1));

        AreaEditorLimits.FitsAtStartup("area-3", full).Should().BeTrue();
        AreaEditorLimits.FitsAtStartup("new-area", oneLeftNamedTwice).Should().BeTrue();
    }
}
