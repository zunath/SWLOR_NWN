using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The city and holdings pickers as checked in the client: each one opens its list, so players can pick a bounty target,
/// a citizen to appoint, a planet, an Acting Mayor and term, an interim mayor, a ship, and a droid. A combo box with a
/// tooltip shows the tooltip on the click and never opens (layout rule R9), so each explanation sits on the caption.
/// </summary>
public class CityPickerLayoutTests
{
    private static IEnumerable<TestCaseData> Pickers()
    {
        yield return Picker<CityAffairsDefinition>(nameof(CityAffairsViewModel.SelectedTargetIndex), "Target", CityAffairsDefinition.BountyTargetTooltip);
        yield return Picker<CityAffairsDefinition>(nameof(CityAffairsViewModel.SelectedCitizenIndex), "Citizen", CityAffairsDefinition.AppointCitizenTooltip);
        yield return Picker<DMCitiesDefinition>(nameof(DMCitiesViewModel.SelectedPlanetIndex), "Planet", DMCitiesDefinition.PlanetFilterTooltip);
        yield return Picker<ManageCityDefinition>(nameof(ManageCityViewModel.SelectedActingCandidateIndex), "Acting Mayor", ManageCityDefinition.ActingCandidateTooltip);
        yield return Picker<ManageCityDefinition>(nameof(ManageCityViewModel.SelectedActingTermIndex), "Term", ManageCityDefinition.ActingTermTooltip);
        yield return Picker<ManageCityDefinition>(nameof(ManageCityViewModel.SelectedInterimHolderIndex), "Interim Mayor", ManageCityDefinition.InterimHolderTooltip);
        yield return Picker<PlanetaryHoldingsDefinition>(nameof(PlanetaryHoldingsViewModel.SelectedShipIndex), "Ship", PlanetaryHoldingsDefinition.ShipPickerTooltip);
        yield return Picker<PlanetaryHoldingsDefinition>(nameof(PlanetaryHoldingsViewModel.SelectedDroidIndex), "Droid", PlanetaryHoldingsDefinition.DroidPickerTooltip);
    }

    private static IEnumerable<TestCaseData> Windows()
    {
        yield return new TestCaseData(typeof(CityAffairsDefinition)).SetName("NoComboHasATooltip(CityAffairs)");
        yield return new TestCaseData(typeof(DMCitiesDefinition)).SetName("NoComboHasATooltip(DMCities)");
        yield return new TestCaseData(typeof(ManageCityDefinition)).SetName("NoComboHasATooltip(ManageCity)");
        yield return new TestCaseData(typeof(PlanetaryHoldingsDefinition)).SetName("NoComboHasATooltip(PlanetaryHoldings)");
    }

    [TestCaseSource(nameof(Pickers))]
    public void PickerOpens_WithItsExplanationOnTheCaption(Type definitionType, string selectedIndex, string caption, string explanation)
    {
        var (findings, widgets) = Build(definitionType);

        findings.Should().BeEmpty();
        var row = widgets.Single(x => x.Elements.Any(child => IsCombo(child) && Read<string>(child, "SelectedIndexBindName") == selectedIndex));
        var children = row.Elements.ToList();
        var picker = children.Single(x => IsCombo(x) && Read<string>(x, "SelectedIndexBindName") == selectedIndex);
        Read<string>(picker, "Tooltip").Should().BeNullOrEmpty(
            "a combo box with a tooltip shows the tooltip on the click and never opens its list (layout rule R9)");

        // The caption is the label just before the picker in its row.
        var label = children[children.IndexOf(picker) - 1];
        IsLabel(label).Should().BeTrue();
        Read<string>(label, "Text").Should().Be(caption);
        Read<string>(label, "Tooltip").Should().Be(explanation);
    }

    [TestCaseSource(nameof(Pickers))]
    public void PickerRowFitsTheWindow(Type definitionType, string selectedIndex, string caption, string explanation)
    {
        // A caption takes width from its row: every widget in a picker row declares a width (a spacer stretches), and together
        // they fit the window's panel beside its scroll bar, so a second picker in the row is not cut off at the window's edge.
        var (_, widgets, windowWidth) = BuildWithWidth(definitionType);
        var row = widgets.Single(x => x.Elements.Any(child => IsCombo(child) && Read<string>(child, "SelectedIndexBindName") == selectedIndex));
        var sized = row.Elements.Where(x => !IsGeneric(x, typeof(GuiSpacer<>))).ToList();

        sized.Should().OnlyContain(x => Read<float>(x, "Width") > 0f);
        var rowWidth = sized.Sum(x => Read<float>(x, "Width")) + RowSpacing * (sized.Count - 1);
        rowWidth.Should().BeLessThanOrEqualTo(WindowWidthPanel.For(windowWidth) - ScrollBarWidth);
    }

    [TestCaseSource(nameof(Windows))]
    public void NoComboHasATooltip(Type definitionType)
    {
        var (_, widgets) = Build(definitionType);

        widgets.Where(IsCombo).Should().NotBeEmpty()
            .And.OnlyContain(x => string.IsNullOrEmpty(Read<string>(x, "Tooltip")),
                "a combo box with a tooltip never opens its list (layout rule R9)");
    }

    private static TestCaseData Picker<TDefinition>(string selectedIndex, string caption, string explanation)
        where TDefinition : IGuiWindowDefinition =>
        new TestCaseData(typeof(TDefinition), selectedIndex, caption, explanation)
            .SetName($"PickerOpens_WithItsExplanationOnTheCaption({typeof(TDefinition).Name.Replace("Definition", "")}.{caption})");

    // The gap the client leaves between widgets in a row, and the scroll bar beside a scrolling panel (measured in the client).
    private const float RowSpacing = 8f;
    private const float ScrollBarWidth = 24f;

    private static (IReadOnlyList<string> Findings, List<IGuiWidget> Widgets) Build(Type definitionType)
    {
        var (findings, widgets, _) = BuildWithWidth(definitionType);
        return (findings, widgets);
    }

    private static (IReadOnlyList<string> Findings, List<IGuiWidget> Widgets, float WindowWidth) BuildWithWidth(Type definitionType)
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        var definition = (IGuiWindowDefinition)Activator.CreateInstance(definitionType)!;
        var window = definition.BuildWindow();

        // Validation-only windows omit serialized partials: read the widget tree the builder validated.
        var builder = definitionType.GetField("_builder", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(definition)!;
        var authored = builder.GetType().GetField("_activeWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(builder)!;
        var roots = ((IEnumerable<IGuiWidget>)authored.GetType().GetProperty("Elements")!.GetValue(authored)!)
            .Concat(((IReadOnlyDictionary<string, IGuiWidget>)authored.GetType().GetProperty("PartialViews")!.GetValue(authored)!).Values);

        return (window.LayoutFindings, roots.SelectMany(Walk).ToList(), window.InitialGeometry.Width);
    }

    private static IEnumerable<IGuiWidget> Walk(IGuiWidget widget) =>
        new[] { widget }.Concat(widget.Elements.SelectMany(Walk));

    private static bool IsCombo(IGuiWidget widget) => IsGeneric(widget, typeof(GuiComboBox<>));

    private static bool IsLabel(IGuiWidget widget) => IsGeneric(widget, typeof(GuiLabel<>));

    private static bool IsGeneric(IGuiWidget widget, Type definition) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == definition;

    private static T Read<T>(object target, string name)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var property = type.GetProperty(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (property != null)
                return (T)property.GetValue(target)!;
        }

        return default!;
    }
}
