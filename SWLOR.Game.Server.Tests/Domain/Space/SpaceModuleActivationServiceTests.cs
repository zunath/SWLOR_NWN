using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the ship module activation, a part of the space service: a module that passes its checks runs its code,
/// starts its own and the global recast, takes the capacitor (less the Energy Management perk's share) and saves the ship
/// status of a player activator and a player target; a module short of capacitor, still recasting or out of range is refused
/// with a message. The engine is a fake, the database is in memory, and the stay part and the perk service are scripted.
/// </summary>
[TestFixture]
public class SpaceModuleActivationServiceTests
{
    private const uint Pilot = 101;
    private const uint Wingmate = 102;
    private const uint Raider = 111;
    private const string PilotShip = "ship-pilot";
    private const string WingmateShip = "ship-wingmate";
    private const FeatType Feat = FeatType.ShipModule1;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private InMemoryDBService _db = null!;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _targetProxy = null!;
    private ScriptedProxy _recast = null!;
    private readonly Dictionary<uint, ShipStatus> _ships = new();
    private readonly List<(uint Activator, ShipStatus Status, uint Target, ShipStatus TargetStatus, int Bonus)> _fired = new();
    private ShipModuleFeat _slot = null!;
    private ShipModuleDetail _detail = null!;
    private ShipStatus.ShipStatusModule _module = null!;
    private ShipStatus _pilot = null!;
    private uint _target;
    private SpaceModuleActivationService _activation = null!;

    [SetUp]
    public void SetUp()
    {
        _ships.Clear();
        _fired.Clear();
        _target = Raider;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Pilot or Wingmate or Raider);
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! is Pilot or Wingmate);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _engine.SetReturn("GetObjectType", ObjectType.Creature);
        _engine.SetReturn("GetIsEnemy", true);
        _engine.SetReturn("GetDistanceBetween", 5f);
        _scope = NWScriptRuntime.Override(_engine);

        _db = new InMemoryDBService()
            .With(new Player($"uuid-{Pilot}") { ActiveShipId = PilotShip })
            .With(new PlayerShip { Id = PilotShip, PropertyId = "property-pilot", Status = new ShipStatus() })
            .With(new Player($"uuid-{Wingmate}") { ActiveShipId = WingmateShip })
            .With(new PlayerShip { Id = WingmateShip, PropertyId = "property-wingmate", Status = new ShipStatus() });

        _module = new ShipStatus.ShipStatusModule { ItemTag = "test_laser", ModuleBonus = 2 };
        _pilot = _ships[Pilot] = new ShipStatus { Capacitor = 50 };
        _pilot.HighPowerModules[1] = _module;
        _ships[Raider] = new ShipStatus { Shield = 10, Hull = 20 };

        _slot = new ShipModuleFeat("High Slot 1", 0, 0, "shipmod_h1");
        _detail = new ShipModuleDetail
        {
            Type = ShipModuleType.CombatLaser,
            ValidTargetTypes = new HashSet<ObjectType> { ObjectType.Creature },
            CalculateCapacitorAction = (_, _, _) => 10,
            CalculateRecastAction = (_, _, _) => 6f,
            ModuleMaxDistanceAction = (_, _, _, _, _) => 20f,
            ModuleActivatedAction = (activator, status, target, targetStatus, bonus) =>
                _fired.Add((activator, status, target, targetStatus, bonus)),
        };

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("get_ShipModuleFeats", _ => new Dictionary<FeatType, ShipModuleFeat> { [Feat] = _slot })
            .On("GetShipStatus", args => _ships.TryGetValue((uint)args[0]!, out var status) ? status : null)
            .On("GetFeatSlotNumber", _ => 1)
            .On("GetShipModuleDetailByItemTag", _ => _detail)
            .On("IsOffensiveShipModule", _ => true);
        var target = ScriptedProxy.Create<ISpaceTargetService>(out _targetProxy);
        _targetProxy.On("GetCurrentTarget", _ => (_target, _ships.TryGetValue(_target, out var status) ? status : null));
        var recast = ScriptedProxy.Create<ISpaceModuleRecastService>(out _recast);
        _recast.On("ApplyShipModuleRecast", _ => null);
        var perk = ScriptedProxy.Create<IPerkService>(out var scriptedPerk);
        scriptedPerk.On("GetPerkLevel", args => (PerkType)args[1]! == PerkType.EnergyManagement ? 1 : 0);

        _activation = new SpaceModuleActivationService(_db, perk, space, target, recast);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [Test]
    public void ActivateShipModule_FiresAModuleThatPassesItsChecks()
    {
        var before = DateTime.UtcNow;

        _activation.ActivateShipModule(Pilot, Feat);

        var after = DateTime.UtcNow;
        _fired.Should().ContainSingle().Which.Should().Be((Pilot, _pilot, Raider, _ships[Raider], 2));
        _pilot.Capacitor.Should().Be(42, "Energy Management 1 takes a fifth off the 10 capacitor");
        _module.RecastStartedAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        _module.RecastTime.Should().Be(_module.RecastStartedAt.AddSeconds(6));
        _pilot.GlobalRecast.Should().Be(_module.RecastStartedAt.AddSeconds(2));
        _db.Get<PlayerShip>(PilotShip).Status.Should().BeSameAs(_pilot);
        _recast.Calls.Where(call => call.Member == "ApplyShipModuleRecast").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Pilot, _slot, _module, _pilot);
        _engine.CallsTo("ExecuteScript").Select(call => ((string)call.Arguments[0]!, (uint)call.Arguments[1]!))
            .Should().Equal(("pc_target_upd", Pilot));
        _engine.CountOf("SendMessageToPC").Should().Be(0);
    }

    [Test]
    public void ActivateShipModule_SavesAPlayerTargetsShip()
    {
        var wingmate = _ships[Wingmate] = new ShipStatus { Shield = 30, Hull = 40 };
        _target = Wingmate;

        _activation.ActivateShipModule(Pilot, Feat);

        _fired.Should().ContainSingle();
        _db.Get<PlayerShip>(WingmateShip).Status.Should().BeSameAs(wingmate);
        _engine.CallsTo("ExecuteScript").Select(call => ((string)call.Arguments[0]!, (uint)call.Arguments[1]!))
            .Should().Equal(("pc_target_upd", Pilot), ("pc_target_upd", Wingmate));
    }

    [Test]
    public void ActivateShipModule_RefusesWithoutEnoughCapacitor()
    {
        _pilot.Capacitor = 7;

        _activation.ActivateShipModule(Pilot, Feat);

        Refusal().Should().Be("Your ship does not have enough capacitor to use that module. (Required: 8)");
        _pilot.Capacitor.Should().Be(7);
    }

    [Test]
    public void ActivateShipModule_RefusesAModuleThatIsStillRecasting()
    {
        _module.RecastTime = DateTime.UtcNow.AddMinutes(1);

        _activation.ActivateShipModule(Pilot, Feat);

        Refusal().Should().Be("That module is not ready.");
    }

    [Test]
    public void ActivateShipModule_WaitsOutTheGlobalRecastSilently()
    {
        _pilot.GlobalRecast = DateTime.UtcNow.AddMinutes(1);

        _activation.ActivateShipModule(Pilot, Feat);

        _fired.Should().BeEmpty();
        _engine.CountOf("SendMessageToPC").Should().Be(0);
        _pilot.Capacitor.Should().Be(50);
    }

    [Test]
    public void ActivateShipModule_RefusesATargetOutOfRange()
    {
        _engine.SetReturn("GetDistanceBetween", 25f);

        _activation.ActivateShipModule(Pilot, Feat);

        Refusal().Should().Be("Target is too far away. Maximum distance: 20 meters.");
    }

    [Test]
    public void ActivateShipModule_RefusesWhenNothingIsTargeted()
    {
        _target = 0x7F000000;
        _engine.SetReturnHandler("GetObjectType", args => (uint)args[0]! == _target ? (ObjectType)0 : ObjectType.Creature);

        _activation.ActivateShipModule(Pilot, Feat);

        Refusal().Should().Be("This module cannot be used on that target type.");
    }

    [Test]
    public void ActivateShipModule_IgnoresAFeatThatIsNotAShipModule()
    {
        _activation.ActivateShipModule(Pilot, FeatType.ShipModule2);

        _space.Calls.Select(call => call.Member).Should().Equal("get_ShipModuleFeats");
        _fired.Should().BeEmpty();
    }

    // The one message the activator read, after which nothing fired and no capacitor was taken.
    private string Refusal()
    {
        _fired.Should().BeEmpty();
        return _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Which.Arguments[1].Should().BeOfType<string>().Subject;
    }
}
