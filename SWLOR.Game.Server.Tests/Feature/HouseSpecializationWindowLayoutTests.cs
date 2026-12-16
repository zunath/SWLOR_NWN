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
/// The House Specialization window fills its width: its page has no fixed width, every sentence wraps instead of being a label the
/// client cuts to the narrowest row (which squeezed the page into one button's width), and its list has a height of its own. The
/// tests read the widget tree the builder validated; they do not run the client's layout solver.
/// </summary>
public class HouseSpecializationWindowLayoutTests
{
    private static readonly string[] Sentences =
    {
        nameof(HouseSpecializationViewModel.HeaderText),
        nameof(HouseSpecializationViewModel.CurrentText),
        nameof(HouseSpecializationViewModel.NextChangeText),
        nameof(HouseSpecializationViewModel.EffectText),
        nameof(HouseSpecializationViewModel.MessageText),
        nameof(HouseSpecializationViewModel.SkillHeaderText),
    };

    [Test]
    public void TheWindowBuildsWithoutLayoutWarnings()
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();

        var window = new HouseSpecializationDefinition().BuildWindow();

        window.Type.Should().Be(GuiWindowType.HouseSpecialization);
        window.LayoutFindings.Should().BeEmpty();
    }

    [Test]
    public void TheWindowOpensResizableWithinA1280x720Client()
    {
        var definition = new HouseSpecializationDefinition();
        var geometry = Build(definition).InitialGeometry;

        geometry.Width.Should().Be(HouseSpecializationDefinition.WindowWidth);
        geometry.Height.Should().BeLessThanOrEqualTo(680f, "a window taller than the client opens with its title bar off the screen");
        ReadProperty<bool>(AuthoredWindow(definition), "IsResizable").Should().BeTrue();
    }

    [Test]
    public void ThePageIsABorderlessAutoScrollPanelThatFillsTheWindow()
    {
        var panel = Panel();

        ReadProperty<bool>(panel, "ShowBorder").Should().BeFalse();
        ReadProperty<NuiScrollbars>(panel, "Scrollbars").Should().Be(NuiScrollbars.Auto, "the page is taller than a short window");
        ReadProperty<float>(panel, "Width").Should().Be(0f, "a fixed-width page does not follow the window when it is resized");
    }

    [Test]
    public void EverySentenceIsWrappedText_NotALabel()
    {
        var widgets = Walk(Panel()).ToArray();

        widgets.Should().NotContain(widget => IsOf(widget, typeof(GuiLabel<>)),
            "a label with no width is cut to the narrowest row of its column");
        foreach (var sentence in Sentences)
        {
            var text = widgets.Where(widget => IsOf(widget, typeof(GuiText<>)) &&
                                               ReadProperty<string>(widget, "TextBindName") == sentence).ToArray();

            text.Should().ContainSingle($"{sentence} is bound once, as wrapped text");
            ReadProperty<bool>(text.Single(), "ShowBorder").Should().BeFalse();
            ReadProperty<NuiScrollbars>(text.Single(), "Scrollbars").Should().Be(NuiScrollbars.None);
            ReadProperty<float>(text.Single(), "Height").Should().BeGreaterThan(0f, $"{sentence} needs room for its lines");
        }
    }

    [Test]
    public void TheSkillListHasAHeightOfItsOwn()
    {
        var list = Walk(Panel()).Single(widget => IsOf(widget, typeof(GuiList<>)));

        ReadProperty<float>(list, "Height").Should().BeGreaterThan(0f, "a list with no height collapses to a sliver");
    }

    private static GuiConstructedWindow Build(HouseSpecializationDefinition definition)
    {
        using var validation = GuiLayoutValidator.BeginValidationOnlyBuild();
        return definition.BuildWindow();
    }

    private static object AuthoredWindow(HouseSpecializationDefinition definition)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var builder = typeof(HouseSpecializationDefinition).GetField("_builder", flags)!.GetValue(definition)!;
        return builder.GetType().GetField("_activeWindow", flags)!.GetValue(builder)!;
    }

    private static IGuiWidget Panel()
    {
        var definition = new HouseSpecializationDefinition();
        Build(definition);
        var authored = AuthoredWindow(definition);
        var partials = (IReadOnlyDictionary<string, IGuiWidget>)authored.GetType().GetProperty("PartialViews")!.GetValue(authored)!;

        partials.Keys.Should().Contain(HouseSpecializationViewModel.MainContentPartial);
        // The partial's own root group is borderless and unscrolled; the page is the first group inside it.
        return partials[HouseSpecializationViewModel.MainContentPartial].Elements.SelectMany(Walk).First(widget => IsOf(widget, typeof(GuiGroup<>)));
    }

    private static bool IsOf(IGuiWidget widget, Type genericType) =>
        widget.GetType().IsGenericType && widget.GetType().GetGenericTypeDefinition() == genericType;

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
