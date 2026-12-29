using FluentAssertions;
using NUnit.Framework;
using static SWLOR.Game.Server.Tests.Service.DMPossessionHarness;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the production NUI event handler through the events the client sent when one click closed a window by its [X] and pressed
/// the DM toolbar button underneath.
/// </summary>
public class DMToolbarClickTests
{
    private const uint DM = 1;
    private const uint Creature = 2;
    private const uint OtherDM = 3;
    private const string Toolbar = "DMToolbar";
    private const string Window = "CreatureManager";
    private DMPossessionHarness _harness = null!;

    [OneTimeSetUp]
    public void CompileProductionEventHandler()
    {
        _harness = Compile($$"""
            public enum GuiWindowType { DMToolbar, CreatureManager }
            public class GuiRectangle { }
            public class MethodArgument { public object Value; }
            public class GuiMethodDetail
            {
                public System.Reflection.MethodInfo Method;
                public List<MethodArgument> Arguments = new();
            }
            public static class ColorToken { public static string Red(string text) => text; }
            public class ViewModel
            {
                public uint TetherObject = OBJECT_INVALID;
                public GuiRectangle Geometry = new();
                public void FollowClientIfTargetDestroyed(uint player) { }
                public void OnPointerPressed() { }
                public void OnPointerReleased() { }
                public Action Appear() => () => Driver.Clicked.Add("appear");
                public Action Music() => () => Driver.Clicked.Add("music");
                public Action Search() => () => Driver.Clicked.Add("search");
            }
            public class GuiPlayerWindow { public ViewModel ViewModel = new(); }
            public static class Gui
            {
                private static readonly Dictionary<string, GuiWindowType> _windowTypesByKey = new()
                    { ["DMToolbar"] = GuiWindowType.DMToolbar, ["CreatureManager"] = GuiWindowType.CreatureManager };
                private static readonly Dictionary<string, Dictionary<GuiWindowType, GuiPlayerWindow>> _playerWindows = new();
                private static readonly Dictionary<string, Dictionary<string, GuiMethodDetail>> _elementEvents = new()
                {
                    ["DMToolbar_appear"] = Click("Appear"), ["DMToolbar_music"] = Click("Music"), ["CreatureManager_search"] = Click("Search")
                };
                {{Field("Service/Gui.cs", "_pressedToolbarButtons")}}
                private static Dictionary<string, GuiMethodDetail> Click(string method) =>
                    new() { ["click"] = new GuiMethodDetail { Method = typeof(ViewModel).GetMethod(method) } };
                private static uint NuiGetEventPlayer() => Driver.Player;
                private static int NuiGetEventWindow() => 1;
                private static string NuiGetWindowId(uint player, int token) => Driver.Window;
                private static string NuiGetEventType() => Driver.EventType;
                private static string NuiGetEventElement() => Driver.Element;
                private static string BuildEventKey(string window, string element) => window + "_" + element;
                private static void SaveWindowGeometry(string id, GuiWindowType type, GuiRectangle geometry) => Driver.Closed++;
                private static void TogglePlayerWindow(uint player, GuiWindowType type) { }
                {{Method("Service/Gui.cs", "HandleNuiEvents")}}
                public static void AddPlayer(uint player) => _playerWindows[GetObjectUUID(player)] = new()
                    { [GuiWindowType.DMToolbar] = new(), [GuiWindowType.CreatureManager] = new() };
                public static void Reset() { _playerWindows.Clear(); _pressedToolbarButtons.Clear(); }
            }
            public static class Driver
            {
                public static readonly List<string> Clicked = new();
                public static int Closed;
                public static uint Player;
                public static string Window, EventType, Element;
                public static void Reset() { Gui.Reset(); Clicked.Clear(); Closed = 0; }
                public static void Send(uint player, string window, string element, string eventType)
                {
                    (Player, Window, Element, EventType) = (player, window, element, eventType);
                    Gui.HandleNuiEvents();
                }
            }
            """);
    }

    [SetUp]
    public void Reset()
    {
        _harness.Reset();
        _harness.Invoke("Driver", "Reset");
        foreach (var dm in new[] { DM, OtherDM })
        {
            _harness.AddPlayer(dm, isDM: true);
            _harness.Invoke("Gui", "AddPlayer", dm);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AClickThatClosesAWindow_DoesNotPressTheToolbarUnderneath(bool isPossessing)
    {
        var client = Control(isPossessing);

        Press(client, Toolbar, "appear");
        Send(client, Window, "_window_", "close");
        Release(client, Toolbar, "appear");

        Clicked.Should().BeEmpty();
        _harness.GetField("Driver", "Closed").Should().Be(1, "the window itself still closes as usual");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TheNextClickAfterAWindowCloses_WorksAtOnce(bool isPossessing)
    {
        var client = Control(isPossessing);
        Press(client, Toolbar, "appear");
        Send(client, Window, "_window_", "close");
        Release(client, Toolbar, "appear");

        Press(client, Toolbar, "appear");
        Release(client, Toolbar, "appear");

        Clicked.Should().Equal("appear");
    }

    [Test]
    public void AToolbarButton_ActsOnceWhenItIsReleased()
    {
        Press(DM, Toolbar, "music");
        Clicked.Should().BeEmpty("a window may still close with this click");
        Release(DM, Toolbar, "music");
        Release(DM, Toolbar, "music");

        Clicked.Should().Equal("music");
    }

    [Test]
    public void AWindowThatClosesWithoutAToolbarPress_DoesNotSwallowTheNextClick()
    {
        Send(DM, Window, "_window_", "close");
        Press(DM, Toolbar, "appear");
        Release(DM, Toolbar, "appear");

        Clicked.Should().Equal("appear");
    }

    [Test]
    public void AnotherDMsClosingWindow_HasNoEffect()
    {
        Press(DM, Toolbar, "appear");
        Send(OtherDM, Window, "_window_", "close");
        Release(DM, Toolbar, "appear");

        Clicked.Should().Equal("appear");
    }

    [Test]
    public void APressWhoseReleaseNeverCame_DoesNotRunWithALaterRelease()
    {
        Press(DM, Toolbar, "appear");
        Release(DM, Toolbar, "music");
        Release(DM, Toolbar, "appear");

        Clicked.Should().BeEmpty();
    }

    [Test]
    public void OtherWindowsButtons_StillActOnThePress()
    {
        Press(DM, Window, "search");
        Clicked.Should().Equal("search");
        Release(DM, Window, "search");

        Clicked.Should().Equal("search");
    }

    private uint Control(bool isPossessing)
    {
        if (!isPossessing)
            return DM;

        _harness.Possess(DM, Creature, DMPossess);
        return Creature;
    }

    // The client sends "click" and "mousedown" when the button goes down, and "mouseup" when it comes up.
    private void Press(uint client, string window, string element)
    {
        Send(client, window, element, "click");
        Send(client, window, element, "mousedown");
    }

    private void Release(uint client, string window, string element) => Send(client, window, element, "mouseup");

    private void Send(uint client, string window, string element, string eventType) =>
        _harness.Invoke("Driver", "Send", client, window, element, eventType);

    private List<string> Clicked => (List<string>)_harness.GetField("Driver", "Clicked");
}
