using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorLimitsTests
{
    private static List<string> Areas(int count) =>
        Enumerable.Range(1, count).Select(number => $"area-{number}").ToList();

    /// <summary>
    /// Checks events may arrive in as many custom areas as can be loaded at once and no more: every one
    /// of them is loaded when the server starts.
    /// </summary>
    [Test]
    public void CanEventArriveIn_AllowsOnlyAsManyAreasAsCanBeLoaded()
    {
        var oneLeft = Areas(AreaEditorLimits.MaxLoadedAreas - 1);
        var full = Areas(AreaEditorLimits.MaxLoadedAreas);

        AreaEditorLimits.CanEventArriveIn("new-area", oneLeft).Should().BeTrue();
        AreaEditorLimits.CanEventArriveIn("new-area", full).Should().BeFalse();
    }

    /// <summary>
    /// Checks an area other events already arrive in is always allowed, however often it is used.
    /// </summary>
    [Test]
    public void CanEventArriveIn_AnAreaAlreadyUsed_IsAllowed()
    {
        var full = Areas(AreaEditorLimits.MaxLoadedAreas);
        var repeated = full.Concat(full).ToList();

        AreaEditorLimits.CanEventArriveIn("area-3", repeated).Should().BeTrue();
        AreaEditorLimits.CanEventArriveIn("new-area", new List<string>()).Should().BeTrue();
    }
}
