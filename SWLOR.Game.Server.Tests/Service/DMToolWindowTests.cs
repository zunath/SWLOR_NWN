using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Service;

public class DMToolWindowTests
{
    [Test]
    public void SearchTerms_SplitOnWhitespaceAndDropBlanks()
    {
        DMSearchText.GetTerms("  rancor   den\tkeeper ").Should().Equal("rancor", "den", "keeper");
        DMSearchText.GetTerms(null).Should().BeEmpty();
        DMSearchText.GetTerms("   ").Should().BeEmpty();
    }

    [Test]
    public void SearchMatch_RequiresEveryTermInSomeField()
    {
        var terms = DMSearchText.GetTerms("rancor DEN");

        DMSearchText.Matches(terms, "Rancor", "pw_rancor_den").Should().BeTrue();
        DMSearchText.Matches(terms, "Rancor", "rancor_pit").Should().BeFalse();
    }

    [Test]
    public void SearchMatch_IsCaseInsensitiveSubstringAndIgnoresMissingFields()
    {
        var terms = DMSearchText.GetTerms("qrm");

        DMSearchText.Matches(terms, null, string.Empty, "AQRMX6GM").Should().BeTrue();
        DMSearchText.Matches(terms, null, string.Empty).Should().BeFalse();
    }

    [Test]
    public void SearchMatch_WithNoTermsMatchesEverything()
    {
        DMSearchText.Matches(DMSearchText.GetTerms(string.Empty), "anything").Should().BeTrue();
        DMSearchText.Matches(DMSearchText.GetTerms(string.Empty)).Should().BeTrue();
    }

    [Test]
    public void WordStartMatch_EveryWordStartsAWordInSomeField()
    {
        DMSearchText.MatchesWordStarts("qorinacc Qorin", "Qorin Zyndari", "qorinaccount").Should().BeTrue();
        DMSearchText.MatchesWordStarts("zyn wea", "Qorin Zyndari", "A weathered Zabrak").Should().BeTrue();
        DMSearchText.MatchesWordStarts("zyn nomatch", "Qorin Zyndari", "A weathered Zabrak").Should().BeFalse();
    }

    [Test]
    public void WordStartMatch_FollowsTheIndexRules()
    {
        DMSearchText.MatchesWordStarts("ynd", "Qorin Zyndari").Should().BeFalse("the index only matches word starts");
        DMSearchText.MatchesWordStarts("lek", "A lanky Twi'lek").Should().BeFalse("an apostrophe does not split a stored word");
        DMSearchText.MatchesWordStarts("a", "Abby").Should().BeFalse("one-letter words must match whole words");
        DMSearchText.MatchesWordStarts("a", "A lanky Twi'lek").Should().BeTrue();
    }

    [Test]
    public void ListText_ShortensOnlyWhatDoesNotFit()
    {
        DMListText.Fit("A wiry Zabrak pilot", 19).Should().Be("A wiry Zabrak pilot");
        DMListText.Fit("A broad-shouldered Human", 19).Should().Be("A broad-shoulder...");
        DMListText.Fit("A soft-spoken Mirialan", 19).Should().Be("A soft-spoken Mi...");
        DMListText.Fit("A long-haired Wookiee", 17).Should().Be("A long-haired...");
        DMListText.Fit(null, 19).Should().BeEmpty();
    }

    [Test]
    public void DisguiseText_NamesTheWornDisguiseAndWhenItWasPutOn()
    {
        DMDisguiseText.Describe(null).Should().Be("None");
        DMDisguiseText.Describe(new PlayerDisguise
        {
            PrivateName = "Dock worker",
            DateLastActivated = new DateTime(2026, 10, 15, 14, 5, 59, DateTimeKind.Utc)
        }).Should().Be("Dock worker (since 2026-10-15 14:05 UTC)");
        DMDisguiseText.Describe(new PlayerDisguise { PrivateName = "Dock worker" }).Should().Be("Dock worker");
    }

    [Test]
    public void DMWindows_StayOpenAcrossAreaChanges()
    {
        using var validationBuild = GuiLayoutValidator.BeginValidationOnlyBuild();

        new DMToolbarDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeTrue();
        new DMChooserDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeTrue();
        new DMCreatorDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeTrue();
        new DMPlayerSearchDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeTrue();
        new DMAdminToolsDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeTrue();
        new CreatureManagerDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeTrue();
    }

    [Test]
    public void OtherWindows_StillCloseOnAreaChange()
    {
        using var validationBuild = GuiLayoutValidator.BeginValidationOnlyBuild();

        new KeyItemsDefinition().BuildWindow().KeepsOpenOnAreaChange.Should().BeFalse();
    }

    // A stray click on these buttons shows the DM to players, or closes a window without its cleanup.
    private static readonly string[] ProtectedButtons =
    {
        nameof(DMToolbarViewModel.OnClickToggleAppear),
        nameof(DMToolbarViewModel.OnClickPlaceableTools),
        nameof(DMToolbarViewModel.OnClickAreaNotes)
    };

    [Test]
    public void ProtectedButtonsComeFirstOnTheToolbar()
    {
        using var validationBuild = GuiLayoutValidator.BeginValidationOnlyBuild();
        var definition = new DMToolbarDefinition();
        definition.BuildWindow();

        var window = (GuiWindow<DMToolbarViewModel>)ActiveWindow(definition);
        var handlers = Descendants(window.PartialViews["%%WINDOW_MAIN%%"].Elements)
            .OfType<GuiButton<DMToolbarViewModel>>()
            .Take(ProtectedButtons.Length)
            .Select(button => button.Events["click"].Method.Name);

        handlers.Should().Equal(ProtectedButtons);
    }

    // Measured in the client at 100% UI scale: the toolbar's padding before its first button, how far down its buttons
    // reach, and where a window's [X] sits from the window's right and top edges.
    private const float ToolbarPadding = 14f;
    private const float ButtonsBottom = 25f;
    private const float CloseButtonRight = 9f;
    private const float CloseButtonLeft = 25f;
    private const float CloseButtonTop = 8f;
    private const int ToolbarButtonCount = DMToolbarViewModel.PublicButtonCount + 1;

    [Test]
    public void ProtectedButtonsStayClearEvenWhereWindowsOpenByDefault()
    {
        // The second line of defence: without the placement below the toolbar only these two would reach the first three.
        var covering = ClosableWindows()
            .Where(window => IsCloseButtonOver(window.Geometry, ProtectedButtons.Length, 1f))
            .Select(window => window.Name);

        covering.Should().BeEquivalentTo(nameof(DiceDefinition), nameof(EmotesDefinition));
    }

    // The last column is the scale the client really draws at, which is below the setting on a small screen.
    [TestCase(1280, 720, 100, 1f)]
    [TestCase(1280, 720, 200, 1f)]
    [TestCase(1136, 1020, 200, 1.2f)]
    [TestCase(1920, 1080, 100, 1f)]
    [TestCase(1920, 1080, 150, 1.5f)]
    public void NoWindowOpensForADMWithItsCloseButtonOverTheToolbar(int screenWidth, int screenHeight, int scalePercent, float drawnScale)
    {
        var windows = ClosableWindows();
        windows.Count(window => IsCloseButtonOver(window.Geometry, ToolbarButtonCount, drawnScale))
            .Should().BeGreaterThan(20, "most windows open over the toolbar until they are placed below it");

        foreach (var (name, geometry) in windows)
        {
            var placed = DMToolbarViewModel.PlaceBelowToolbar(geometry, screenHeight, scalePercent);
            var shown = PushOntoScreen(placed, screenWidth, screenHeight, drawnScale);

            IsCloseButtonOver(shown, ToolbarButtonCount, drawnScale).Should().BeFalse($"{name} must not close onto a toolbar button");
            shown.Y.Should().Be(placed.Y, $"{name} must fit the screen below the toolbar");
            placed.Width.Should().Be(geometry.Width);
            placed.Height.Should().BeGreaterThanOrEqualTo(Math.Min(geometry.Height, 680f), $"{name} must not shrink more than it has to");
        }
    }

    [TestCase(SettingsDefinition.MinimumWindowHeight)]
    [TestCase(PerformanceFootworkViewModel.MainWindowHeight)]
    public void AWindowThatKeepsItsOwnHeightStillClearsTheToolbarButtons(float height)
    {
        var placed = DMToolbarViewModel.PlaceBelowToolbar(new GuiRectangle(0f, 0f, 580f, height), 720, 100);
        var shown = PushOntoScreen(new GuiRectangle(placed.X, placed.Y, placed.Width, height), 1280, 720, 1f);

        IsCloseButtonOver(shown, ToolbarButtonCount, 1f).Should().BeFalse();
    }

    [Test]
    public void PlacementKeepsAPlaceTheDMChoseUnlessItCoversTheToolbar()
    {
        var below = new GuiRectangle(300f, 200f, 400f, 300f);
        var beside = new GuiRectangle(900f, 0f, 370f, 300f);
        var over = new GuiRectangle(300f, 10f, 400f, 300f);

        DMToolbarViewModel.PlaceBelowToolbar(below, 720, 100).Should().BeSameAs(below);
        DMToolbarViewModel.PlaceBelowToolbar(beside, 720, 100).Should().BeSameAs(beside);
        DMToolbarViewModel.PlaceBelowToolbar(over, 720, 100).Should().BeEquivalentTo(new GuiRectangle(300f, 37f, 400f, 300f));
        DMToolbarViewModel.PlaceBelowToolbar(over, -1, -1).Should().BeEquivalentTo(new GuiRectangle(300f, 37f, 400f, 300f),
            "the client may not have reported its screen yet");
    }

    // Positions are screen pixels and sizes are UI pixels, for the toolbar and the window alike.
    private static bool IsCloseButtonOver(GuiRectangle window, int buttonCount, float scale)
    {
        var right = window.X + window.Width * scale;
        var buttonsLeft = DMToolbarViewModel.ToolbarX + ToolbarPadding * scale;
        return window.Y + CloseButtonTop * scale < ButtonsBottom * scale &&
               right - CloseButtonRight * scale > buttonsLeft &&
               right - CloseButtonLeft * scale < buttonsLeft + buttonCount * DMToolbarViewModel.ButtonSlotWidth * scale;
    }

    // What the client does with a window that hangs over the right or bottom edge.
    private static GuiRectangle PushOntoScreen(GuiRectangle window, int screenWidth, int screenHeight, float scale) =>
        new(Math.Min(window.X, screenWidth - window.Width * scale),
            Math.Min(window.Y, screenHeight - window.Height * scale),
            window.Width, window.Height);

    private static List<(string Name, GuiRectangle Geometry)> ClosableWindows()
    {
        using var validationBuild = GuiLayoutValidator.BeginValidationOnlyBuild();
        var windows = typeof(DMToolbarDefinition).Assembly.GetTypes()
            .Where(type => typeof(IGuiWindowDefinition).IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false })
            .Select(type => (type.Name, Window: ((IGuiWindowDefinition)Activator.CreateInstance(type)!).BuildWindow()))
            .Where(window => window.Window.HasCloseButton)
            .Select(window => (window.Name, window.Window.InitialGeometry))
            .ToList();
        windows.Should().HaveCountGreaterThan(50);
        return windows;
    }

    private static IEnumerable<IGuiWidget> Descendants(IEnumerable<IGuiWidget> widgets) =>
        widgets.SelectMany(widget => Descendants(widget.Elements).Prepend(widget));

    private static object ActiveWindow(IGuiWindowDefinition definition)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        // Definitions that share a base class keep the builder there.
        var types = new List<Type>();
        for (var type = definition.GetType(); type != null; type = type.BaseType)
            types.Add(type);

        var builder = types.SelectMany(type => type.GetFields(flags | BindingFlags.DeclaredOnly))
            .Single(field => field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(GuiWindowBuilder<>))
            .GetValue(definition)!;
        return builder.GetType().GetField("_activeWindow", flags)!.GetValue(builder)!;
    }
}
