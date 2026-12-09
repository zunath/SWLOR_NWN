using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of a pilot entering space, a part of the space service: the login handler that puts a pilot's module feat texts
/// back and sends them inside the ship, and space mode itself (ground effects removed, the stand-in seated, the ship's
/// appearance, the module feats and the ship's hot bar, the ship clone replaced, the pilot registries). The engine and the NWNX
/// plugins are fakes, the database is in memory, and the stay part, the appearance part, the exit part and the other services
/// are scripted.
/// </summary>
[TestFixture]
public class SpaceEntryServiceTests
{
    private const uint Pilot = 101;
    private const uint Walker = 102;
    private const uint Clone = 4001;
    private const string PilotShip = "ship-pilot";
    private const string Laser = "probe_laser";
    private const string Plating = "probe_plating";
    private const string Repairer = "probe_repairer";

    private FakeNWScript _engine = null!;
    private FakeCreaturePlugin _creatures = null!;
    private FakePlayerPlugin _players = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private readonly HashSet<uint> _inSpace = new();
    private readonly Dictionary<string, uint> _clones = new();
    private readonly Dictionary<FeatType, ShipModuleFeat> _feats = ShipModuleFeat.GetAll();
    private PlayerShip _ship = null!;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _recast = null!;
    private ScriptedProxy _appearance = null!;
    private ScriptedProxy _exit = null!;
    private ScriptedProxy _creatureStat = null!;
    private ScriptedProxy _statusEffect = null!;
    private SpaceEntryService _entry = null!;

    [SetUp]
    public void SetUp()
    {
        _inSpace.Clear();
        _clones.Clear();
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or 0x7F000000));
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! is Pilot or Walker);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _creatures = new FakeCreaturePlugin();
        _creatures.SetReturn("SerializeQuickbar", "fresh-hotbar");
        _scopes.Add(CreaturePluginRuntime.Override(_creatures));
        _players = new FakePlayerPlugin();
        _scopes.Add(PlayerPluginRuntime.Override(_players));

        _ship = new PlayerShip { Id = PilotShip, PropertyId = "property-pilot", Status = new ShipStatus { ItemTag = "probe_ship" } };
        _ship.Status.HighPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Laser };
        _ship.Status.HighPowerModules[2] = new ShipStatus.ShipStatusModule { ItemTag = Plating };
        _ship.Status.LowPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Repairer };
        _db = new InMemoryDBService()
            .With(new Player($"uuid-{Pilot}") { ActiveShipId = Guid.Empty.ToString() })
            .With(new Player($"uuid-{Walker}") { ActiveShipId = Guid.Empty.ToString() })
            .With(_ship);

        var stay = new SpaceService(db: null!);
        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("IsPlayerInSpaceMode", args => _inSpace.Contains((uint)args[0]!))
            .On("IsShipAppearance", args => (AppearanceType)args[0]! == AppearanceType.SWLORDewback)
            .On("GetShipDetailByItemTag", _ => new ShipDetail { Appearance = AppearanceType.SWLORDewback })
            .On("GetShipModuleDetailByItemTag", args => Module((string)args[0]!))
            .On("HighSlotToFeat", args => stay.HighSlotToFeat((int)args[0]!))
            .On("LowSlotToFeat", args => stay.LowSlotToFeat((int)args[0]!))
            .On("get_ShipModuleFeats", _ => _feats)
            .On("get_ShipClones", _ => _clones)
            .On("get_PlayersInSpace", _ => _inSpace);
        var recast = ScriptedProxy.Create<ISpaceModuleRecastService>(out _recast);
        _recast.On("RestoreShipModuleRecasts", _ => null);
        var appearance = ScriptedProxy.Create<ISpacePilotAppearanceService>(out _appearance);
        _appearance.On("ClonePlayerAndSit", _ => null);
        var exit = ScriptedProxy.Create<ISpaceExitService>(out _exit);
        _exit.On("WarpPlayerInsideShip", _ => null);
        var creatureStat = ScriptedProxy.Create<ICreatureStatService>(out _creatureStat);
        _creatureStat.On("ApplyCreatureMovementRate", _ => null);
        var statusEffect = ScriptedProxy.Create<IStatusEffectService>(out _statusEffect);
        _statusEffect.On("RemoveAllStatusEffects", _ => null);

        _entry = new SpaceEntryService(creatureStat, _db, statusEffect, space, appearance, exit, recast);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    private static ShipModuleDetail Module(string itemTag) => new()
    {
        Name = $"{itemTag} name",
        Description = $"{itemTag} description",
        Texture = $"{itemTag}_tex",
        Type = itemTag == Plating ? ShipModuleType.Passive : ShipModuleType.CombatLaser
    };

    private Location PilotSeat => EngineStructures.Create<Location>(77);

    // ---- logging in

    [Test]
    public void EnterServer_PutsAPilotsModuleFeatTextsBackAndSendsThemInsideTheShip()
    {
        _db.Get<Player>($"uuid-{Pilot}").ActiveShipId = PilotShip;
        _inSpace.Add(Pilot);
        _engine.SetReturn("GetEnteringObject", Pilot);

        _entry.EnterServer();

        var laserFeat = _feats[FeatType.ShipModule1];
        var repairerFeat = _feats[FeatType.ShipModule11];
        _players.CallsTo("SetTlkOverride").Select(call => (call.Arguments[1], call.Arguments[2])).Should().Contain(new (object?, object?)[]
        {
            (laserFeat.NameTlkId, $"{laserFeat.SlotName}:{Laser} name"),
            (laserFeat.DescriptionTlkId, $"{Laser} description"),
            (repairerFeat.NameTlkId, $"{repairerFeat.SlotName}:{Repairer} name")
        });
        _engine.CallsTo("SetTextureOverride").Select(call => (call.Arguments[0], call.Arguments[1]))
            .Should().Contain((laserFeat.TextureName, $"{Laser}_tex"));
        _recast.Calls.Should().ContainSingle(call => call.Member == "RestoreShipModuleRecasts").Which.Arguments.Should().Equal(Pilot);
        _exit.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
    }

    [Test]
    public void EnterServer_OnlySendsAPlayerOnFootThroughTheExitPart()
    {
        _engine.SetReturn("GetEnteringObject", Walker);

        _entry.EnterServer();

        _players.CountOf("SetTlkOverride").Should().Be(0);
        _recast.Calls.Should().BeEmpty();
        _exit.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Walker);
    }

    [Test]
    public void EnterServer_DoesNotReloadTheTextsOfADM()
    {
        _engine.SetReturn("GetEnteringObject", Pilot);
        _engine.SetReturn("GetIsDM", true);
        _inSpace.Add(Pilot);

        _entry.EnterServer();

        _players.CountOf("SetTlkOverride").Should().Be(0);
        _exit.Calls.Should().ContainSingle();
    }

    // ---- entering space mode

    [Test]
    public void EnterSpaceMode_ClearsGroundEffectsAndSeatsTheStandIn()
    {
        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        _statusEffect.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, true);
        _appearance.Calls.Should().ContainSingle().Which.Arguments[0].Should().Be(Pilot);
    }

    [Test]
    public void EnterSpaceMode_TakesTheShipsAppearanceAndRemembersTheCharactersOwn()
    {
        _engine.SetReturn("GetAppearanceType", AppearanceType.Wookiee);

        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        var player = _db.Get<Player>($"uuid-{Pilot}");
        player.OriginalAppearanceType.Should().Be(AppearanceType.Wookiee);
        player.ActiveShipId.Should().Be(PilotShip);
        _engine.CallsTo("SetCreatureAppearanceType").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, AppearanceType.SWLORDewback);
        _creatureStat.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
    }

    [Test]
    public void EnterSpaceMode_KeepsTheStoredAppearanceWhenThePlayerAlreadyWearsAShip()
    {
        _db.Get<Player>($"uuid-{Pilot}").OriginalAppearanceType = AppearanceType.Wookiee;
        _engine.SetReturn("GetAppearanceType", AppearanceType.SWLORDewback);

        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        _db.Get<Player>($"uuid-{Pilot}").OriginalAppearanceType.Should().Be(AppearanceType.Wookiee);
    }

    [Test]
    public void EnterSpaceMode_TurnsEachActiveModuleIntoAFeatAndSkipsThePassiveOnes()
    {
        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        _creatures.CallsTo("AddFeat").Select(call => (FeatType)call.Arguments[1]!)
            .Should().Equal(FeatType.ShipModule1, FeatType.ShipModule11);
        _players.CallsTo("SetTlkOverride").Select(call => call.Arguments[2]).Should().Contain($"{_feats[FeatType.ShipModule1].SlotName}:{Laser} name");
        _players.CallsTo("SetTlkOverride").Select(call => call.Arguments[2]).Should().NotContain(text => ((string)text!).Contains(Plating));
    }

    [Test]
    public void EnterSpaceMode_BuildsTheShipHotBarWhenTheSavedOneWillNotLoad()
    {
        _creatures.SetReturn("DeserializeQuickbar", false);

        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        _players.CallsTo("SetQuickBarSlot").Count(call => call.Arguments[1] is >= 0 and <= 35).Should().Be(38, "36 slots cleared and 2 filled");
        _db.Get<PlayerShip>(PilotShip).PlayerHotBars[$"uuid-{Pilot}"].Should().Be("fresh-hotbar");
    }

    [Test]
    public void EnterSpaceMode_LoadsTheSavedShipHotBarWhenItDeserializes()
    {
        _ship.PlayerHotBars[$"uuid-{Pilot}"] = "ship-hotbar";
        _creatures.SetReturn("DeserializeQuickbar", true);

        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        _creatures.CallsTo("DeserializeQuickbar").Should().ContainSingle().Which.Arguments[1].Should().Be("ship-hotbar");
        _players.CountOf("SetQuickBarSlot").Should().Be(0);
        _ship.PlayerHotBars[$"uuid-{Pilot}"].Should().Be("ship-hotbar");
    }

    [Test]
    public void EnterSpaceMode_ReplacesTheShipCloneWithThePilotAndRegistersThem()
    {
        _clones[PilotShip] = Clone;

        _entry.EnterSpaceMode(Pilot, PilotShip, PilotSeat);

        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(Clone);
        _clones[PilotShip].Should().Be(0x7F000000, "the controls read as occupied at once");
        _inSpace.Should().Equal(Pilot);
        _recast.Calls.Should().ContainSingle(call => call.Member == "RestoreShipModuleRecasts").Which.Arguments.Should().Equal(Pilot);
        _engine.CallsTo("ExecuteScript").Should().ContainSingle().Which.Arguments.Should().Equal("space_enter", Pilot);
        _db.Saved.Select(saved => saved.GetType()).Should().Equal(typeof(Player), typeof(PlayerShip));
    }
}
