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

    [Test]
    public void NoWindowOpensWithItsCloseButtonOverAProtectedButton()
    {
        // Default window positions only, measured in the client: the toolbar's padding before its first button, and
        // where a window's close button ends and starts from the window's right edge.
        const float toolbarPadding = 14f;
        const float closeButtonRight = 9f;
        const float closeButtonLeft = 25f;
        var protectedRight = DMToolbarViewModel.ToolbarX + toolbarPadding + ProtectedButtons.Length * DMToolbarViewModel.ButtonSlotWidth;
        // These two open below the toolbar for DMs, which DMToolbarEngineTests covers.
        var movedForDMs = new[] { nameof(DiceDefinition), nameof(EmotesDefinition) };

        using var validationBuild = GuiLayoutValidator.BeginValidationOnlyBuild();
        var definitions = typeof(DMToolbarDefinition).Assembly.GetTypes()
            .Where(type => typeof(IGuiWindowDefinition).IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false })
            .Select(type => (IGuiWindowDefinition)Activator.CreateInstance(type)!)
            .ToList();
        definitions.Should().HaveCountGreaterThan(50);

        var covering = definitions
            .Select(definition => (Definition: definition, definition.BuildWindow().InitialGeometry))
            .Where(window => IsClosable(ActiveWindow(window.Definition)) &&
                             window.InitialGeometry.Y <= DMToolbarViewModel.ToolbarY + DMToolbarViewModel.ToolbarHeight &&
                             window.InitialGeometry.X + window.InitialGeometry.Width - closeButtonRight > DMToolbarViewModel.ToolbarX &&
                             window.InitialGeometry.X + window.InitialGeometry.Width - closeButtonLeft < protectedRight)
            .Select(window => window.Definition.GetType().Name);

        covering.Should().BeEquivalentTo(movedForDMs);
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

    private static bool IsClosable(object window)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        return (bool)window.GetType().GetProperty("IsClosable", flags)!.GetValue(window)! ||
               (bool)window.GetType().GetProperty("IsClosableBound", flags)!.GetValue(window)!;
    }
}
