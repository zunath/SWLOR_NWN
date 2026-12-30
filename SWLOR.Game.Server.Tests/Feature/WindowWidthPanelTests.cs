using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Guards the city windows' tab panels: a scrolling panel gives its content no width to fill, so the view model sends each
/// tab with its panel as wide as the window.
/// </summary>
public class WindowWidthPanelTests
{
    [Test]
    public void TheNamedPanelTakesTheWidth_AndNothingElseChanges()
    {
        const string layout = "{\"type\":\"col\",\"children\":[{\"type\":\"group\",\"id\":\"other\",\"width\":50.0}," +
                              "{\"type\":\"row\",\"children\":[{\"type\":\"group\",\"id\":\"panel\",\"scrollbars\":2}]}]}";

        var result = WindowWidthPanel.WithWidth(layout, "panel", 654f);

        result.Should().Be("{\"type\":\"col\",\"children\":[{\"type\":\"group\",\"id\":\"other\",\"width\":50.0}," +
                           "{\"type\":\"row\",\"children\":[{\"type\":\"group\",\"id\":\"panel\",\"scrollbars\":2,\"width\":654}]}]}");
    }

    [Test]
    public void ALayoutWithoutThePanelComesBackUnchanged()
    {
        const string layout = "{\"type\":\"col\",\"children\":[]}";

        WindowWidthPanel.WithWidth(layout, "panel", 654f).Should().BeSameAs(layout);
    }

    [Test]
    public void ThePanelIsTheWindowLessItsChrome()
    {
        WindowWidthPanel.For(720f).Should().Be(720f - WindowWidthPanel.WindowChrome);
        WindowWidthPanel.For(10f).Should().Be(0f);
    }

    [TestCase(typeof(ManageCityDefinition), ManageCityViewModel.CityTabPartial, ManageCityDefinition.PanelId)]
    [TestCase(typeof(ManageCityDefinition), ManageCityViewModel.EdictsTabPartial, ManageCityDefinition.PanelId)]
    [TestCase(typeof(ManageCityDefinition), ManageCityViewModel.SuccessionTabPartial, ManageCityDefinition.PanelId)]
    [TestCase(typeof(ManageCityDefinition), ManageCityViewModel.TreasuryTabPartial, ManageCityDefinition.PanelId)]
    [TestCase(typeof(CityAffairsDefinition), CityAffairsViewModel.SituationsTabPartial, CityAffairsDefinition.PanelId)]
    [TestCase(typeof(CityAffairsDefinition), CityAffairsViewModel.OfficersTabPartial, CityAffairsDefinition.PanelId)]
    [TestCase(typeof(CityAffairsDefinition), CityAffairsViewModel.StoryTabPartial, CityAffairsDefinition.PanelId)]
    [TestCase(typeof(CityAffairsDefinition), CityAffairsViewModel.BountiesTabPartial, CityAffairsDefinition.PanelId)]
    public void EveryTabsPanelCanBeSizedToTheWindow(Type definitionType, string partial, string panelId)
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        var definition = Activator.CreateInstance(definitionType)!;
        ((IGuiWindowDefinition)definition).BuildWindow();

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var builder = definitionType.GetField("_builder", flags)!.GetValue(definition)!;
        var authoredWindow = builder.GetType().GetField("_activeWindow", flags)!.GetValue(builder)!;
        var partials = (IReadOnlyDictionary<string, IGuiWidget>)authoredWindow.GetType().GetProperty("PartialViews")!.GetValue(authoredWindow)!;

        // The partial's own root group is borderless and unscrolled; the panel is the first group inside it.
        var panel = partials[partial].Elements.SelectMany(Walk).First(widget =>
            widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == typeof(GuiGroup<>));
        panel.Id.Should().Be(panelId);
    }

    private static IEnumerable<IGuiWidget> Walk(IGuiWidget widget) =>
        new[] { widget }.Concat(widget.Elements.SelectMany(Walk));
}
