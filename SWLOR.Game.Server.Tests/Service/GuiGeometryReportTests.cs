using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the production view model through the geometry reports a real client sends, against a stand-in for the engine's NUI calls.
/// </summary>
[TestFixture]
public class GuiGeometryReportTests
{
    private const string Engine = """
        global using System;
        global using static FakeEngine;
        using System.Collections.Generic;
        using System.Linq;
        using SWLOR.Game.Server.Service.GuiService;
        using SWLOR.Game.Server.Service.GuiService.Component;
        using SWLOR.NWN.API.Engine;
        using SWLOR.NWN.API.NWScript.Enum;

        namespace SWLOR.NWN.API.Engine { public class Json { public object Value; } }
        namespace SWLOR.Game.Server.Core.Beamdog
        {
            public static class Nui
            {
                public static Json Rect(float x, float y, float w, float h) => new() { Value = new GuiRectangle(x, y, w, h) };
            }
        }
        namespace SWLOR.Game.Server.Service
        {
            public class Template { public Dictionary<string, string> PartialViewLayouts = new() { ["%%WINDOW_MAIN%%"] = "{}" }; }
            public static class Gui
            {
                public static bool IsOpen = true;
                public static bool IsWindowOpen(uint player, GuiWindowType type) => IsOpen;
                public static Template GetWindowTemplate(GuiWindowType type) => new();
            }
        }
        namespace SWLOR.Game.Server.Service.GuiService
        {
            public class GuiPropertyConverter
            {
                public Json ToJson(object value) => value is GuiRectangle rect ? rect.ToJson() : new Json { Value = value };
                public object ToObject(Json json, Type type) => json.Value is GuiRectangle rect ? rect.Copy() : json.Value;
            }
        }
        public static class FakeEngine
        {
            public static readonly Dictionary<string, Json> Binds = new();
            public static readonly HashSet<string> Watches = new();
            public static readonly List<Action> Delayed = new();
            public static readonly List<GuiRectangle> Sent = new();
            public static readonly Dictionary<string, int> Device = new();
            public static Action<string> OnWatch;
            public static int DeviceReads;

            public static void NuiSetBind(uint player, int token, string name, Json json)
            {
                Binds[name] = json;
                if (json.Value is GuiRectangle rect) Sent.Add(rect);
                if (Watches.Contains(name)) OnWatch(name);
            }
            public static Json NuiGetBind(uint player, int token, string name) => Binds[name];
            public static void NuiSetBindWatch(uint player, int token, string name, bool watch) => Watches.Add(name);
            public static void NuiSetGroupLayout(uint player, int token, string id, Json json) { }
            public static void DelayCommand(float seconds, Action action) => Delayed.Add(action);
            public static int GetPlayerDeviceProperty(uint player, string type)
            {
                DeviceReads++;
                return Device.GetValueOrDefault(type);
            }
            public static bool GetIsObjectValid(uint obj) => true;
            public static Json JsonInt(int value) => new() { Value = value };
            public static Json JsonParse(string value) => new() { Value = value };
            public static string JsonDump(Json json) => "";
            public static JsonType JsonGetType(Json json) => JsonType.Object;
        }
        public class TestWindow : GuiViewModelBase<TestWindow, GuiPayloadBase>
        {
            public float MinimumHeight;
            public bool OpensBelowToolbar;
            protected override void Initialize(GuiPayloadBase payload)
            {
                if (OpensBelowToolbar)
                    Geometry = DMToolbarViewModel.PlaceBelowToolbar(Player, Geometry);
                KeepMinimum();
            }
            protected override void OnClientPropertyUpdated(string name) { if (name == nameof(Geometry)) KeepMinimum(); }
            private void KeepMinimum()
            {
                var minimum = HeightOnScreen(MinimumHeight);
                if (Geometry.Height < minimum)
                    Geometry = new GuiRectangle(Geometry.X, Geometry.Y, Geometry.Width, minimum);
            }
        }
        public class Client
        {
            private readonly TestWindow _window = new() { Geometry = new GuiRectangle(0f, 0f, 0f, 0f) };
            private int _token;

            public Client()
            {
                Binds.Clear(); Watches.Clear(); Delayed.Clear(); Sent.Clear(); Device.Clear();
                OnWatch = name => _window.UpdatePropertyFromClient(name);
            }
            public void SetScreen(int width, int height, int scale)
            {
                Device[PlayerDevicePropertyType.GuiWidth] = width;
                Device[PlayerDevicePropertyType.GuiHeight] = height;
                Device[PlayerDevicePropertyType.GuiScale] = scale;
            }
            public void SetMinimumHeight(float height) => _window.MinimumHeight = height;
            public void OpenBelowToolbar() => _window.OpensBelowToolbar = true;
            public void Open(float x, float y, float width, float height)
            {
                Watches.Clear(); Sent.Clear();
                _window.Bind(1, ++_token, new GuiRectangle(x, y, width, height), GuiWindowType.Conversation, null, 0);
                RunDelayed();
            }
            public void RunDelayed()
            {
                var actions = Delayed.ToArray();
                Delayed.Clear();
                foreach (var action in actions) action();
            }
            public int DelayedCount => Delayed.Count;
            public void Report(float x, float y, float width, float height)
            {
                Binds["Geometry"] = new Json { Value = new GuiRectangle(x, y, width, height) };
                _window.UpdatePropertyFromClient("Geometry");
            }
            public void ReportRedraw(float x, float y, float width, float height)
            {
                Report(0f, 0f, 0f, 0f);
                Report(x, y, width, height);
                Report(x, y, width, height + 1f);
            }
            public void Reset(float x, float y, float width, float height) => _window.ResetGeometry(new GuiRectangle(x, y, width, height));
            public bool SentHeight(float height) => Sent.Any(rect => rect.Height == height);
            public int CountDeviceReads(Action action) { DeviceReads = 0; action(); return DeviceReads; }
            public (float, float, float, float) LastSent => Read(Sent[^1]);
            public (float, float, float, float) Shown => Read(_window.Geometry);
            public (float, float, float, float) Saved => Read(_window.GeometryToSave);
            private static (float, float, float, float) Read(GuiRectangle rect) => (rect.X, rect.Y, rect.Width, rect.Height);
        }
        """;

    private static readonly string Toolbar = $$"""
        using System;
        using SWLOR.Game.Server.Service.GuiService.Component;
        using SWLOR.NWN.API.NWScript.Enum;

        public static class DMToolbarViewModel
        {
            private const float ToolbarY = {{DMToolbarViewModel.ToolbarY}};
            private const float ToolbarHeight = {{DMToolbarViewModel.ToolbarHeight}};
            {{DMPossessionHarness.Method("Feature/GuiDefinition/ViewModel/DMToolbarViewModel.cs", "PlaceBelowToolbar")}}
            {{DMPossessionHarness.Method("Feature/GuiDefinition/ViewModel/DMToolbarViewModel.cs", "TallestBelow")}}
        }
        """;

    private static readonly string[] ProductionFiles =
    [
        "GuiViewModelBase.cs", "GuiHelper.cs", "GuiRedrawNudge.cs", "GuiScreenFit.cs", "GuiScreenFitAxis.cs", "IGuiViewModel.cs",
        "Component/GuiRectangle.cs"
    ];

    private Type _clientType = null!;
    private dynamic _client = null!;

    [OneTimeSetUp]
    public void CompileProductionViewModel()
    {
        var trees = ProductionFiles
            .Select(file => DMPossessionHarness.ReadServerFile("Service/GuiService/" + file))
            .Append(Engine)
            .Append(Toolbar)
            .Select(source => CSharpSyntaxTree.ParseText(source));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GuiGeometryReports", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine,
            result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        _clientType = Assembly.Load(stream.ToArray()).GetType("Client")!;
    }

    [SetUp]
    public void Connect()
    {
        _client = Activator.CreateInstance(_clientType)!;
        _client.SetScreen(1136, 1020, 100);
    }

    [Test]
    public void OpeningAWindowOverAndOver_NeverMakesItGrow()
    {
        for (var open = 0; open < 50; open++)
        {
            _client.Open(10f, 20f, 650f, 600f);
            ((bool)_client.SentHeight(601f)).Should().BeTrue("the client only draws the layout when the height changes");
            _client.ReportRedraw(10f, 20f, 650f, 600f);
            _client.ReportRedraw(10f, 20f, 650f, 600f);
        }

        ShouldBe(_client.Saved, 10f, 20f, 650f, 600f);
    }

    [Test]
    public void ARedrawReportTheClientPushed_NeverAddsUp()
    {
        for (var open = 0; open < 50; open++)
        {
            _client.Open(0f, 420f, 650f, 600f);
            _client.Report(0f, 419f, 650f, 601f);
            _client.Report(0f, 419f, 650f, 601f);
        }

        ShouldBe(_client.Saved, 0f, 419f, 650f, 600f);
    }

    [TestCase(90f, 80f, 650f, 600f, Description = "Moved")]
    [TestCase(0f, 0f, 650f, 640f, Description = "Resized")]
    [TestCase(0f, 0f, 700f, 600f, Description = "Widened")]
    [TestCase(90f, 80f, 700f, 640f, Description = "Moved and resized")]
    public void ALateRedrawReport_DoesNotUndoWhatThePlayerDid(float x, float y, float width, float height)
    {
        _client.Open(0f, 0f, 650f, 600f);
        _client.Report(x, y, width, height);

        for (var report = 0; report < 5; report++)
        {
            _client.Report(0f, 0f, 650f, 601f);
            ShouldBe(_client.Saved, x, y, width, height);
        }
    }

    [Test]
    public void ANudgedReportInAnotherPlace_MovesTheWindowWithoutGrowingIt()
    {
        _client.Open(0f, 0f, 650f, 600f);

        for (var report = 0; report < 50; report++)
            _client.Report(90f, 80f, 650f, 601f);

        ShouldBe(_client.Saved, 90f, 80f, 650f, 600f);
    }

    [Test]
    public void AResizeOneUnitPastTheNudge_IsKept()
    {
        _client.Open(0f, 0f, 650f, 600f);
        _client.Report(0f, 0f, 650f, 601f);
        _client.Report(0f, 0f, 650f, 602f);

        ShouldBe(_client.Saved, 0f, 0f, 650f, 602f);
    }

    [Test]
    public void AMinimumOneUnitAboveTheSavedHeight_IsKept()
    {
        _client.SetMinimumHeight(600f);
        _client.Open(0f, 0f, 650f, 599f);
        _client.ReportRedraw(0f, 0f, 650f, 600f);
        _client.Report(0f, 0f, 650f, 600f);

        ShouldBe(_client.Saved, 0f, 0f, 650f, 600f);
    }

    [Test]
    public void AFittedWindowResizedThereAndBack_DoesNotGetTheOldHeightAgain()
    {
        _client.Open(0f, 0f, 650f, 1140f);
        _client.ReportRedraw(0f, 0f, 650f, 1020f);
        ShouldBe(_client.Saved, 0f, 0f, 650f, 1140f);

        _client.Report(0f, 0f, 650f, 600f);
        _client.Report(0f, 0f, 650f, 1020f);

        ShouldBe(_client.Saved, 0f, 0f, 650f, 1020f);
    }

    [Test]
    public void ResettingAFittedWindowToTheFittedSize_ForgetsTheOldHeight()
    {
        _client.Open(0f, 0f, 650f, 1140f);

        _client.Reset(0f, 0f, 650f, 1020f);

        ShouldBe(_client.Saved, 0f, 0f, 650f, 1020f);
    }

    [TestCase(150)]
    [TestCase(0, Description = "The client has not reported its scale.")]
    public void AWindowTheClientPushedOffTheTop_IsBroughtBack(int scale)
    {
        _client.SetScreen(1920, 1080, scale);
        _client.Open(0f, 0f, 650f, 1000f);

        _client.Report(0f, -420f, 650f, 1000f);
        _client.Report(0f, -420f, 650f, 1000f);

        ShouldBe(_client.Shown, 0f, 0f, 650f, 720f);
        ShouldBe(_client.Saved, 0f, 0f, 650f, 1000f);
    }

    [Test]
    public void AWindowPushedBeforeTheScreenIsKnown_KeepsItsPlaceUntilItCanBeFitted()
    {
        _client.SetScreen(0, 0, 0);
        _client.Open(0f, 40f, 650f, 1000f);
        _client.Report(0f, -420f, 650f, 1000f);
        _client.Report(0f, -420f, 650f, 1000f);
        ((int)_client.DelayedCount).Should().Be(1);
        _client.RunDelayed();
        ShouldBe(_client.Saved, 0f, 40f, 650f, 1000f);

        _client.SetScreen(1920, 1080, 150);
        _client.RunDelayed();

        ShouldBe(_client.Shown, 0f, 0f, 650f, 720f);
        ShouldBe(_client.Saved, 0f, 40f, 650f, 1000f);
        ((int)_client.DelayedCount).Should().Be(0);
    }

    [TestCase(0f, 0f, 0f, 0f, Description = "A relayout")]
    [TestCase(0f, 40f, 650f, 1001f, Description = "The redraw nudge")]
    [TestCase(0f, 40f, 650f, 1000f, Description = "The redraw undo")]
    public void ReportsOfTheServersOwnRedraw_DoNotLoseAPushThatWaitsForTheScreen(float x, float y, float width, float height)
    {
        _client.SetScreen(0, 0, 0);
        _client.Open(0f, 40f, 650f, 1000f);
        _client.Report(0f, -420f, 650f, 1000f);
        _client.Report(x, y, width, height);
        ShouldBe(_client.Saved, 0f, 40f, 650f, 1000f);

        _client.SetScreen(1920, 1080, 150);
        _client.RunDelayed();

        ShouldBe(_client.Shown, 0f, 0f, 650f, 720f);
        ShouldBe(_client.LastSent, 0f, 0f, 650f, 720f);
        ShouldBe(_client.Saved, 0f, 40f, 650f, 1000f);
    }

    [Test]
    public void APlayersReportAfterAPush_IsKeptWhenTheScreenBecomesKnown()
    {
        _client.SetScreen(0, 0, 0);
        _client.Open(0f, 40f, 650f, 1000f);
        _client.Report(0f, -420f, 650f, 1000f);
        _client.Report(30f, 50f, 650f, 500f);

        _client.SetScreen(1920, 1080, 150);
        _client.RunDelayed();

        ShouldBe(_client.Shown, 30f, 50f, 650f, 500f);
        ShouldBe(_client.Saved, 30f, 50f, 650f, 500f);
        ((int)_client.DelayedCount).Should().Be(0);
    }

    [Test]
    public void AnUnknownWidth_DoesNotKeepTheTitleBarOffTheScreen()
    {
        _client.SetScreen(0, 1080, 150);
        _client.Open(0f, 40f, 650f, 1000f);

        _client.Report(0f, -420f, 650f, 1000f);

        ShouldBe(_client.Shown, 0f, 0f, 650f, 720f);
        ShouldBe(_client.Saved, 0f, 40f, 650f, 1000f);
        ((int)_client.DelayedCount).Should().Be(0);
    }

    [Test]
    public void AScreenThatNeverBecomesKnown_IsNotAskedForForever()
    {
        _client.SetScreen(0, 0, 0);
        _client.Open(0f, 40f, 650f, 1000f);
        _client.Report(0f, -420f, 650f, 1000f);

        var retries = 0;
        for (; (int)_client.DelayedCount > 0 && retries < 1000; retries++)
            _client.RunDelayed();

        retries.Should().Be(30);
        ShouldBe(_client.Saved, 0f, 40f, 650f, 1000f);

        _client.SetScreen(1920, 1080, 150);
        _client.Report(0f, -420f, 650f, 1000f);
        ShouldBe(_client.Shown, 0f, 0f, 650f, 720f);
    }

    [Test]
    public void AWindowAsTallAsTheScreen_IsNotChangedByItsRedraw()
    {
        _client.Open(0f, 40f, 650f, 1140f);

        for (var report = 0; report < 5; report++)
        {
            _client.Report(0f, -1f, 650f, 1021f);
            ShouldBe(_client.Shown, 0f, 0f, 650f, 1020f);
            ShouldBe(_client.Saved, 0f, 40f, 650f, 1140f);
        }
    }

    [Test]
    public void RepeatedPushesOfAWindowFittedTwice_KeepTheChosenGeometry()
    {
        _client.SetScreen(1920, 1080, 150);
        _client.Open(0f, 40f, 650f, 1400f);
        ShouldBe(_client.Shown, 0f, 0f, 650f, 1080f);

        for (var report = 0; report < 5; report++)
        {
            _client.Report(0f, -540f, 650f, 1080f);
            ShouldBe(_client.Shown, 0f, 0f, 650f, 720f);
            ShouldBe(_client.Saved, 0f, 40f, 650f, 1400f);
        }
    }

    [Test]
    public void ASavedPlaceAboveTheTop_IsNotTakenForAPush()
    {
        _client.SetScreen(1920, 1080, 200);

        _client.Open(10f, -180f, 650f, 1000f);

        ShouldBe(_client.Shown, 10f, 0f, 650f, 1000f);
    }

    [Test]
    public void AWindowTheClientPushed_IsAlwaysSentBackIntoReach()
    {
        _client.Open(10f, 20f, 650f, 600f);

        _client.Report(10f, -272f, 650f, 1292f);

        ShouldBe(_client.LastSent, 10f, 20f, 650f, 600f);
    }

    [Test]
    public void AWindowPastTheLeftEdge_SaysNothingAboutTheScale()
    {
        _client.SetScreen(1920, 1080, 200);
        _client.Open(0f, 0f, 1000f, 600f);

        _client.Report(-80f, 0f, 1000f, 600f);

        ShouldBe(_client.Shown, -80f, 0f, 1000f, 600f);
        ShouldBe(_client.Saved, -80f, 0f, 1000f, 600f);
    }

    [Test]
    public void AMinimumTallerThanTheScreen_IsLimitedToItWithOneScreenReadPerReport()
    {
        _client.SetMinimumHeight(1200f);
        _client.Open(0f, 0f, 650f, 1140f);
        _client.ReportRedraw(0f, 0f, 650f, 1020f);

        Action report = () => _client.Report(5f, 0f, 650f, 1020f);

        ((int)_client.CountDeviceReads(report)).Should().Be(3, "width, height and scale are each read once");
        ShouldBe(_client.Shown, 5f, 0f, 650f, 1020f);
    }

    [TestCase(1920, 1080, 100, 638f, 638f, 37f, 638f)]
    [TestCase(1920, 1080, 150, 638f, 638f, 53f, 638f)]
    [TestCase(1920, 1080, 150, 640f, 710f, 53f, 684f, Description = "Too tall for the room below the toolbar.")]
    [TestCase(1280, 720, 100, 640f, 710f, 37f, 683f, Description = "Too tall for the room below the toolbar.")]
    public void AWindowReopenedBelowTheToolbar_KeepsItsHeightAndPlace(
        int screenWidth, int screenHeight, int scale, float width, float height, float opensAt, float shownHeight)
    {
        _client.SetScreen(screenWidth, screenHeight, scale);
        _client.OpenBelowToolbar();

        for (var open = 0; open < 50; open++)
        {
            _client.Open(0f, 0f, width, height);
            ShouldBe(_client.Shown, 0f, opensAt, width, shownHeight);

            _client.ReportRedraw(0f, opensAt, width, shownHeight);
            _client.Report(0f, opensAt, width, shownHeight);
            ShouldBe(_client.Shown, 0f, opensAt, width, shownHeight);
        }
    }

    // The scales the client drew at were recorded from real clients (NuiLayoutRules R10).
    [TestCase(1280, 720, 100, 1f, 683f)]
    [TestCase(1280, 720, 140, 1f, 670f)]
    [TestCase(1280, 720, 200, 1f, 651f)]
    [TestCase(1136, 1020, 200, 1.2f, 671f)]
    [TestCase(1600, 1020, 200, 1020f / 728f, 671f)]
    [TestCase(1920, 1080, 150, 1.5f, 684f)]
    [TestCase(1920, 1080, 200, 1.5f, 674f)]
    [TestCase(2560, 1440, 200, 2f, 685f)]
    public void AWindowTooTallForTheRoomBelowTheToolbar_IsShortenedSoTheClientDoesNotPushItUp(
        int screenWidth, int screenHeight, int scale, float drawnScale, float tallest)
    {
        _client.SetScreen(screenWidth, screenHeight, scale);
        _client.OpenBelowToolbar();

        _client.Open(0f, 0f, 640f, 2000f);

        var (_, y, width, height) = ((float, float, float, float))_client.Shown;
        width.Should().Be(640f);
        height.Should().Be(tallest);
        (y + height * drawnScale).Should().BeLessThanOrEqualTo(screenHeight);
    }

    [TestCase(1280, 720, 100, 37f)]
    [TestCase(1280, 720, 200, 69f)]
    [TestCase(1920, 1080, 150, 53f)]
    [TestCase(1920, 1080, 200, 69f, Description = "The DM Chooser, DM Creator and Player Search are 600 tall and fit.")]
    public void AWindowThatFitsBelowTheToolbar_KeepsItsHeight(int screenWidth, int screenHeight, int scale, float opensAt)
    {
        _client.SetScreen(screenWidth, screenHeight, scale);
        _client.OpenBelowToolbar();

        _client.Open(0f, 0f, 890f, 600f);

        ShouldBe(_client.Shown, 0f, opensAt, 890f, 600f);
    }

    [Test]
    public void AWindowAlreadyBelowTheToolbar_IsShortenedWhereItIs()
    {
        _client.SetScreen(1280, 720, 100);
        _client.OpenBelowToolbar();

        _client.Open(80f, 100f, 640f, 710f);

        ShouldBe(_client.Shown, 80f, 100f, 640f, 683f);
    }

    [TestCase(0, 0, 100, 37f)]
    [TestCase(-1, -1, -1, 37f)]
    [TestCase(1280, 720, 0, 37f, Description = "The scale the client picked itself is not reported.")]
    public void AWindowBelowTheToolbar_KeepsItsHeightWhileTheScreenOrScaleIsUnknown(
        int screenWidth, int screenHeight, int scale, float opensAt)
    {
        _client.SetScreen(screenWidth, screenHeight, scale);
        _client.OpenBelowToolbar();

        _client.Open(0f, 0f, 640f, 710f);

        ShouldBe(_client.Shown, 0f, opensAt, 640f, 710f);
    }

    [Test]
    public void AWindowOpenedByAPlayer_KeepsItsHeightAndPlace()
    {
        _client.SetScreen(1280, 720, 100);

        _client.Open(0f, 0f, 640f, 710f);

        ShouldBe(_client.Shown, 0f, 0f, 640f, 710f);
    }

    private static void ShouldBe((float, float, float, float) actual, float x, float y, float width, float height)
    {
        actual.Should().Be((x, y, width, height));
    }
}
