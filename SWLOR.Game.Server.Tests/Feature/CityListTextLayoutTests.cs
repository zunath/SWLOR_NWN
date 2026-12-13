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
/// Guards that the city windows' lists never cut a long entry off. A list gives every row the same height, so a text cell
/// that does not scroll hid the end of a long Gazette entry. The tests read the widget tree the builder validated; they do not
/// run the client's layout solver.
/// </summary>
public class CityListTextLayoutTests
{
    private static IEnumerable<TestCaseData> ListsWithFreeText()
    {
        TestCaseData List<TDefinition>(string partial, string bindName) where TDefinition : IGuiWindowDefinition, new() =>
            new TestCaseData(typeof(TDefinition), partial, bindName).SetName($"{typeof(TDefinition).Name}_{bindName}");

        yield return List<CityGazetteDefinition>(CityGazetteViewModel.MainContentPartial, nameof(CityGazetteViewModel.RowTexts));
        yield return List<CityGazetteDefinition>(CityGazetteViewModel.MainContentPartial, nameof(CityGazetteViewModel.RowOfficials));
        yield return List<ManageCityDefinition>(ManageCityViewModel.EdictsTabPartial, nameof(ManageCityViewModel.HeldEdictTexts));
        yield return List<ManageCityDefinition>(ManageCityViewModel.TreasuryTabPartial, nameof(ManageCityViewModel.TreasuryHistoryTexts));
        yield return List<CityAffairsDefinition>(CityAffairsViewModel.SituationsTabPartial, nameof(CityAffairsViewModel.ChoiceInfos));
    }

    [TestCaseSource(nameof(ListsWithFreeText))]
    public void ALongEntryScrollsInsideItsRow_InsteadOfBeingCutOff(Type definitionType, string partial, string bindName)
    {
        var text = Walk(Authored(definitionType)[partial]).Single(widget => TextBindName(widget) == bindName);

        text.GetType().GetGenericTypeDefinition().Should().Be(typeof(GuiText<>), "a label cuts a long entry off at one line");
        ReadProperty<NuiScrollbars>(text, "Scrollbars").Should().NotBe(NuiScrollbars.None, $"{bindName} can be longer than its row");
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
