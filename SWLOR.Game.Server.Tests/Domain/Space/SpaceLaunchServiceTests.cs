using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the ship launch, a part of the space service: the ship computer's checks and the pending launch it makes, the
/// arrival that enters space mode and saves the ship's position, the poll that expires a jump that never starts, the target
/// cleared on leaving an area, the ship clone left at logout, the emergency exit that tows an empty ship back, and the reload
/// adoption that restarts each carried launch's poll. The engine is a fake, the database is in memory, and the stay part and the
/// other services are scripted.
/// </summary>
[TestFixture]
public class SpaceLaunchServiceTests
{
    private const uint ObjectInvalid = 0x7F000000;
    private const uint Pilot = 101;
    private const uint Crewmate = 102;
    private const uint Dm = 103;
    private const uint Clone = 132;
    private const uint Computer = 141;
    private const uint Interior = 201;
    private const uint SpaceArea = 202;
    private const uint Elsewhere = 203;
    private const string PilotShip = "ship-pilot";
    private const string PilotProperty = "property-pilot";

    private static readonly FieldInfo PendingField =
        typeof(SpaceLaunchService).GetField("_pendingShipLaunches", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private FakeNWScript _engine = null!;
    private FakeAreaPlugin _areas = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private readonly Dictionary<uint, uint> _areaOf = new();
    private readonly HashSet<uint> _gone = new();
    private readonly Dictionary<string, uint> _clones = new();
    private readonly HashSet<uint> _inSpace = new();
    private bool _canPilot;
    private uint _destination;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _target = null!;
    private ScriptedProxy _entry = null!;
    private ScriptedProxy _exit = null!;
    private SpaceLaunchService _launch = null!;

    [SetUp]
    public void SetUp()
    {
        _areaOf.Clear();
        _gone.Clear();
        _clones.Clear();
        _inSpace.Clear();
        _canPilot = true;
        _destination = SpaceArea;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or ObjectInvalid) && !_gone.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! is Pilot or Crewmate or Dm);
        _engine.SetReturnHandler("GetIsDM", args => (uint)args[0]! == Dm);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _engine.SetReturnHandler("GetArea", args => _areaOf.TryGetValue((uint)args[0]!, out var area) ? area : Interior);
        _engine.SetReturnHandler("GetLocation", args => EngineStructures.Create<Location>((nint)(uint)args[0]!));
        _engine.SetReturn("GetAreaFromLocation", Interior);
        _engine.SetReturn("OBJECT_SELF", Computer);
        _engine.SetReturn("GetLastUsedBy", Pilot);
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _areas = new FakeAreaPlugin();
        _areas.SetReturn("GetNumberOfPlayersInArea", 1);
        _scopes.Add(AreaPluginRuntime.Override(_areas));

        var permission = new WorldPropertyPermission { Id = "permission-pilot", PropertyId = PilotProperty, PlayerId = $"uuid-{Pilot}" };
        permission.Permissions[PropertyPermissionType.PilotShip] = true;
        var property = new WorldProperty { Id = PilotProperty };
        property.Positions[PropertyLocationType.SpacePosition] = new PropertyLocation { AreaResref = "space_probe", X = 10f, Y = 20f, Orientation = 90f };
        _db = new InMemoryDBService()
            .With(new Player($"uuid-{Pilot}") { ActiveShipId = PilotShip })
            .With(new PlayerShip { Id = PilotShip, PropertyId = PilotProperty, Status = new ShipStatus { Shield = 30, Hull = 40 } })
            .With(permission)
            .With(property);

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("IsPlayerInSpaceMode", args => _inSpace.Contains((uint)args[0]!))
            .On("CanPlayerUseShip", _ => _canPilot)
            .On("get_ShipClones", _ => _clones)
            .On("get_PlayersInSpace", _ => _inSpace);
        var target = ScriptedProxy.Create<ISpaceTargetService>(out _target);
        _target.On("ClearCurrentTarget", _ => null);
        var entry = ScriptedProxy.Create<ISpaceEntryService>(out _entry);
        _entry.On("EnterSpaceMode", args => _inSpace.Add((uint)args[0]!));
        var exit = ScriptedProxy.Create<ISpaceExitService>(out _exit);
        _exit.On("CloneShip", _ => null);
        var area = ScriptedProxy.Create<IAreaService>(out var scriptedArea);
        scriptedArea.On("GetAreaByResref", _ => _destination);
        var propertyService = ScriptedProxy.Create<IPropertyService>(out var scriptedProperty);
        scriptedProperty.On("GetPropertyId", _ => PilotProperty);

        _launch = new SpaceLaunchService(area, _db, propertyService, space, entry, exit, target);
    }

    [TearDown]
    public void TearDown()
    {
        // A launch's poll is on the shared scheduler; with the launch gone it ends at its first line, whoever runs it.
        Pending(_launch).Clear();
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    // ---- the ship computer

    [Test]
    public void UseShipComputer_ReservesTheShipAndJumpsThePilotToItsSpacePosition()
    {
        _launch.UseShipComputer();

        var launch = Pending(_launch).Should().ContainKey(Pilot).WhoseValue;
        (launch.PlayerId, launch.ShipId, launch.SpaceArea, launch.HasDeparted).Should().Be(($"uuid-{Pilot}", PilotShip, SpaceArea, false));
        launch.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddSeconds(30), TimeSpan.FromSeconds(5));
        _engine.CallsTo("Location").Should().ContainSingle().Which.Arguments[0].Should().Be(SpaceArea);
        _engine.CallsTo("AssignCommand").Should().ContainSingle().Which.Arguments[0].Should().Be(Pilot);
        _engine.CountOf("SendMessageToPC").Should().Be(0);
        _inSpace.Should().BeEmpty("space mode waits for the arrival");
    }

    [TestCase("permission", "You do not have permission to pilot this starship.")]
    [TestCase("ship", "ERROR: Could not locate ship. Notify an admin.")]
    [TestCase("controls", "This ship's controls are in use.")]
    [TestCase("ability", "You do not have the ability to pilot this ship.")]
    [TestCase("destination", "Unable to locate this starship's space destination. Notify an admin.")]
    [TestCase("area", "This starship's space destination is unavailable. Notify an admin.")]
    public void UseShipComputer_RefusesEachLaunchWithItsMessage(string refusal, string message)
    {
        switch (refusal)
        {
            case "permission":
                _db.Get<WorldPropertyPermission>("permission-pilot").Permissions[PropertyPermissionType.PilotShip] = false;
                break;
            case "ship":
                _db.Delete<PlayerShip>(PilotShip);
                break;
            case "controls":
                _clones[PilotShip] = ObjectInvalid;
                break;
            case "ability":
                _canPilot = false;
                break;
            case "destination":
                _db.Get<WorldProperty>(PilotProperty).Positions.Clear();
                break;
            case "area":
                _destination = ObjectInvalid;
                break;
        }

        _launch.UseShipComputer();

        var sent = _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Subject;
        sent.Arguments[0].Should().Be(Pilot);
        ((string)sent.Arguments[1]!).Should().Contain(message);
        Pending(_launch).Should().BeEmpty();
        _engine.CountOf("AssignCommand").Should().Be(0);
    }

    [Test]
    public void UseShipComputer_RefusesAShipAnotherPlayerIsLaunching()
    {
        Pending(_launch)[Crewmate] = new PendingShipLaunch { PlayerId = $"uuid-{Crewmate}", ShipId = PilotShip, SpaceArea = SpaceArea };

        _launch.UseShipComputer();

        ((string)_engine.CallsTo("SendMessageToPC").Should().ContainSingle().Subject.Arguments[1]!)
            .Should().Contain("This ship's controls are in use.");
        Pending(_launch).Should().ContainKey(Crewmate).And.NotContainKey(Pilot);
    }

    [Test]
    public void UseShipComputer_DoesNothingForAPilotInSpaceOrAJumpUnderWay()
    {
        _inSpace.Add(Pilot);
        _launch.UseShipComputer();
        _inSpace.Clear();
        var underWay = new PendingShipLaunch { PlayerId = $"uuid-{Pilot}", ShipId = PilotShip, SpaceArea = SpaceArea, HasDeparted = true };
        Pending(_launch)[Pilot] = underWay;
        _launch.UseShipComputer();

        Pending(_launch)[Pilot].Should().BeSameAs(underWay, "a jump under way keeps its request and return location");
        _engine.CountOf("SendMessageToPC").Should().Be(0);
        _engine.CountOf("AssignCommand").Should().Be(0);
    }

    [Test]
    public void UseShipComputer_ReplacesAJumpCanceledInside()
    {
        var canceled = new PendingShipLaunch { PlayerId = $"uuid-{Pilot}", ShipId = PilotShip, SpaceArea = SpaceArea };
        Pending(_launch)[Pilot] = canceled;

        _launch.UseShipComputer();

        Pending(_launch)[Pilot].Should().NotBeSameAs(canceled);
        _engine.CountOf("AssignCommand").Should().Be(1);
    }

    // ---- arrival and the saved position

    [Test]
    public void UpdateSpacePosition_CompletesAPendingLaunchOnArrivalAndSavesTheShipsPosition()
    {
        _launch.UseShipComputer();
        _areaOf[Pilot] = SpaceArea;
        _engine.SetReturn("GetEnteringObject", Pilot);
        _engine.SetReturn("GetResRef", "space_probe");
        _engine.SetReturn("GetPosition", new System.Numerics.Vector3(1f, 2f, 3f));
        _engine.SetReturn("GetFacing", 45f);

        _launch.UpdateSpacePosition();

        _entry.Calls.Should().ContainSingle(call => call.Member == "EnterSpaceMode")
            .Which.Arguments.Take(2).Should().Equal(Pilot, PilotShip);
        _engine.CallsTo("SetLocalBool").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_INSTANCE_LOCATION_SET", true);
        _engine.CallsTo("SetLocalLocation").Should().ContainSingle().Which.Arguments[1].Should().Be("SPACE_INSTANCE_LOCATION");
        var position = _db.Get<WorldProperty>(PilotProperty).Positions[PropertyLocationType.CurrentPosition];
        (position.AreaResref, position.X, position.Y, position.Z, position.Orientation).Should().Be(("space_probe", 1f, 2f, 3f, 45f));
        _db.Saved.Should().ContainSingle().Which.Should().BeOfType<WorldProperty>();
        Pending(_launch).Should().BeEmpty();
    }

    [Test]
    public void UpdateSpacePosition_LeavesAPilotOutsideItsDestinationOnFoot()
    {
        _launch.UseShipComputer();
        _areaOf[Pilot] = Elsewhere;
        _engine.SetReturn("GetEnteringObject", Pilot);

        _launch.UpdateSpacePosition();

        _entry.Calls.Should().NotContain(call => call.Member == "EnterSpaceMode");
        _db.Saved.Should().BeEmpty("only a pilot in space has a position to save");
        Pending(_launch).Should().ContainKey(Pilot, "the poll decides what becomes of a launch that went elsewhere");
    }

    // ---- the poll

    [Test]
    public void CheckShipLaunch_ExpiresAJumpThatNeverStartsWithItsMessage()
    {
        var launch = Pend(expiresAt: DateTime.UtcNow.AddSeconds(-1));

        Check(launch);

        Pending(_launch).Should().BeEmpty();
        ((string)_engine.CallsTo("SendMessageToPC").Should().ContainSingle().Subject.Arguments[1]!)
            .Should().Contain("Unable to reach this starship's space destination. Please try again or notify an admin.");
    }

    [Test]
    public void CheckShipLaunch_KeepsWaitingForAJumpUnderWayOrNotYetDue()
    {
        var waiting = Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        Check(waiting);
        var departed = Pend(expiresAt: DateTime.UtcNow.AddSeconds(-1), departed: true);
        Check(departed);

        Pending(_launch)[Pilot].Should().BeSameAs(departed, "a pilot already loading the space area keeps the reservation");
        _engine.CountOf("SendMessageToPC").Should().Be(0);
    }

    [TestCase("gone")]
    [TestCase("dead")]
    [TestCase("elsewhere")]
    public void CheckShipLaunch_DropsALaunchWhosePilotLeftDiedOrWentElsewhereSilently(string what)
    {
        var launch = Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        if (what == "gone") _gone.Add(Pilot);
        if (what == "dead") _engine.SetReturn("GetIsDead", true);
        if (what == "elsewhere") _areaOf[Pilot] = Elsewhere;

        Check(launch);

        Pending(_launch).Should().BeEmpty();
        _engine.CountOf("SendMessageToPC").Should().Be(0);
        _entry.Calls.Should().NotContain(call => call.Member == "EnterSpaceMode");
    }

    [Test]
    public void CheckShipLaunch_EntersSpaceModeForAPilotAlreadyInTheSpaceArea()
    {
        var launch = Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        _areaOf[Pilot] = SpaceArea;

        Check(launch);

        _entry.Calls.Should().ContainSingle(call => call.Member == "EnterSpaceMode");
        _db.Get<WorldProperty>(PilotProperty).Positions.Should().ContainKey(PropertyLocationType.CurrentPosition);
        Pending(_launch).Should().BeEmpty();
    }

    [Test]
    public void CheckShipLaunch_IgnoresALaunchTheControlsReplaced()
    {
        var replaced = Pend(expiresAt: DateTime.UtcNow.AddSeconds(-1));
        var current = Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));

        Check(replaced);

        Pending(_launch)[Pilot].Should().BeSameAs(current);
        _engine.CountOf("SendMessageToPC").Should().Be(0);
    }

    // ---- leaving an area and the server

    [Test]
    public void ClearTargetOnAreaExit_MarksAJumpDepartedWhenThePilotLeavesTheInteriorAndClearsTheTarget()
    {
        var launch = Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        _engine.SetReturn("GetExitingObject", Pilot);
        _engine.SetReturn("OBJECT_SELF", Interior);

        _launch.ClearTargetOnAreaExit();

        launch.HasDeparted.Should().BeTrue();
        _target.Calls.Should().ContainSingle(call => call.Member == "ClearCurrentTarget").Which.Arguments.Should().Equal(Pilot);
    }

    [Test]
    public void ClearTargetOnAreaExit_LeavesADmAndAJumpFromAnotherAreaAlone()
    {
        var launch = Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        _engine.SetReturn("OBJECT_SELF", Elsewhere);
        _engine.SetReturn("GetExitingObject", Pilot);
        _launch.ClearTargetOnAreaExit();
        _engine.SetReturn("GetExitingObject", Dm);
        _launch.ClearTargetOnAreaExit();

        launch.HasDeparted.Should().BeFalse("the pilot left another area, not the ship's interior");
        _target.Calls.Where(call => call.Member == "ClearCurrentTarget").Select(call => (uint)call.Arguments[0]!).Should().Equal(Pilot);
    }

    [Test]
    public void ExitServer_ForgetsTheLaunchAndLeavesTheShipCloneForAPilotInSpace()
    {
        Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        _inSpace.Add(Pilot);
        _engine.SetReturn("GetExitingObject", Pilot);

        _launch.ExitServer();

        Pending(_launch).Should().BeEmpty();
        _exit.Calls.Should().ContainSingle(call => call.Member == "CloneShip").Which.Arguments.Should().Equal(Pilot);
        _inSpace.Should().BeEmpty();
    }

    [Test]
    public void ExitServer_OnlyForgetsTheLaunchOfAPlayerOnFoot()
    {
        Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        _engine.SetReturn("GetExitingObject", Pilot);

        _launch.ExitServer();

        Pending(_launch).Should().BeEmpty();
        _exit.Calls.Should().NotContain(call => call.Member == "CloneShip");
    }

    // ---- the emergency exit

    [Test]
    public void PerformEmergencyExit_TowsAnEmptyShipLostInSpaceBackToItsDock()
    {
        var property = _db.Get<WorldProperty>(PilotProperty);
        property.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation { AreaResref = "space_probe" };
        property.Positions[PropertyLocationType.DockPosition] = new PropertyLocation { AreaResref = "dock_probe" };
        _clones[PilotShip] = Clone;

        _launch.PerformEmergencyExit(Interior);

        property.Positions.Should().NotContainKey(PropertyLocationType.CurrentPosition).And.ContainKey(PropertyLocationType.DockPosition);
        var status = _db.Get<PlayerShip>(PilotShip).Status;
        (status.Shield, status.Hull).Should().Be((0, 1));
        _db.Saved.Should().HaveCount(2);
        _clones.Should().BeEmpty();
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(Clone);
    }

    [TestCase("piloted")]
    [TestCase("launching")]
    [TestCase("crewed")]
    public void PerformEmergencyExit_LeavesAShipSomeonePilotsOrStillAboard(string why)
    {
        _db.Get<WorldProperty>(PilotProperty).Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation { AreaResref = "space_probe" };
        _clones[PilotShip] = why == "piloted" ? ObjectInvalid : Clone;
        if (why == "launching")
            Pending(_launch)[Crewmate] = new PendingShipLaunch { PlayerId = $"uuid-{Crewmate}", ShipId = PilotShip, SpaceArea = SpaceArea };
        if (why == "crewed")
            _areas.SetReturn("GetNumberOfPlayersInArea", 2);

        _launch.PerformEmergencyExit(Interior);

        _db.Saved.Should().BeEmpty();
        _clones.Should().ContainKey(PilotShip);
        _engine.CountOf("DestroyObject").Should().Be(0);
    }

    [Test]
    public void PerformEmergencyExit_IgnoresAnAreaThatIsNoShip()
    {
        _db.Delete<PlayerShip>(PilotShip);

        _launch.PerformEmergencyExit(Interior);

        _db.Saved.Should().BeEmpty();
        _engine.CountOf("DestroyObject").Should().Be(0);
    }

    // ---- death and hot reload

    [Test]
    public void ForgetPendingLaunch_DropsThePlayersLaunchAndNoOther()
    {
        Pend(expiresAt: DateTime.UtcNow.AddSeconds(30));
        Pending(_launch)[Crewmate] = new PendingShipLaunch { PlayerId = $"uuid-{Crewmate}", ShipId = "ship-crewmate", SpaceArea = SpaceArea };

        _launch.ForgetPendingLaunch(Pilot);
        _launch.ForgetPendingLaunch(Dm);

        Pending(_launch).Keys.Should().Equal(Crewmate);
    }

    [Test]
    public void A_reload_restarts_the_poll_of_every_carried_launch_whose_closure_it_dropped()
    {
        var space = new LaunchRecordingSpace();
        var first = new PendingShipLaunch { PlayerId = "first", ShipId = "ship-1", SpaceArea = 4001 };
        var second = new PendingShipLaunch { PlayerId = "second", ShipId = "ship-2", SpaceArea = 4002, HasDeparted = true };
        var launches = Pending(space);
        launches[11] = first;
        launches[12] = second;

        space.OnCarriedStateAdopted();

        space.Checks.Should().BeEquivalentTo(new[] { (11u, first), (12u, second) },
            "a pilot already loading the space area still enters space mode when they arrive");
    }

    private static Dictionary<uint, PendingShipLaunch> Pending(SpaceLaunchService launch) =>
        (Dictionary<uint, PendingShipLaunch>)PendingField.GetValue(launch)!;

    private PendingShipLaunch Pend(DateTime expiresAt, bool departed = false)
    {
        var launch = new PendingShipLaunch
        {
            PlayerId = $"uuid-{Pilot}",
            ShipId = PilotShip,
            SpaceArea = SpaceArea,
            PilotLocation = EngineStructures.Create<Location>((nint)Pilot),
            ExpiresAt = expiresAt,
            HasDeparted = departed
        };
        Pending(_launch)[Pilot] = launch;
        return launch;
    }

    private void Check(PendingShipLaunch launch) =>
        typeof(SpaceLaunchService).GetMethod("CheckShipLaunch", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(_launch, new object[] { Pilot, launch });

    private sealed class LaunchRecordingSpace : SpaceLaunchService
    {
        public LaunchRecordingSpace()
            : base(area: null!, db: null!, property: null!, space: null!, entry: null!, exit: null!, target: null!)
        {
        }

        public List<(uint Player, PendingShipLaunch Launch)> Checks { get; } = new();

        protected override void ScheduleShipLaunchCheck(uint player, PendingShipLaunch launch) => Checks.Add((player, launch));
    }
}
