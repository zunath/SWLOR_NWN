using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The space windows checked in the client: the Trade Exchange's ship picker opens, the Ship HUD's Scanner tab shows
/// each signature whole, and the Customs Scan says why an answer is disabled.
/// </summary>
public class SpaceWindowLayoutTests
{
    [Test]
    public void TradeExchange_ShipPickerOpens_WithItsExplanationOnTheCaption()
    {
        var market = Partials(new TradeExchangeDefinition(), out var window)
            .Values.SelectMany(Walk).ToList();

        window.LayoutFindings.Should().BeEmpty();
        // Both tabs carry the ship row.
        var combos = market.OfType<GuiComboBox<TradeExchangeViewModel>>()
            .Where(x => Read<string>(x, "SelectedIndexBindName") == nameof(TradeExchangeViewModel.SelectedShipIndex)).ToList();
        combos.Should().NotBeEmpty().And.OnlyContain(x => string.IsNullOrEmpty(Read<string>(x, "Tooltip")),
            "a combo box with a tooltip shows the tooltip on the click and never opens its list (layout rule R9)");
        market.OfType<GuiLabel<TradeExchangeViewModel>>()
            .Should().Contain(x => Read<string>(x, "Text") == "Ship" && Read<string>(x, "Tooltip") == TradeExchangeDefinition.ShipPickerTooltip);
    }

    [Test]
    public void TradeExchangeFreight_FitsTheWindow_AndDisabledButtonsSayWhy()
    {
        var partials = Partials(new TradeExchangeDefinition(), out _);
        var freight = Walk(partials[TradeExchangeViewModel.FreightTabPartial]).ToList();

        var contracts = freight.OfType<GuiList<TradeExchangeViewModel>>()
            .Single(x => Read<string>(x, "RowCountBindName") == nameof(TradeExchangeViewModel.ContractRoutes) + "_RowCount");
        freight.OfType<GuiRow<TradeExchangeViewModel>>().Single(x => x.Elements.Contains(contracts)).DeclaredHeight
            .Should().Be(0f, "the contract list takes the height left over instead of running past the window's bottom edge");

        var buttons = freight.OfType<GuiButton<TradeExchangeViewModel>>().ToList();
        Read<string>(buttons.Single(x => Read<string>(x, "Text") == "Accept"), "DisabledTooltipBindName")
            .Should().Be(nameof(TradeExchangeViewModel.OfferAcceptRefusals));
        Read<string>(buttons.Single(x => Read<string>(x, "Text") == "Deliver"), "DisabledTooltipBindName")
            .Should().Be(nameof(TradeExchangeViewModel.ContractDeliverRefusals));

        // A hidden notice row still holds its height, so the cargo line itself turns red to say no ship is docked.
        var cargo = freight.OfType<GuiLabel<TradeExchangeViewModel>>()
            .Single(x => Read<string>(x, "TextBindName") == nameof(TradeExchangeViewModel.CargoText));
        Read<string>(cargo, "ColorBindName").Should().Be(nameof(TradeExchangeViewModel.CargoColor));
        freight.OfType<GuiLabel<TradeExchangeViewModel>>()
            .Should().NotContain(x => Read<string>(x, "Text") != null && Read<string>(x, "Text").StartsWith("No ship of yours"));
    }

    [Test]
    public void ShipHudScanner_NameAndDetailShareOneWrappingCell()
    {
        // The Ship HUD's view model is internal to the server, so its widgets are matched by type name and bind name.
        var partials = Partials(new ShipHudDefinition(), out var window);

        window.LayoutFindings.Should().BeEmpty();
        var scanner = Walk(partials["SHIPHUD_TAB_SCANNER"]).ToList();
        var text = scanner.Single(x => x.GetType().Name == "GuiText`1" && Read<string>(x, "TextBindName") == "SignatureTexts");
        Read<string>(text, "TooltipBindName").Should().Be("SignatureTooltips");
        scanner.Where(x => x.GetType().Name == "GuiLabel`1")
            .Should().NotContain(x => (Read<string>(x, "TextBindName") ?? string.Empty).StartsWith("Signature"),
                "a one-line label cuts the signature's name and location short");

        var list = scanner.Single(x => x.GetType().Name == "GuiList`1" && Read<string>(x, "RowCountBindName") == "SignatureTexts_RowCount");
        Read<float>(list, "RowHeight").Should().Be(ShipHudDefinition.SignatureRowHeight);
        ShipHudDefinition.SignatureRowHeight.Should().BeGreaterThanOrEqualTo(66f,
            "a derelict's location and threat wrap onto a third line at the default width");
    }

    [Test]
    public void CustomsScan_DisabledAnswersSayWhy()
    {
        var content = Walk(Partials(new CustomsScanDefinition(), out var window)[CustomsScanViewModel.MainContentPartial])
            .OfType<GuiButton<CustomsScanViewModel>>().ToList();

        window.LayoutFindings.Should().BeEmpty();
        Read<string>(content.Single(x => Read<string>(x, "Text") == "Pay Fine"), "DisabledTooltipBindName")
            .Should().Be(nameof(CustomsScanViewModel.PayDisabledTooltip));
        Read<string>(content.Single(x => Read<string>(x, "Text") == "Slice the Scan"), "DisabledTooltipBindName")
            .Should().Be(nameof(CustomsScanViewModel.SliceDisabledTooltip));
    }

    private static IReadOnlyDictionary<string, IGuiWidget> Partials(IGuiWindowDefinition definition, out GuiConstructedWindow window)
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        window = definition.BuildWindow();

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
