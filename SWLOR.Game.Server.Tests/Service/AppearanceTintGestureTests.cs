using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.AppearanceEditing;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Domain.UI.Component;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Tests.Feature;

namespace SWLOR.Game.Server.Tests.Service;

public class AppearanceTintGestureTests
{
    private SWLOR.Game.Server.Core.IContentFactory Content { get; } = SWLOR.Game.Server.Tests.Support.TestContent.WithoutServices;

    [TestCase(NuiMouseButton.Left)]
    [TestCase(NuiMouseButton.Middle)]
    [TestCase(NuiMouseButton.Right)]
    public void HydrationThenClickWithoutColorUpdateDoesNotQueueAnEdit(NuiMouseButton button)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Stage(editor, new GuiColor(0, 0, 0))();
        Begin(editor, applied.Add, button);
        Field(editor, "TintPickerActive").Should().Be(button == NuiMouseButton.Left);
        Release(editor, button);
        applied.Should().BeEmpty();
        Field(editor, "PendingPickerColor").Should().BeNull();
        Field(editor, "PendingPickerApply").Should().BeNull();
        Field(editor, "TintPickerActive").Should().Be(false);
    }

    [TestCase(140, 94, 53)]
    [TestCase(0, 0, 0)]
    public void ColorWatchBeforeMouseDownAppliesTheClickOnce(byte red, byte green, byte blue)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var expireWatch = Stage(editor, new GuiColor(red, green, blue));
        applied.Should().BeEmpty();

        Begin(editor, applied.Add);
        expireWatch();
        Release(editor);

        applied.Should().Equal(new TintMapColor(red, green, blue));
        editor.CustomTintRed.Should().Be(red.ToString());
        editor.CustomTintGreen.Should().Be(green.ToString());
        editor.CustomTintBlue.Should().Be(blue.ToString());
    }

    [Test]
    public void ExpiryOfAnOlderWatchDoesNotDiscardTheNextClickColor()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var expireOldWatch = Stage(editor, new GuiColor(10, 20, 30));
        var expireClickWatch = Stage(editor, new GuiColor(140, 94, 53));
        expireOldWatch();
        Begin(editor, applied.Add);
        expireClickWatch();
        Release(editor);

        applied.Should().Equal(new TintMapColor(140, 94, 53));
    }

    [Test]
    public void LoadingAnotherColorDiscardsAnUnclaimedWatch()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var expireWatch = Stage(editor, new GuiColor(140, 94, 53));
        Invoke(editor, "SetSelectedTintColor", new GuiColor(100, 110, 120), true);
        expireWatch();
        Begin(editor, applied.Add);
        Release(editor);

        applied.Should().BeEmpty();
        editor.CustomTintRed.Should().Be("100");
        editor.CustomTintGreen.Should().Be("110");
        editor.CustomTintBlue.Should().Be("120");
    }

    [TestCase(NuiMouseButton.Middle)]
    [TestCase(NuiMouseButton.Right)]
    public void OtherMouseButtonsDiscardAnUnclaimedWatch(NuiMouseButton button)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Stage(editor, new GuiColor(140, 94, 53));
        Begin(editor, applied.Add, button);
        Begin(editor, applied.Add);
        Release(editor);

        applied.Should().BeEmpty();
    }

    [TestCase(205, 228, 197)]
    [TestCase(0, 0, 0)]
    public void ColorWatchAfterMouseUpDoesNotApplyWithoutAnotherPress(byte red, byte green, byte blue)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Begin(editor, applied.Add);
        Release(editor);
        Queue(editor, new GuiColor(red, green, blue)).Should().BeFalse();
        Stage(editor, new GuiColor(red, green, blue))();
        applied.Should().BeEmpty();
    }

    [Test]
    public void DragStillAppliesThePressAndLiveColorsThroughRelease()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Stage(editor, new GuiColor(10, 20, 30));
        Begin(editor, applied.Add);
        Field(editor, "TintPickerActive").Should().Be(true);
        Queue(editor, new GuiColor(40, 50, 60));
        Invoke(editor, "FlushPendingPickerColor");
        Queue(editor, new GuiColor(70, 80, 90));
        Release(editor);

        applied.Should().Equal(new TintMapColor(10, 20, 30), new TintMapColor(40, 50, 60),
            new TintMapColor(70, 80, 90));
    }

    [Test]
    public void ConsecutiveClicksCaptureTheirOwnTargets()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var firstTarget = new List<TintMapColor>();
        var nextTarget = new List<TintMapColor>();
        Stage(editor, new GuiColor(10, 20, 30));
        Begin(editor, firstTarget.Add);
        Release(editor);
        Stage(editor, new GuiColor(70, 80, 90));
        Begin(editor, nextTarget.Add);
        Field(editor, "TintPickerActive").Should().Be(true);
        Release(editor);
        firstTarget.Should().Equal(new TintMapColor(10, 20, 30));
        nextTarget.Should().Equal(new TintMapColor(70, 80, 90));
    }

    [Test]
    public void LoadingAnotherColorCancelsPendingDragColors()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Begin(editor, applied.Add);
        Queue(editor, new GuiColor(70, 80, 90));
        Invoke(editor, "SetSelectedTintColor", new GuiColor(100, 110, 120), true);
        Release(editor);

        applied.Should().BeEmpty();
        Queue(editor, new GuiColor(0, 0, 0)).Should().BeFalse();
        editor.CustomTintRed.Should().Be("100");
        editor.CustomTintGreen.Should().Be("110");
        editor.CustomTintBlue.Should().Be("120");
    }

    [TestCase(NuiMouseButton.Middle)]
    [TestCase(NuiMouseButton.Right)]
    public void OtherMouseButtonsDoNotAuthorizeColorWatches(NuiMouseButton button)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Begin(editor, applied.Add, button);
        Queue(editor, new GuiColor(70, 80, 90)).Should().BeFalse();
        Release(editor, button);
        applied.Should().BeEmpty();
    }

    [TestCase(NuiMouseButton.Middle)]
    [TestCase(NuiMouseButton.Right)]
    public void OtherMouseButtonReleasesDoNotEndAnActiveLeftDrag(NuiMouseButton button)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Begin(editor, applied.Add);
        Queue(editor, new GuiColor(10, 20, 30));

        Release(editor, button);
        Field(editor, "TintPickerActive").Should().Be(true);
        applied.Should().BeEmpty();
        Queue(editor, new GuiColor(40, 50, 60)).Should().BeTrue();
        Invoke(editor, "FlushPendingPickerColor");
        applied.Should().Equal(new TintMapColor(40, 50, 60));
        Queue(editor, new GuiColor(70, 80, 90)).Should().BeTrue();
        Release(editor);
        applied.Should().Equal(new TintMapColor(40, 50, 60), new TintMapColor(70, 80, 90));
        Queue(editor, new GuiColor(100, 110, 120)).Should().BeFalse();
    }

    [Test]
    public void SquareDragKeepsTheHueThePickerShowed()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var drag = TintMapColorHueTests.EditorDragOutAndBack;
        Invoke(editor, "SetSelectedTintColor", Gui(drag[0]), true);

        Press(editor, applied.Add, x: 104f, drag[0]);
        foreach (var reported in drag.Skip(1))
        {
            Queue(editor, Gui(reported)).Should().BeTrue();
            Invoke(editor, "FlushPendingPickerColor");
        }
        Release(editor, y: 27f);

        applied.Should().HaveCount(drag.Length);
        applied[^1].Should().Be(drag[0], "returning to the press position returns to the pressed shade");
        foreach (var color in applied.Where(color => TintMapColorHue.GetChroma(color) >= 40))
            Hue(color).Should().BeApproximately(Hue(drag[0]), 1.0);
        var shown = editor.SelectedTintColor;
        new TintMapColor(shown.R, shown.G, shown.B).Should().Be(drag[0], "the picker is sent the corrected colour");
        editor.CustomTintGreen.Should().Be(drag[0].Green.ToString());
    }

    [Test]
    public void HoldingStillAfterADragAppliesNothingMore()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var drag = TintMapColorHueTests.BarePickerDragOutAndBack;
        Invoke(editor, "SetSelectedTintColor", Gui(drag[0]), true);
        Press(editor, applied.Add, x: 104f, drag[0]);
        foreach (var reported in drag.Skip(1).Take(10))
        {
            Queue(editor, Gui(reported));
            Invoke(editor, "FlushPendingPickerColor");
        }

        var count = applied.Count;
        for (var tick = 0; tick < 20; tick++)
            Invoke(editor, "FlushPendingPickerColor");
        applied.Should().HaveCount(count);
        Release(editor, y: 27f);
        applied.Should().HaveCount(count);
    }

    [Test]
    public void HueBarDragSetsTheHueTheNextSquareDragHolds()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Invoke(editor, "SetSelectedTintColor", new GuiColor(190, 117, 69), true);

        Press(editor, applied.Add, x: 172f, new TintMapColor(69, 190, 117));
        Release(editor, y: 45f);
        applied.Should().Equal(new TintMapColor(69, 190, 117));

        // The picker re-derives a slightly different hue on the next drag; the bar's hue holds.
        Press(editor, applied.Add, x: 60f, new TintMapColor(66, 160, 100));
        Release(editor, y: 40f);
        applied[^1].Should().Be(TintMapColorHue.WithHue(new TintMapColor(66, 160, 100), Hue(new TintMapColor(69, 190, 117))));
    }

    [Test]
    public void HueBarReleaseOnAGreyNamesTheHue()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Invoke(editor, "SetSelectedTintColor", new GuiColor(128, 128, 128), true);

        // Moving the hue bar on a grey changes no colour, so only the release position names the hue.
        Press(editor, applied.Add, x: 172f, null);
        Release(editor, y: 2f + 100f / 3f);
        applied.Should().BeEmpty();

        Press(editor, applied.Add, x: 60f, new TintMapColor(200, 100, 100));
        Release(editor, y: 30f);
        applied.Should().Equal(new TintMapColor(100, 200, 100));
    }

    [Test]
    public void SquareDragOnAColourWithoutAHueAdoptsTheFirstHueItShows()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        Invoke(editor, "SetSelectedTintColor", new GuiColor(0, 0, 0), true);

        Press(editor, applied.Add, x: 60f, new TintMapColor(40, 40, 40));
        Queue(editor, new GuiColor(120, 60, 60));
        Invoke(editor, "FlushPendingPickerColor");
        Queue(editor, new GuiColor(150, 80, 70));
        Release(editor, y: 30f);

        applied.Should().Equal(new TintMapColor(40, 40, 40), new TintMapColor(120, 60, 60),
            TintMapColorHue.WithHue(new TintMapColor(150, 80, 70), 0));
    }

    // Measured in the 12-09 client: after a part's colour reloads as black, the native square turns
    // red and a drag out of the bottom-left corner reports these colours.
    private static readonly TintMapColor[] RedDragOutOfBlack =
    [
        new(5, 5, 5), new(8, 7, 7), new(13, 12, 12), new(24, 22, 22), new(45, 39, 39),
        new(77, 62, 62), new(104, 77, 77), new(120, 84, 84), new(120, 72, 72),
    ];

    [TestCase(0, 0, 0)]
    [TestCase(96, 96, 96)]
    [TestCase(21, 20, 18)]
    public void ReloadingAColourTooGreyForAHueKeepsTheHeldHue(byte red, byte green, byte blue)
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var orange = new TintMapColor(127, 75, 55);
        Invoke(editor, "SetSelectedTintColor", Gui(orange), true);
        Invoke(editor, "SetSelectedTintColor", new GuiColor(red, green, blue), true);

        Press(editor, applied.Add, x: 7f, RedDragOutOfBlack[0]);
        foreach (var reported in RedDragOutOfBlack.Skip(1))
        {
            Queue(editor, Gui(reported)).Should().BeTrue();
            Invoke(editor, "FlushPendingPickerColor");
        }
        Release(editor, y: 52f);

        applied[^1].Should().Be(TintMapColorHue.WithHue(RedDragOutOfBlack[^1], Hue(orange)));
        foreach (var color in applied.Where(color => TintMapColorHue.GetChroma(color) >= 16))
            Hue(color).Should().BeApproximately(Hue(orange), 2.0, "the drag returns to the player's hue, not red");
    }

    [Test]
    public void ReloadingAColourfulColourTakesItsHue()
    {
        var editor = Content.Create<AppearanceEditorViewModel>();
        var applied = new List<TintMapColor>();
        var blue = new TintMapColor(40, 60, 160);
        Invoke(editor, "SetSelectedTintColor", new GuiColor(127, 75, 55), true);
        Invoke(editor, "SetSelectedTintColor", Gui(blue), true);

        Press(editor, applied.Add, x: 60f, new TintMapColor(30, 47, 120));
        Release(editor, y: 40f);

        applied.Should().Equal(TintMapColorHue.WithHue(new TintMapColor(30, 47, 120), Hue(blue)));
    }

    private static void Press(AppearanceEditorViewModel editor, Action<TintMapColor> apply, float x, TintMapColor? pressColor)
    {
        // The native picker sends the press's colour watch just before mousedown.
        if (pressColor is { } color)
            Stage(editor, Gui(color));
        Invoke(editor, "PrepareTintPickerGesture", x);
        Begin(editor, apply);
    }

    private static GuiColor Gui(TintMapColor color) => new(color.Red, color.Green, color.Blue);

    private static double Hue(TintMapColor color)
    {
        TintMapColorHue.TryGetHue(color, out var hue).Should().BeTrue();
        return hue;
    }

    private static void Release(AppearanceEditorViewModel editor, float y) =>
        Invoke(editor, "ReleaseTintPickerGesture", NuiMouseButton.Left, y);

    private static void Begin(AppearanceEditorViewModel editor, Action<TintMapColor> apply,
        NuiMouseButton button = NuiMouseButton.Left) => Invoke(editor, "BeginTintPickerGesture", button, apply);

    private static void Release(AppearanceEditorViewModel editor, NuiMouseButton button = NuiMouseButton.Left) =>
        Invoke(editor, "ReleaseTintPickerGesture", button, null);

    private static bool Queue(AppearanceEditorViewModel editor, GuiColor color) =>
        (bool)Invoke(editor, "QueueTintPickerColor", color);

    private static Action Stage(AppearanceEditorViewModel editor, GuiColor color) =>
        (Action)Invoke(editor, "StageTintPickerColor", color);

    // The editor's tint code is a content singleton; a member that reaches no service stays static.
    private static object Invoke(AppearanceEditorViewModel editor, string method, params object[] args)
    {
        var target = typeof(AppearanceTintEditorService)
            .GetMethod(method, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)!;
        return target.Invoke(target.IsStatic ? null : AppearanceEditingServices.Create<AppearanceTintEditorService>(),
            new object[] { editor }.Concat(args).ToArray());
    }

    private static object Field(AppearanceEditorViewModel editor, string name) =>
        typeof(AppearanceEditorSession).GetProperty(name)!.GetValue(typeof(AppearanceEditorViewModel)
            .GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor));
}
