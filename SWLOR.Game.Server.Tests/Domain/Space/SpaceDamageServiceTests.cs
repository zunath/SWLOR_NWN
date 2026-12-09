using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the ship damage, a part of the space service: damage goes to the shields first and then the hull (or to the hull
/// alone), a ship at zero explodes and its attacker's target clears, a player ship's shield and hull are saved, an NPC ship's are
/// kept in the stay part's registry, and the players near the attacker (and a targeted pilot further away) read the damage
/// message. The engine is a fake, the database is in memory, and the stay part and the other services are scripted.
/// </summary>
[TestFixture]
public class SpaceDamageServiceTests
{
    private const uint Pilot = 101;
    private const uint Raider = 111;
    private const uint Drifter = 131;
    private const string PilotShip = "ship-pilot";

    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _players = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private readonly Dictionary<uint, ShipStatus> _ships = new();
    private readonly Dictionary<uint, ShipStatus> _npcShips = new();
    private ScriptedProxy _space = null!;
    private ScriptedProxy _target = null!;
    private ScriptedProxy _messaging = null!;
    private SpaceDamageService _damage = null!;

    [SetUp]
    public void SetUp()
    {
        _ships.Clear();
        _npcShips.Clear();

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Pilot or Raider);
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! == Pilot);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _engine.SetReturn("GetDistanceBetween", 5f);
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _players = new FakePlayerPlugin();
        _scopes.Add(PlayerPluginRuntime.Override(_players));

        _db = new InMemoryDBService()
            .With(new Player($"uuid-{Pilot}") { ActiveShipId = PilotShip })
            .With(new PlayerShip { Id = PilotShip, PropertyId = "property-pilot", Status = new ShipStatus { Shield = 30, Hull = 40 } });

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("GetShipStatus", args => _ships.TryGetValue((uint)args[0]!, out var status) ? status : null)
            .On("get_NpcShips", _ => _npcShips);
        var target = ScriptedProxy.Create<ISpaceTargetService>(out _target);
        _target.On("ClearCurrentTarget", _ => null);
        var messaging = ScriptedProxy.Create<IMessagingService>(out _messaging);
        _messaging.On("SendMessageNearbyToPlayers", _ => null);
        var playerName = ScriptedProxy.Create<IPlayerNameService>(out var scriptedNames);
        scriptedNames.On("GetDisplayName", args => (uint)args[1]! == Pilot ? "Pilot" : "Raider");
        var property = ScriptedProxy.Create<IPropertyService>(out var scriptedProperty);
        scriptedProperty.On("TryGetLoadedInstance", _ => false);

        _damage = new SpaceDamageService(_db, messaging, playerName, property, space, target);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    [Test]
    public void ApplyShipDamage_TakesTheShieldsFirstThenTheHullAndKeepsTheNpcShipInTheRegistry()
    {
        var raider = _ships[Raider] = new ShipStatus { Shield = 10, Hull = 20 };

        _damage.ApplyShipDamage(Pilot, Raider, 15);

        raider.Shield.Should().Be(0);
        raider.Hull.Should().Be(15);
        _npcShips[Raider].Should().BeSameAs(raider);
        _target.Calls.Should().BeEmpty();
        _engine.CallsTo("ExecuteScript").Select(call => ((string)call.Arguments[0]!, (uint)call.Arguments[1]!))
            .Should().Equal(("pc_target_upd", Pilot));
    }

    [Test]
    public void ApplyShipDamage_TheShieldsCanTakeAllOfIt()
    {
        var raider = _ships[Raider] = new ShipStatus { Shield = 10, Hull = 20 };

        _damage.ApplyShipDamage(Pilot, Raider, 10);

        raider.Shield.Should().Be(0);
        raider.Hull.Should().Be(20, "the shields covered the whole hit");
        _engine.CountOf("ApplyEffectToObject").Should().Be(1, "the shield pulses");
    }

    [Test]
    public void ApplyShipDamage_SavesAPlayerTargetsShieldAndHull()
    {
        var pilot = _ships[Pilot] = new ShipStatus { Shield = 30, Hull = 40 };

        _damage.ApplyShipDamage(Raider, Pilot, 35);

        pilot.Shield.Should().Be(0);
        pilot.Hull.Should().Be(35);
        var saved = _db.Get<PlayerShip>(PilotShip).Status;
        (saved.Shield, saved.Hull).Should().Be((0, 35));
        _engine.CallsTo("ExecuteScript").Select(call => (string)call.Arguments[0]!)
            .Should().Equal("pc_shld_adjusted", "pc_hull_adjusted");
        _npcShips.Should().BeEmpty();
    }

    [Test]
    public void ApplyShipDamage_AtZeroDestroysTheShipAndClearsTheAttackersTarget()
    {
        var raider = _ships[Raider] = new ShipStatus { Shield = 0, Hull = 5 };

        _damage.ApplyShipDamage(Pilot, Raider, 10);

        (raider.Shield, raider.Hull).Should().Be((0, 0));
        _engine.CountOf("DelayCommand").Should().Be(1, "the death effect waits a frame");
        _target.Calls.Where(call => call.Member == "ClearCurrentTarget").Select(call => (uint)call.Arguments[0]!)
            .Should().Equal(Pilot);
        _npcShips.Should().BeEmpty("a destroyed ship is not written back");
    }

    [Test]
    public void ApplyShipDamage_IgnoresNegativeDamageAShiplessTargetAndALeashedShip()
    {
        var raider = _ships[Raider] = new ShipStatus { Shield = 10, Hull = 20 };

        _damage.ApplyShipDamage(Pilot, Raider, -1);
        _damage.ApplyShipDamage(Pilot, Drifter, 10);
        _engine.SetReturn("GetLocalBool", true);
        _damage.ApplyShipDamage(Pilot, Raider, 10);

        (raider.Shield, raider.Hull).Should().Be((10, 20));
        _messaging.Calls.Should().BeEmpty();
    }

    [Test]
    public void ApplyHullDamage_BypassesTheShields()
    {
        var raider = _ships[Raider] = new ShipStatus { Shield = 10, Hull = 20 };

        _damage.ApplyHullDamage(Pilot, Raider, 5);

        (raider.Shield, raider.Hull).Should().Be((10, 15));
        _npcShips[Raider].Should().BeSameAs(raider);
        Message(Pilot).Should().Be("Pilot deals 5 damage directly to hull of Raider.");
    }

    [Test]
    public void ApplyHullDamage_AtZeroDropsTheShieldsAndClearsTheAttackersTarget()
    {
        var raider = _ships[Raider] = new ShipStatus { Shield = 10, Hull = 5 };

        _damage.ApplyHullDamage(Pilot, Raider, 8);

        (raider.Shield, raider.Hull).Should().Be((0, 0));
        _engine.CountOf("AssignCommand").Should().Be(1, "the attacker applies the death");
        _target.Calls.Where(call => call.Member == "ClearCurrentTarget").Select(call => (uint)call.Arguments[0]!)
            .Should().Equal(Pilot);
    }

    [Test]
    public void The_players_near_the_attacker_read_the_damage_message()
    {
        _ships[Raider] = new ShipStatus { Shield = 10, Hull = 20 };

        _damage.ApplyShipDamage(Pilot, Raider, 4);

        _messaging.Calls.Should().ContainSingle().Which.Arguments[2].Should().Be(10f, "the message reaches ten meters");
        Message(Pilot).Should().Be("Pilot deals 4 damage to Raider.");
        _engine.CountOf("SendMessageToPC").Should().Be(0, "nobody is targeted from beyond the range");
    }

    [Test]
    public void A_targeted_pilot_beyond_the_message_range_reads_it_directly()
    {
        _ships[Pilot] = new ShipStatus { Shield = 30, Hull = 40 };
        _engine.SetReturn("GetDistanceBetween", 12f);

        _damage.ApplyShipDamage(Raider, Pilot, 3);

        _engine.CallsTo("SendMessageToPC").Select(call => ((uint)call.Arguments[0]!, (string)call.Arguments[1]!))
            .Should().Equal((Pilot, "Raider deals 3 damage to Pilot."));
    }

    // The message the nearby players read, built for one receiver.
    private string Message(uint receiver)
    {
        var build = (BuildMessageDelegate)_messaging.Calls.Single().Arguments[1]!;
        return build(receiver);
    }
}
