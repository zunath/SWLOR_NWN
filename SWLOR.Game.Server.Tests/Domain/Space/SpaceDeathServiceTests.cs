using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of a ship's destruction, a part of the space service: the pilot's pending launch is forgotten; a pilot in space
/// explodes and loses every fitted module, the ship is left at 1 hull and towed back to its dock, the pilot leaves space mode
/// (target, appearance, movement, enmity, module feats, hot bar, module recasts, the pilot registries) and everyone aboard the
/// ship's interior dies. The engine and the NWNX plugins are fakes, the database is in memory, and the stay part, the launch part
/// and the other services are scripted.
/// </summary>
[TestFixture]
public class SpaceDeathServiceTests
{
    private const uint Pilot = 101;
    private const uint Crewmate = 102;
    private const uint Raider = 111;
    private const uint Interior = 201;
    private const string PilotShip = "ship-pilot";
    private const string PilotProperty = "property-pilot";
    private const string Laser = "probe_laser";
    private const string Repairer = "probe_repairer";

    private FakeNWScript _engine = null!;
    private FakeCreaturePlugin _creatures = null!;
    private FakePlayerPlugin _players = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private readonly HashSet<uint> _inSpace = new();
    private readonly Dictionary<string, uint> _clones = new();
    private readonly List<string> _unequipped = new();
    private readonly Dictionary<FeatType, ShipModuleFeat> _feats = ShipModuleFeat.GetAll();
    private PropertyInstance _instance;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _target = null!;
    private ScriptedProxy _recast = null!;
    private ScriptedProxy _launch = null!;
    private ScriptedProxy _appearance = null!;
    private ScriptedProxy _creatureStat = null!;
    private ScriptedProxy _enmityChange = null!;
    private SpaceDeathService _death = null!;

    [SetUp]
    public void SetUp()
    {
        _inSpace.Clear();
        _clones.Clear();
        _unequipped.Clear();
        _instance = null;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or 0x7F000000));
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! is Pilot or Crewmate);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _creatures = new FakeCreaturePlugin();
        _creatures.SetReturn("DeserializeQuickbar", true);
        _creatures.SetReturn("SerializeQuickbar", "fresh-hotbar");
        _scopes.Add(CreaturePluginRuntime.Override(_creatures));
        _players = new FakePlayerPlugin();
        _scopes.Add(PlayerPluginRuntime.Override(_players));
        _scopes.Add(ObjectPluginRuntime.Override(new FakeObjectPlugin()));

        var status = new ShipStatus { ItemTag = "probe_ship", Shield = 12, Hull = 30 };
        status.HighPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Laser, SerializedItem = "laser-item", ModuleBonus = 2 };
        status.LowPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Repairer, SerializedItem = "repairer-item", ModuleBonus = 3 };
        var ship = new PlayerShip { Id = PilotShip, PropertyId = PilotProperty, Status = status };
        ship.PlayerHotBars["uuid-101"] = "ship-hotbar";
        var property = new WorldProperty { Id = PilotProperty };
        property.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation { AreaResref = "space_probe" };
        property.Positions[PropertyLocationType.DockPosition] = new PropertyLocation { AreaResref = "dock_probe" };
        _db = new InMemoryDBService()
            .With(new Player($"uuid-{Pilot}") { ActiveShipId = PilotShip, SerializedHotBar = "pilot-hotbar" })
            .With(new Player($"uuid-{Crewmate}"))
            .With(ship)
            .With(property);

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("IsPlayerInSpaceMode", args => _inSpace.Contains((uint)args[0]!))
            .On("GetShipModuleDetailByItemTag", args => Module((string)args[0]!))
            .On("get_ShipModuleFeats", _ => _feats)
            .On("get_ShipClones", _ => _clones)
            .On("get_PlayersInSpace", _ => _inSpace);
        var target = ScriptedProxy.Create<ISpaceTargetService>(out _target);
        _target.On("ClearCurrentTarget", _ => null);
        var recast = ScriptedProxy.Create<ISpaceModuleRecastService>(out _recast);
        _recast.On("ClearShipModuleRecasts", _ => null);
        var appearance = ScriptedProxy.Create<ISpacePilotAppearanceService>(out _appearance);
        _appearance.On("RestoreCharacterAppearance", _ => null)
            .On("DestroyPilotClone", _ => null);
        var launch = ScriptedProxy.Create<ISpaceLaunchService>(out _launch);
        _launch.On("ForgetPendingLaunch", _ => null);
        var creatureStat = ScriptedProxy.Create<ICreatureStatService>(out _creatureStat);
        _creatureStat.On("ApplyCreatureMovementRate", _ => null);
        var enmityChange = ScriptedProxy.Create<IEnmityChangeService>(out _enmityChange);
        _enmityChange.On("RemoveCreatureEnmity", _ => null);
        var propertyService = ScriptedProxy.Create<IPropertyService>(out var scriptedProperty);
        scriptedProperty.On("TryGetLoadedInstance", args =>
        {
            args[1] = _instance;
            return _instance != null;
        });

        _death = new SpaceDeathService(creatureStat, _db, enmityChange, propertyService, space, launch, appearance, target, recast);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    [Test]
    public void ApplyDeath_OfAPlayerOnFootOnlyForgetsTheirPendingLaunch()
    {
        _death.ApplyDeath(Crewmate);

        _launch.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Crewmate);
        _space.Calls.Select(call => call.Member).Should().Equal("IsPlayerInSpaceMode");
        _engine.CountOf("ApplyEffectToObject").Should().Be(0);
        _db.Saved.Should().BeEmpty();
    }

    [Test]
    public void ApplyDeath_FromTheDeathEventReadsThePlayerWhoDied()
    {
        _engine.SetReturn("GetLastPlayerDied", Crewmate);

        _death.ApplyDeath();

        _launch.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Crewmate);
    }

    [Test]
    public void ApplyDeath_OfAShipThatIsNoPlayersOnlyExplodes()
    {
        _inSpace.Add(Raider);

        _death.ApplyDeath(Raider);

        _engine.CountOf("ApplyEffectToObject").Should().Be(1, "the fireball");
        _db.Saved.Should().BeEmpty();
        _target.Calls.Should().BeEmpty();
    }

    [Test]
    public void ApplyDeath_StripsThePilotsShipAndTowsItBackToItsDock()
    {
        InSpace();

        _death.ApplyDeath(Pilot);

        var ship = _db.Get<PlayerShip>(PilotShip);
        ship.Status.HighPowerModules.Should().BeEmpty();
        ship.Status.LowPowerModules.Should().BeEmpty();
        ship.PlayerHotBars.Should().BeEmpty();
        (ship.Status.Shield, ship.Status.Hull).Should().Be((0, 1));
        _unequipped.Should().Equal($"{Laser}:2", $"{Repairer}:3");
        var property = _db.Get<WorldProperty>(PilotProperty);
        property.Positions.Should().NotContainKey(PropertyLocationType.CurrentPosition).And.ContainKey(PropertyLocationType.DockPosition);
        var player = _db.Get<Player>($"uuid-{Pilot}");
        player.ActiveShipId.Should().Be(Guid.Empty.ToString());
        _db.Saved.Should().Equal(property, ship, player);
        _launch.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
    }

    [Test]
    public void ApplyDeath_TakesThePilotOutOfSpaceMode()
    {
        InSpace();
        _clones["ship-other"] = 4001;

        _death.ApplyDeath(Pilot);

        var player = _db.Get<Player>($"uuid-{Pilot}");
        _space.Calls.Select(call => call.Member).Where(member => !member.StartsWith("get_") && member != "GetShipModuleDetailByItemTag")
            .Should().Equal("IsPlayerInSpaceMode");
        _target.Calls.Select(call => call.Member).Should().Equal("ClearCurrentTarget");
        _recast.Calls.Select(call => call.Member).Should().Equal("ClearShipModuleRecasts");
        _appearance.Calls.Select(call => call.Member).Should().Equal("RestoreCharacterAppearance", "DestroyPilotClone");
        _appearance.Calls.Single(call => call.Member == "RestoreCharacterAppearance").Arguments.Should().Equal(Pilot, player);
        _recast.Calls.Single(call => call.Member == "ClearShipModuleRecasts").Arguments.Should().Equal(Pilot, player);
        _creatureStat.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
        _enmityChange.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
        _creatures.CallsTo("RemoveFeat").Select(call => (FeatType)call.Arguments[1]!).Should().BeEquivalentTo(_feats.Keys);
        _creatures.CallsTo("DeserializeQuickbar").Should().ContainSingle().Which.Arguments[1].Should().Be("pilot-hotbar");
        _players.CountOf("SetQuickBarSlot").Should().Be(0, "the saved hot bar loaded");
        _clones.Should().Equal(new Dictionary<string, uint> { ["ship-other"] = 4001 });
        _inSpace.Should().BeEmpty();
        _engine.CallsTo("ExecuteScript").Should().ContainSingle().Which.Arguments.Should().Equal("space_exit", Pilot);
        _engine.CallsTo("DeleteLocalBool").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_INSTANCE_LOCATION_SET");
    }

    [Test]
    public void ApplyDeath_ClearsAHotBarThatDoesNotLoad()
    {
        InSpace();
        _creatures.SetReturn("DeserializeQuickbar", false);

        _death.ApplyDeath(Pilot);

        _players.CallsTo("SetQuickBarSlot").Select(call => (int)call.Arguments[1]!).Should().Equal(Enumerable.Range(0, 36));
        _db.Get<Player>($"uuid-{Pilot}").SerializedHotBar.Should().Be("fresh-hotbar");
    }

    [Test]
    public void ApplyDeath_KillsEveryoneAboardTheShip()
    {
        InSpace();
        _instance = new PropertyInstance(Interior, PropertyLayoutType.Invalid);
        _instance.Players.Add(Crewmate);

        _death.ApplyDeath(Pilot);

        _engine.CallsTo("ApplyEffectToObject").Select(call => (uint)call.Arguments[2]!).Should().Equal(Pilot, Crewmate, Crewmate);
        _engine.CountOf("EffectDeath").Should().Be(1);
        var floating = _engine.CallsTo("FloatingTextStringOnCreature").Should().ContainSingle().Subject;
        ((string)floating.Arguments[0]!).Should().Contain("The ship has exploded!");
        floating.Arguments[1].Should().Be(Crewmate);
    }

    private void InSpace()
    {
        _inSpace.Add(Pilot);
        _clones[PilotShip] = 0x7F000000;
    }

    private ShipModuleDetail Module(string itemTag) => new()
    {
        ModuleUnequippedAction = (_, bonus) => _unequipped.Add($"{itemTag}:{bonus}")
    };
}
