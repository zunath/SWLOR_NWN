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
/// Guards that the city windows' lists never hide part of an entry. A list gives every row the same height, and in the client
/// a text inside a list row cannot scroll (its arrows and the mouse wheel do nothing), so a long Gazette entry is read in full
/// in a scrolling box below the list. The tests read the widget tree the builder validated; they do not run the client's
/// layout solver.
/// </summary>
public class CityListTextLayoutTests
{
    private static IEnumerable<TestCaseData> CityPartials()
    {
        TestCaseData Partial<TDefinition>(string partial) where TDefinition : IGuiWindowDefinition, new() =>
            new TestCaseData(typeof(TDefinition), partial).SetName($"{typeof(TDefinition).Name}_{partial}");

        yield return Partial<CityGazetteDefinition>(CityGazetteViewModel.MainContentPartial);
        yield return Partial<ManageCityDefinition>(ManageCityViewModel.EdictsTabPartial);
        yield return Partial<ManageCityDefinition>(ManageCityViewModel.TreasuryTabPartial);
        yield return Partial<CityAffairsDefinition>(CityAffairsViewModel.SituationsTabPartial);
    }

    [TestCaseSource(nameof(CityPartials))]
    public void NoTextInAListRowHasScrollArrows(Type definitionType, string partial)
    {
        // The arrows show even when the text fits, and do nothing in a list row.
        Walk(Authored(definitionType)[partial]).Where(IsList).SelectMany(Walk).Where(IsText)
            .Should().OnlyContain(text => ReadProperty<NuiScrollbars>(text, "Scrollbars") == NuiScrollbars.None);
    }

    [Test]
    public void PickingAGazetteEntryShowsItInFullInABoxThatScrolls()
    {
        var main = Walk(Authored(typeof(CityGazetteDefinition))[CityGazetteViewModel.MainContentPartial]).ToArray();
        var list = main.Single(IsList);
        var picker = Walk(list).Single(widget => IsToggleButton(widget) && ReadProperty<string>(widget, "TextBindName") == nameof(CityGazetteViewModel.RowDates));
        var reader = main.Single(widget => TextBindName(widget) == nameof(CityGazetteViewModel.SelectedEntryText));

        ((GuiWidget<CityGazetteViewModel, GuiToggleButton<CityGazetteViewModel>>)picker).Events["click"].Method.Name
            .Should().Be(nameof(CityGazetteViewModel.SelectEntry));
        Walk(list).Should().NotContain(reader, "a text in a list row cannot scroll");
        ReadProperty<NuiScrollbars>(reader, "Scrollbars").Should().Be(NuiScrollbars.Y);
        // A text with no height takes all the free height and leaves the list none.
        reader.DeclaredHeight.Should().BeGreaterThan(0f);
        list.DeclaredHeight.Should().Be(0f, "the list grows with the window");
    }

    [Test]
    public void TheGazetteOpensAtTheSizeItKeepsAsItsMinimum()
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        var geometry = new CityGazetteDefinition().BuildWindow().InitialGeometry;

        // Below its default size the reading box leaves the list no rows.
        geometry.Width.Should().Be(CityGazetteDefinition.MinimumWindowWidth);
        geometry.Height.Should().Be(CityGazetteDefinition.MinimumWindowHeight);
    }

    [Test]
    public void TheGazettePanelHasNoFixedWidth_SoAWiderWindowWrapsEntriesOntoFewerLines()
    {
        var main = Authored(typeof(CityGazetteDefinition))[CityGazetteViewModel.MainContentPartial];
        var panel = main.Elements.SelectMany(Walk).First(IsGroup);

        ReadProperty<float>(panel, "Width").Should().Be(0f);
    }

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

    private static bool IsList(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiList<>);

    private static bool IsText(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiText<>);

    private static bool IsToggleButton(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiToggleButton<>);

    private static bool IsGroup(IGuiWidget widget) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiGroup<>);

    private static string TextBindName(IGuiWidget widget) =>
        widget.GetType().IsGenericType &&
        (widget.GetType().GetGenericTypeDefinition() == typeof(GuiText<>) || widget.GetType().GetGenericTypeDefinition() == typeof(GuiLabel<>))
            ? ReadProperty<string>(widget, "TextBindName")
            : null;

    private static IEnumerable<IGuiWidget> Walk(IGuiWidget widget) =>
        new[] { widget }.Concat(widget.Elements.SelectMany(Walk));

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
