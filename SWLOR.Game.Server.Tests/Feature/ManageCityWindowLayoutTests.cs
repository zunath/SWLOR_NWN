using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Guards that the Manage City and City Affairs tabs fill their window and grow and shrink with it. A fixed-width tab panel
/// left the content in a small block of an enlarged window, with the City tab's right column behind a sideways scrollbar.
/// The tests read the widget tree the builder validated; they do not run the client's layout solver.
/// </summary>
public class ManageCityWindowLayoutTests
{
    private static IEnumerable<TestCaseData> Tabs()
    {
        TestCaseData Tab<TDefinition>(string partial) where TDefinition : IGuiWindowDefinition, new() =>
            new TestCaseData(typeof(TDefinition), partial).SetName($"{typeof(TDefinition).Name}_{partial}");

        yield return Tab<ManageCityDefinition>(ManageCityViewModel.CityTabPartial);
        yield return Tab<ManageCityDefinition>(ManageCityViewModel.EdictsTabPartial);
        yield return Tab<ManageCityDefinition>(ManageCityViewModel.SuccessionTabPartial);
        yield return Tab<ManageCityDefinition>(ManageCityViewModel.TreasuryTabPartial);
        yield return Tab<CityAffairsDefinition>(CityAffairsViewModel.SituationsTabPartial);
        yield return Tab<CityAffairsDefinition>(CityAffairsViewModel.OfficersTabPartial);
        yield return Tab<CityAffairsDefinition>(CityAffairsViewModel.StoryTabPartial);
        yield return Tab<CityAffairsDefinition>(CityAffairsViewModel.BountiesTabPartial);
    }

    [TestCaseSource(nameof(Tabs))]
    public void TheTabPanelHasNoFixedWidth_SoItFillsTheWindow(Type definitionType, string partial)
    {
        var panel = Panel(Authored(definitionType)[partial]);

        ReadProperty<bool>(panel, "ShowBorder").Should().BeFalse();
        ReadProperty<float>(panel, "Width").Should().Be(0f, $"{partial}: a fixed-width panel stays a small block however wide the window is made");
    }

    [Test]
    public void TheCityTabsTwoColumnsShareTheWindowsWidth()
    {
        var city = Authored(typeof(ManageCityDefinition))[ManageCityViewModel.CityTabPartial];

        // A fixed width in either column pushes the other one behind a sideways scrollbar in the default window.
        Walk(city).Where(widget => DeclaredWidth(widget) > 0f).Should().BeEmpty();
    }

    [TestCaseSource(nameof(Tabs))]
    public void NoBorderlessTextHasScrollArrows(Type definitionType, string partial)
    {
        // A text's scroll arrows show even when its text fits, and in a list row they do nothing. A text is tall enough for
        // its lines at the default width, which the window keeps as a minimum.
        // The one exception is a situation's own text, a box meant to scroll down through a long story.
        Walk(Authored(definitionType)[partial])
            .Where(widget => IsText(widget) && !ReadProperty<bool>(widget, "ShowBorder")
                             && ReadProperty<string>(widget, "TextBindName") != "SelectedText")
            .Should().OnlyContain(text => ReadProperty<NuiScrollbars>(text, "Scrollbars") == NuiScrollbars.None);
    }

    [TestCaseSource(nameof(Tabs))]
    public void EveryBoxOfPlayerTextScrolls(Type definitionType, string partial)
    {
        // A bordered text holds what a player wrote, which can run to many lines; it keeps its scrollbars.
        Walk(Authored(definitionType)[partial])
            .Where(widget => IsText(widget) && ReadProperty<bool>(widget, "ShowBorder"))
            .Should().OnlyContain(text => ReadProperty<NuiScrollbars>(text, "Scrollbars") != NuiScrollbars.None);
    }

    [TestCaseSource(nameof(Tabs))]
    public void TheTabPanelScrollsOnlyDown_SoTallContentStillFillsTheWidth(Type definitionType, string partial)
    {
        // A panel that may also scroll sideways lays out content taller than the window at its narrowest width.
        ReadProperty<NuiScrollbars>(Panel(Authored(definitionType)[partial]), "Scrollbars")
            .Should().BeOneOf(NuiScrollbars.Y, NuiScrollbars.None);
    }

    // Labels whose bound value stays short: a level, a sum, a date, a name or a title.
    private static readonly string[] ShortLabelBindings =
    [
        "CityLevel", "Treasury", "TreasuryHistoryTimes", "TreasuryHistoryAmounts", "CitizenCreditsOwed",
        "SelectedTitle", "OfficerTitles", "OfficerDates",
    ];

    [TestCaseSource(nameof(Tabs))]
    public void EveryStatusLineWraps_SoANarrowWindowDoesNotCutItOff(Type definitionType, string partial)
    {
        // A label never wraps, so a sentence in one is cut off once the window is narrower than it.
        var labels = Walk(Authored(definitionType)[partial]).Where(IsLabel).ToArray();

        labels.Select(label => ReadProperty<string>(label, "TextBindName"))
            .Where(name => !string.IsNullOrEmpty(name))
            .Should().BeSubsetOf(ShortLabelBindings);
        labels.Select(label => ReadProperty<string>(label, "Text") ?? string.Empty)
            .Should().OnlyContain(text => text.Length <= 40);
    }

    [TestCaseSource(nameof(Tabs))]
    public void EveryRowHasSomethingThatStretches_SoNoRowHoldsThePanelNarrow(Type definitionType, string partial)
    {
        // A scrolling panel gives its content no width to fill. A button or combo box without a width keeps its natural width, so a row
        // of only buttons (or of fixed-width widgets) holds the whole tab to that row's width however wide the window is; a
        // spacer, or a text, label, field or list without a width, lets the row stretch (verified in the client 2026-12).
        var rows = Walk(Authored(definitionType)[partial])
            .Where(widget => IsGeneric(widget, typeof(GuiRow<>)) && widget.Elements.Any())
            .ToArray();

        rows.Where(row => !row.Elements.Any(Stretches))
            .Select(row => string.Join(", ", row.Elements.Select(Describe)))
            .Should().Equal(Array.Empty<string>());
    }

    private static bool Stretches(IGuiWidget widget) =>
        IsGeneric(widget, typeof(GuiSpacer<>)) ||
        (DeclaredWidth(widget) <= 0f && !IsGeneric(widget, typeof(GuiButton<>)) && !IsGeneric(widget, typeof(GuiToggleButton<>)) &&
         !IsGeneric(widget, typeof(GuiComboBox<>)));

    private static string Describe(IGuiWidget widget) =>
        $"{widget.GetType().Name.Split('`')[0]}({FindProperty(widget, "Text")?.GetValue(widget) ?? FindProperty(widget, "TextBindName")?.GetValue(widget)})";

    private static bool IsGeneric(IGuiWidget widget, Type definition) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == definition;

    [Test]
    public void BothWindowsOpenAtTheWidthTheyKeepAsTheirMinimum()
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();

        // The tabs' labels and fixed-height texts are sized for the default width, which the view models keep as a minimum.
        new ManageCityDefinition().BuildWindow().InitialGeometry.Width.Should().Be(ManageCityDefinition.WindowWidth);
        new CityAffairsDefinition().BuildWindow().InitialGeometry.Width.Should().Be(CityAffairsDefinition.WindowWidth);
        MinigameWindowWidth.Widened(new GuiRectangle(10f, 20f, 560f, 400f), ManageCityDefinition.WindowWidth)!.Width
            .Should().Be(ManageCityDefinition.WindowWidth);
    }

    [Test]
    public void TheCitizenListHasAHeightOfItsOwn()
    {
        var city = Authored(typeof(ManageCityDefinition))[ManageCityViewModel.CityTabPartial];

        Walk(city).Single(IsList).DeclaredHeight.Should().BeGreaterThan(0f, "a list with no height collapses to a sliver in a panel with no width");
    }

    [Test]
    public void EveryOfficersHeadingHasAWidth()
    {
        var officers = Authored(typeof(CityAffairsDefinition))[CityAffairsViewModel.OfficersTabPartial];
        var headings = Walk(officers)
            .Where(widget => IsLabel(widget) && ReadProperty<string>(widget, "Text") is "Officer" or "Title" or "Appointed")
            .ToArray();

        // An unsized first label takes the whole row and cuts the headings after it down to nothing.
        headings.Should().HaveCount(3);
        headings.Should().OnlyContain(label => DeclaredWidth(label) > 0f);
    }

    [Test]
    public void TheTreasuryListTakesTheHeightBelowItsHeader()
    {
        var treasury = Authored(typeof(ManageCityDefinition))[ManageCityViewModel.TreasuryTabPartial];
        var panel = Panel(treasury);
        var list = Walk(treasury).Single(IsList);

        // The list scrolls itself, so the panel does not; a list with no height then fills what is left of the window.
        ReadProperty<NuiScrollbars>(panel, "Scrollbars").Should().Be(NuiScrollbars.None);
        list.DeclaredHeight.Should().Be(0f, "a fixed height leaves the history short in an enlarged window");
    }

    // The partial's own root group is borderless and unscrolled; the panel is the first group inside it.
    private static IGuiWidget Panel(IGuiWidget partial) => partial.Elements.SelectMany(Walk).First(IsGroup);

    private static IReadOnlyDictionary<string, IGuiWidget> Authored(Type definitionType)
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        var definition = Activator.CreateInstance(definitionType)!;
        var window = ((IGuiWindowDefinition)definition).BuildWindow();
        window.LayoutFindings.Should().BeEmpty();

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var builder = definitionType.GetField("_builder", flags)!.GetValue(definition)!;
        var authoredWindow = builder.GetType().GetField("_activeWindow", flags)!.GetValue(builder)!;
        return (IReadOnlyDictionary<string, IGuiWidget>)authoredWindow.GetType().GetProperty("PartialViews")!.GetValue(authoredWindow)!;
    }

    private static bool IsGroup(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiGroup<>);

    private static bool IsList(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiList<>);

    private static bool IsText(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiText<>);

    private static bool IsLabel(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiLabel<>);

    private static IEnumerable<IGuiWidget> Walk(IGuiWidget widget) =>
        new[] { widget }.Concat(widget.Elements.SelectMany(Walk));

    // List templates and cells carry no width of their own.
    private static float DeclaredWidth(IGuiWidget widget) =>
        FindProperty(widget, "Width") is { } property ? (float)property.GetValue(widget)! : 0f;

    private static PropertyInfo? FindProperty(object target, string name)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var property = type.GetProperty(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (property != null)
                return property;
        }

        return null;
    }

    private static T ReadProperty<T>(object target, string name)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var property = type.GetProperty(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (property != null)
                return (T)property.GetValue(target)!;
        }

        throw new InvalidOperationException($"Missing widget metadata {target.GetType().Name}.{name}");
    }
}
