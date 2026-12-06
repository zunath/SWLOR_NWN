using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorToolStateTests
{
    /// <summary>Checks two Copy clicks in one area make a rectangle from the first corner to the second.</summary>
    [Test]
    public void TakeCopyCorner_SecondClickInTheSameAreaCompletesTheRectangle()
    {
        var state = new AreaEditorToolState();

        state.TakeCopyCorner("area-a", 2, 3, out _, out _).Should().BeFalse("the first click only sets a corner");
        state.TakeCopyCorner("area-a", 5, 1, out var col, out var row).Should().BeTrue();

        (col, row).Should().Be((2, 3));
        state.TakeCopyCorner("area-a", 7, 7, out _, out _).Should().BeFalse("a finished copy leaves no corner behind");
    }

    /// <summary>
    /// Checks a corner set in one area is not used for a click in another: the click starts a new
    /// rectangle there, so tiles are never copied between corners of two different areas.
    /// </summary>
    [Test]
    public void TakeCopyCorner_ClickInAnotherAreaStartsOver()
    {
        var state = new AreaEditorToolState();
        state.TakeCopyCorner("area-a", 2, 3, out _, out _);

        state.TakeCopyCorner("area-b", 6, 6, out _, out _).Should().BeFalse("the corner belongs to the other area");
        state.TakeCopyCorner("area-b", 8, 9, out var col, out var row).Should().BeTrue();

        (col, row).Should().Be((6, 6));
    }
}
