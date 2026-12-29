using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Guards the sizes windows open with: a window larger than the player's screen is shrunk so its title bar stays in reach, a window
/// that fits is left alone, and nothing makes a window grow by itself.
/// </summary>
[TestFixture]
public class GuiWindowGeometryTests
{
    [TestCase(0, 0, 0, float.MaxValue, Description = "The client has not reported its screen yet.")]
    [TestCase(1136, 1020, 0, 1020f)]
    [TestCase(1136, 1020, 100, 1020f)]
    [TestCase(1280, 720, 140, 720f, Description = "This client draws at 100% whatever the setting, so 140 proves nothing.")]
    [TestCase(1136, 1020, 50, 2040f)]
    public void AnUnmeasuredScreen_NeverMakesAWindowThatFitsSmaller(int width, int height, int scale, float expected)
    {
        OnScreen(width, height, scale).LargestHeight.Should().Be(expected);
    }

    // Reports recorded from the real client with the UI scale set to 200%.
    [TestCase(1136, 1020, -180f, 1000f, 850f)]
    [TestCase(1600, 1020, -3180f, 3000f, 728f)]
    [TestCase(1920, 1080, -3420f, 3000f, 720f)]
    [TestCase(2560, 1440, -4564f, 3002f, 720f)]
    public void AWindowTheClientPushed_ShowsTheScaleItReallyDrawsAt(int width, int height, float y, float size, float expected)
    {
        var fit = OnScreen(width, height, 200);

        fit.Measure(new GuiRectangle(0f, y, 700f, size)).Should().BeTrue();
        fit.LargestHeight.Should().Be(expected);
    }

    [TestCase(0f, 0f, 650f, 600f)]
    [TestCase(-0.4f, -0.4f, 650f, 600f, Description = "Rounding, not a push.")]
    [TestCase(0f, -500f, 200f, 60f, Description = "A small window cannot be pushed off the screen.")]
    public void AReportThatIsNotAPush_MeasuresNothing(float x, float y, float width, float height)
    {
        var fit = OnScreen(1136, 1020, 200);

        fit.Measure(new GuiRectangle(x, y, width, height)).Should().BeFalse();
        fit.LargestHeight.Should().Be(1020f);
    }

    [Test]
    public void AChangedScreen_IsMeasuredAgain()
    {
        var fit = OnScreen(1136, 1020, 200);
        fit.Measure(new GuiRectangle(0f, -180f, 650f, 1000f));

        fit.SetScreen(1136, 1020, 200);
        fit.LargestHeight.Should().Be(850f);

        fit.SetScreen(1280, 720, 200);
        fit.LargestHeight.Should().Be(720f);
    }

    [Test]
    public void AWindowTheClientPushed_IsFittedAndKeepsThePlaceThePlayerChose()
    {
        var fit = OnScreen(1136, 1020, 200);
        var opened = fit.Fit(new GuiRectangle(300f, 40f, 650f, 1000f));
        opened.Height.Should().Be(1000f, "the real scale is not known yet");
        var pushed = new GuiRectangle(300f, -180f, 650f, 1000f);

        fit.Measure(pushed).Should().BeTrue();
        var shown = fit.Refit(opened, pushed);

        shown.Should().BeEquivalentTo(new GuiRectangle(300f, 0f, 650f, 850f));
        fit.Chosen(shown).Should().BeEquivalentTo(new GuiRectangle(300f, 40f, 650f, 1000f));
    }

    [Test]
    public void TheRedrawNudgeOfAWindowAsTallAsTheScreen_DoesNotShrinkIt()
    {
        var fit = OnScreen(1136, 1020, 100);
        var shown = fit.Fit(new GuiRectangle(0f, 0f, 650f, 1140f));
        var nudge = new GuiRedrawNudge();
        var pushed = nudge.Apply(shown);
        pushed.Y = -1f;

        fit.Measure(pushed).Should().BeTrue();
        nudge.RemoveFrom(pushed);

        fit.Refit(shown, pushed).HasSameBounds(shown).Should().BeTrue();
    }

    [TestCase(0f, 0f, 650f, 600f)]
    [TestCase(487f, 13f, 650f, 1020f)]
    [TestCase(900f, 700f, 650f, 600f, Description = "The client pushes a window that hangs over an edge back by itself.")]
    public void AWindowThatFits_OpensExactlyWhereItWas(float x, float y, float width, float height)
    {
        var window = new GuiRectangle(x, y, width, height);
        var fit = OnScreen(1136, 1020);

        fit.Fit(window).Should().BeSameAs(window);
        fit.Chosen(window).Should().BeSameAs(window);
    }

    [Test]
    public void AWindowTallerThanTheScreen_OpensAtTheTopAndEndsAtTheBottom()
    {
        var shown = OnScreen(1136, 1020).Fit(new GuiRectangle(487f, -120f, 650f, 1140f));

        shown.Should().BeEquivalentTo(new GuiRectangle(487f, 0f, 650f, 1020f));
    }

    [Test]
    public void AWindowWiderThanTheScreen_KeepsItsHeightAndVerticalPlace()
    {
        var shown = OnScreen(800, 600).Fit(new GuiRectangle(30f, 40f, 940f, 500f));

        shown.Should().BeEquivalentTo(new GuiRectangle(0f, 40f, 800f, 500f));
    }

    [Test]
    public void AFittedWindowThePlayerLeftAlone_SavesTheChosenGeometry()
    {
        var chosen = new GuiRectangle(487f, 30f, 650f, 1140f);
        var fit = OnScreen(1136, 1020);
        var shown = fit.Fit(chosen);

        fit.Chosen(shown).Should().BeEquivalentTo(chosen);
        fit.SetScreen(2560, 1440, 100);
        fit.Fit(shown).Should().BeEquivalentTo(chosen, "the larger screen has room for the chosen size again");
        fit.Chosen(chosen).Should().BeSameAs(chosen);
    }

    [Test]
    public void AFittedWindowThePlayerResized_SavesTheNewSizeAndPlace()
    {
        var fit = OnScreen(1136, 1020);
        fit.Fit(new GuiRectangle(487f, 30f, 650f, 1140f));
        var resized = new GuiRectangle(100f, 0f, 700f, 600f);

        fit.Chosen(resized).Should().BeEquivalentTo(resized);
    }

    [Test]
    public void AFittedWindowThePlayerOnlyMovedSideways_KeepsItsChosenHeight()
    {
        var fit = OnScreen(1136, 1020);
        fit.Fit(new GuiRectangle(487f, 30f, 650f, 1140f));

        fit.Chosen(new GuiRectangle(200f, 0f, 650f, 1020f)).Should().BeEquivalentTo(new GuiRectangle(200f, 30f, 650f, 1140f));
    }

    [Test]
    public void TheRedrawNudge_NeverChangesTheWindowsOwnGeometry()
    {
        var geometry = new GuiRectangle(10f, 20f, 650f, 600f);
        var nudge = new GuiRedrawNudge();

        nudge.Apply(geometry).Should().BeEquivalentTo(new GuiRectangle(10f, 20f, 650f, 601f));

        geometry.Height.Should().Be(600f);
    }

    [Test]
    public void AReportOfTheNudgedHeight_IsReadAsTheRealHeight()
    {
        var nudge = new GuiRedrawNudge();
        var geometry = new GuiRectangle(10f, 20f, 650f, 600f);

        // Every report lands between a nudge and its undo, as on a slow connection.
        for (var open = 0; open < 500; open++)
        {
            geometry = nudge.Apply(geometry);
            nudge.RemoveFrom(geometry);
        }

        geometry.Height.Should().Be(600f);
    }

    [Test]
    public void AReportOfThePlayersOwnResize_IsLeftAlone()
    {
        var nudge = new GuiRedrawNudge();
        nudge.Apply(new GuiRectangle(0f, 0f, 650f, 600f));
        var resized = new GuiRectangle(0f, 0f, 650f, 640f);

        nudge.RemoveFrom(resized);
        resized.Height.Should().Be(640f);

        nudge.Reset();
        var reopened = new GuiRectangle(0f, 0f, 650f, 601f);
        nudge.RemoveFrom(reopened);
        reopened.Height.Should().Be(601f);
    }

    [Test]
    public void ChangingAWindowsStartingGeometry_LeavesTheDefaultForOtherPlayers()
    {
        var template = (GuiConstructedWindow)RuntimeHelpers.GetUninitializedObject(typeof(GuiConstructedWindow));
        var authored = new GuiRectangle(0f, 0f, 650f, 600f);
        template.InitialGeometry = authored;
        authored.Height++;

        template.InitialGeometry.Height++;

        template.InitialGeometry.Should().BeEquivalentTo(new GuiRectangle(0f, 0f, 650f, 600f));
    }

    [Test]
    public void EverySaveUsesTheGeometryThePlayerChose()
    {
        var gui = Source("Service", "Gui.cs");

        gui.Should().NotContain("SaveWindowGeometry(playerId, windowType, viewModel.Geometry)")
            .And.NotContain("playerWindow.ViewModel.Geometry);")
            .And.NotContain("= window.ViewModel.Geometry;")
            .And.NotContain("= playerWindow.ViewModel.Geometry;");
    }

    [TestCase("ConversationViewModel.cs", "HeightOnScreen(")]
    [TestCase("CraftMinigameViewModel.cs", "WidthOnScreen(")]
    [TestCase("DMEventsViewModel.cs", "HeightOnScreen(")]
    [TestCase("EventsViewModel.cs", "HeightOnScreen(")]
    [TestCase("PerformanceCueViewModelBase.cs", "HeightOnScreen(")]
    [TestCase("SettingsViewModel.cs", "HeightOnScreen(")]
    public void AWindowWithAMinimumSize_LimitsItToTheScreen(string viewModel, string limit)
    {
        Source("Feature", "GuiDefinition", "ViewModel", viewModel).Should().Contain(limit);
    }

    private static GuiScreenFit OnScreen(int width, int height, int scalePercent = 100)
    {
        var fit = new GuiScreenFit();
        fit.SetScreen(width, height, scalePercent);
        return fit;
    }

    private static string Source(params string[] parts)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        directory.Should().NotBeNull("repository root should be discoverable from the test directory");
        return File.ReadAllText(Path.Combine(new[] { directory!.FullName, "SWLOR.Game.Server" }.Concat(parts).ToArray()));
    }
}
