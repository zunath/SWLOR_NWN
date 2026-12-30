using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The garden plot window as checked in the client: its fertilizer picker opens, so a planting can use fertilizer.
/// </summary>
public class GardenPlotWindowLayoutTests
{
    [Test]
    public void FertilizerPickerOpens_WithItsExplanationOnTheCaption()
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        var definition = new GardenPlotDefinition();
        var window = definition.BuildWindow();
        var widgets = Walk(Partials(definition)[GardenPlotViewModel.MainContentPartial]).ToList();

        window.LayoutFindings.Should().BeEmpty();
        var picker = widgets.OfType<GuiComboBox<GardenPlotViewModel>>()
            .Single(x => Read<string>(x, "SelectedIndexBindName") == nameof(GardenPlotViewModel.SelectedFertilizerIndex));
        Read<string>(picker, "Tooltip").Should().BeNullOrEmpty(
            "a combo box with a tooltip shows the tooltip on the click and never opens its list (layout rule R9), so no fertilizer could be picked");
        widgets.OfType<GuiLabel<GardenPlotViewModel>>()
            .Should().Contain(x => Read<string>(x, "Text") == "Fertilizer:" && Read<string>(x, "Tooltip") == GardenPlotDefinition.FertilizerTooltip);
    }

    private static IReadOnlyDictionary<string, IGuiWidget> Partials(IGuiWindowDefinition definition)
    {
        // Validation-only windows omit serialized partials: read the widget tree the builder validated.
        var builder = definition.GetType().GetField("_builder", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(definition)!;
        var authored = builder.GetType().GetField("_activeWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(builder)!;
        return (IReadOnlyDictionary<string, IGuiWidget>)authored.GetType().GetProperty("PartialViews")!.GetValue(authored)!;
    }

    private static IEnumerable<IGuiWidget> Walk(IGuiWidget widget) =>
        new[] { widget }.Concat(widget.Elements.SelectMany(Walk));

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
