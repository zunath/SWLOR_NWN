using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the ship target, a part of the space service: a player's target marked and recorded, the target status window
/// opened for a ship and closed on a clear, the target read back with its ship status, and the two clicks that pick a target (a
/// ship through the attack input, a space object through its placeable). The engine and its plugins are fakes; the stay part
/// (ship status, space mode, space object catalog) and the window service are scripted.
/// </summary>
[TestFixture]
public class SpaceTargetServiceTests
{
    private const uint Pilot = 101;
    private const uint Raider = 111;
    private const uint Beacon = 121;
    private const uint Drifter = 131;
    private const uint Invalid = 0x7F000000;

    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _players = null!;
    private FakeEventsPlugin _events = null!;
    private readonly List<IDisposable> _scopes = new();
    private readonly Dictionary<uint, ShipStatus> _ships = new();
    private readonly Dictionary<uint, uint> _seeded = new();
    private readonly HashSet<uint> _inSpace = new();
    private readonly HashSet<uint> _openWindows = new();
    private readonly Dictionary<string, string> _eventData = new();
    private ScriptedProxy _space = null!;
    private ScriptedProxy _gui = null!;
    private SpaceTargetService _target = null!;

    [SetUp]
    public void SetUp()
    {
        _ships.Clear();
        _seeded.Clear();
        _inSpace.Clear();
        _openWindows.Clear();
        _eventData.Clear();

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != Invalid);
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! == Pilot);
        _engine.SetReturnHandler("GetLocalObject", args => TargetOf((uint)args[0]!));
        _engine.SetReturn("OBJECT_SELF", Pilot);
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _players = new FakePlayerPlugin();
        _scopes.Add(PlayerPluginRuntime.Override(_players));
        _events = new FakeEventsPlugin();
        _events.SetReturnHandler("GetEventData", args => _eventData.TryGetValue((string)args[0]!, out var value) ? value : string.Empty);
        _scopes.Add(EventsPluginRuntime.Override(_events));

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("GetShipStatus", args => _ships.TryGetValue((uint)args[0]!, out var status) ? status : null)
            .On("IsPlayerInSpaceMode", args => _inSpace.Contains((uint)args[0]!))
            .On("IsRegisteredSpaceObject", args => (string)args[0]! == "space_beacon");
        var gui = ScriptedProxy.Create<IGuiService>(out _gui);
        _gui.On("IsWindowOpen", args => _openWindows.Contains((uint)args[0]!))
            .On("TogglePlayerWindow", args => _openWindows.Add((uint)args[0]!) || _openWindows.Remove((uint)args[0]!));

        _target = new SpaceTargetService(gui, space);
    }

    /// <summary>The target a creature has now: the seeded one, then each recorded set and delete in order (the fake keeps no variables).</summary>
    private uint TargetOf(uint creature)
    {
        var target = _seeded.TryGetValue(creature, out var seeded) ? seeded : Invalid;
        foreach (var call in _engine.Calls)
        {
            if (call.Member == "SetLocalObject" && (uint)call.Arguments[0]! == creature && (string)call.Arguments[1]! == "SPACE_TARGET")
                target = (uint)call.Arguments[2]!;
            else if (call.Member == "DeleteLocalObject" && (uint)call.Arguments[0]! == creature && (string)call.Arguments[1]! == "SPACE_TARGET")
                target = Invalid;
        }

        return target;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    [Test]
    public void SetCurrentTarget_MarksARecordsAndOpensTheStatusWindowForAShip()
    {
        _ships[Raider] = new ShipStatus();

        _target.SetCurrentTarget(Pilot, Raider);

        _players.CallsTo("ApplyLoopingVisualEffectToObject").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Pilot, Raider, VisualEffect.Vfx_Target_Marker);
        TargetOf(Pilot).Should().Be(Raider);
        _gui.Calls.Where(call => call.Member == "TogglePlayerWindow").Should().ContainSingle()
            .Which.Arguments.Take(2).Should().Equal(Pilot, GuiWindowType.TargetStatus);
    }

    [Test]
    public void SetCurrentTarget_LeavesTheWindowAloneForAnObjectThatIsNoShipOrWhenItIsOpen()
    {
        _target.SetCurrentTarget(Pilot, Beacon);
        TargetOf(Pilot).Should().Be(Beacon);
        _gui.Calls.Should().NotContain(call => call.Member == "TogglePlayerWindow");

        _ships[Raider] = new ShipStatus();
        _openWindows.Add(Pilot);
        _target.SetCurrentTarget(Pilot, Raider);
        _gui.Calls.Should().NotContain(call => call.Member == "TogglePlayerWindow");
    }

    [Test]
    public void SetCurrentTarget_RecordsTheTargetOfACreatureThatIsNoPlayerWithoutAMarkerOrWindow()
    {
        _ships[Pilot] = new ShipStatus();

        _target.SetCurrentTarget(Raider, Pilot);

        TargetOf(Raider).Should().Be(Pilot);
        _players.CallsTo("ApplyLoopingVisualEffectToObject").Should().BeEmpty();
        _gui.Calls.Should().BeEmpty();
    }

    [Test]
    public void SetCurrentTarget_RecordsAnInvalidTargetWithoutAMarker()
    {
        _target.SetCurrentTarget(Pilot, Invalid);

        _players.CallsTo("ApplyLoopingVisualEffectToObject").Should().BeEmpty();
        TargetOf(Pilot).Should().Be(Invalid);
    }

    [Test]
    public void GetCurrentTarget_ReadsTheRecordedTargetWithItsShipStatus()
    {
        var status = new ShipStatus { Hull = 9 };
        _ships[Raider] = status;
        _seeded[Pilot] = Raider;

        var (target, targetStatus) = _target.GetCurrentTarget(Pilot);

        target.Should().Be(Raider);
        targetStatus.Should().BeSameAs(status);
        _target.GetCurrentTarget(Raider).Item1.Should().Be(Invalid, "nothing is recorded for a creature that selected nothing");
    }

    [Test]
    public void ClearCurrentTarget_RemovesTheMarkerTheRecordAndTheOpenWindow()
    {
        _seeded[Pilot] = Raider;
        _openWindows.Add(Pilot);

        _target.ClearCurrentTarget(Pilot);

        _players.CallsTo("ApplyLoopingVisualEffectToObject").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Pilot, Raider, VisualEffect.None);
        TargetOf(Pilot).Should().Be(Invalid);
        _openWindows.Should().NotContain(Pilot);
    }

    [Test]
    public void ClearCurrentTarget_WithNoTargetOrWindowOnlyDeletesTheRecord()
    {
        _target.ClearCurrentTarget(Pilot);

        _players.CallsTo("ApplyLoopingVisualEffectToObject").Should().BeEmpty();
        _gui.Calls.Where(call => call.Member == "TogglePlayerWindow").Should().BeEmpty();
        _engine.CallsTo("DeleteLocalObject").Should().ContainSingle().Which.Arguments.Take(2).Should().Equal(Pilot, "SPACE_TARGET");
    }

    [Test]
    public void SelectTarget_IgnoresAPlayerOnFoot()
    {
        _eventData["CLEAR_ALL_ACTIONS"] = "1";
        _eventData["TARGET"] = "x";

        _target.SelectTarget();

        _events.CallsTo("SkipEvent").Should().BeEmpty("the attack input is left to the normal combat");
        _engine.CallsTo("SetLocalObject").Should().BeEmpty();
    }

    [Test]
    public void SelectTarget_SkipsTheAttackButKeepsTheTargetWhenTheyAreAttackedInstead()
    {
        _inSpace.Add(Pilot);
        _eventData["CLEAR_ALL_ACTIONS"] = "0";

        _target.SelectTarget();

        _events.CallsTo("SkipEvent").Should().ContainSingle();
        _engine.CallsTo("SetLocalObject").Should().BeEmpty();
        _players.CallsTo("PlaySound").Should().BeEmpty();
    }

    [Test]
    public void SelectTarget_PicksANewTargetAndPlaysTheSelectSound()
    {
        _inSpace.Add(Pilot);
        _ships[Raider] = new ShipStatus();
        _seeded[Pilot] = Drifter;
        _eventData["CLEAR_ALL_ACTIONS"] = "1";
        _eventData["TARGET"] = "raider";
        _engine.SetReturnHandler("StringToObject", args => (string)args[0]! == "raider" ? Raider : Invalid);

        _target.SelectTarget();

        _events.CallsTo("SkipEvent").Should().ContainSingle();
        TargetOf(Pilot).Should().Be(Raider);
        _players.CallsTo("PlaySound").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, ShipSound.TargetSelect, Raider);
        _players.CallsTo("ApplyLoopingVisualEffectToObject").Select(call => call.Arguments[2])
            .Should().Equal(new object[] { VisualEffect.None, VisualEffect.Vfx_Target_Marker }, "the old marker goes before the new one");
    }

    [Test]
    public void SelectTarget_ClickingTheTargetAgainCancelsIt()
    {
        _inSpace.Add(Pilot);
        _seeded[Pilot] = Raider;
        _eventData["CLEAR_ALL_ACTIONS"] = "1";
        _eventData["TARGET"] = "raider";
        _engine.SetReturnHandler("StringToObject", args => (string)args[0]! == "raider" ? Raider : Invalid);

        _target.SelectTarget();

        TargetOf(Pilot).Should().Be(Invalid);
        _players.CallsTo("PlaySound").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, ShipSound.TargetCancel, Raider);
    }

    [Test]
    public void TargetSpaceObject_IgnoresAnObjectThatIsNotRegistered()
    {
        _engine.SetReturnHandler("GetPlaceableLastClickedBy", _ => Pilot);
        _engine.SetReturnHandler("GetTag", _ => "not_registered");

        _target.TargetSpaceObject();

        _engine.CallsTo("SetLocalObject").Should().BeEmpty();
        _engine.CallsTo("AssignCommand").Should().BeEmpty();
    }

    [Test]
    public void TargetSpaceObject_TargetsTheClickedObjectAndClicksItAgainToClearIt()
    {
        _engine.SetReturnHandler("GetPlaceableLastClickedBy", _ => Pilot);
        _engine.SetReturn("OBJECT_SELF", Beacon);
        _engine.SetReturnHandler("GetTag", _ => "space_beacon");
        _seeded[Pilot] = Raider;

        _target.TargetSpaceObject();

        TargetOf(Pilot).Should().Be(Beacon);
        _engine.CallsTo("AssignCommand").Should().ContainSingle();

        _target.TargetSpaceObject();

        TargetOf(Pilot).Should().Be(Invalid);
    }
}
