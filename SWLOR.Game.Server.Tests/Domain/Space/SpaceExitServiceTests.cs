using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of a pilot leaving space, a part of the space service: the pilot sent back inside the ship, space mode left (the
/// ship left in space, the appearance, movement, enmity, module feats, hot bar and stand-in put back, the pilot registries
/// cleared) and the ship clone left in space or forgotten. The engine and the NWNX plugins are fakes, the database is in memory,
/// and the stay part, the appearance part and the other services are scripted.
/// </summary>
[TestFixture]
public class SpaceExitServiceTests
{
    private const uint Pilot = 101;
    private const uint Walker = 102;
    private const uint Interior = 201;
    private const uint SpaceArea = 202;
    private const uint Clone = 4002;
    private const string PilotShip = "ship-pilot";
    private const string PilotProperty = "property-pilot";

    private FakeNWScript _engine = null!;
    private FakeCreaturePlugin _creatures = null!;
    private FakePlayerPlugin _players = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private readonly HashSet<uint> _inSpace = new();
    private readonly Dictionary<string, uint> _clones = new();
    private readonly Dictionary<FeatType, ShipModuleFeat> _feats = ShipModuleFeat.GetAll();
    private ScriptedProxy _space = null!;
    private ScriptedProxy _target = null!;
    private ScriptedProxy _recast = null!;
    private ScriptedProxy _appearance = null!;
    private ScriptedProxy _aura = null!;
    private ScriptedProxy _creatureStat = null!;
    private ScriptedProxy _enmityChange = null!;
    private SpaceExitService _exit = null!;

    [SetUp]
    public void SetUp()
    {
        _inSpace.Clear();
        _clones.Clear();
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or 0x7F000000));
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _creatures = new FakeCreaturePlugin();
        _creatures.SetReturn("DeserializeQuickbar", true);
        _creatures.SetReturn("SerializeQuickbar", "fresh-hotbar");
        _scopes.Add(CreaturePluginRuntime.Override(_creatures));
        _players = new FakePlayerPlugin();
        _scopes.Add(PlayerPluginRuntime.Override(_players));

        var ship = new PlayerShip { Id = PilotShip, PropertyId = PilotProperty, Status = new ShipStatus { ItemTag = "probe_ship" } };
        ship.PlayerHotBars["uuid-101"] = "ship-hotbar";
        var property = new WorldProperty { Id = PilotProperty, CustomName = "Probe Ship" };
        property.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation { AreaResref = "space_probe" };
        _db = new InMemoryDBService()
            .With(new Player($"uuid-{Pilot}") { ActiveShipId = PilotShip, SerializedHotBar = "pilot-hotbar" })
            .With(new Player($"uuid-{Walker}"))
            .With(ship)
            .With(property);

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("IsPlayerInSpaceMode", args => _inSpace.Contains((uint)args[0]!))
            .On("GetShipDetailByItemTag", _ => new ShipDetail { Appearance = AppearanceType.SWLORDewback })
            .On("get_ShipModuleFeats", _ => _feats)
            .On("get_ShipClones", _ => _clones)
            .On("get_PlayersInSpace", _ => _inSpace);
        var target = ScriptedProxy.Create<ISpaceTargetService>(out _target);
        _target.On("ClearCurrentTarget", _ => null);
        var recast = ScriptedProxy.Create<ISpaceModuleRecastService>(out _recast);
        _recast.On("ClearShipModuleRecasts", _ => null);
        var appearance = ScriptedProxy.Create<ISpacePilotAppearanceService>(out _appearance);
        _appearance.On("RestoreCharacterAppearance", _ => null).On("DestroyPilotClone", _ => null);
        var aura = ScriptedProxy.Create<IAbilityAuraService>(out _aura);
        _aura.On("ReapplyPlayerAuraAOE", _ => null);
        var creatureStat = ScriptedProxy.Create<ICreatureStatService>(out _creatureStat);
        _creatureStat.On("ApplyCreatureMovementRate", _ => null);
        var enmityChange = ScriptedProxy.Create<IEnmityChangeService>(out _enmityChange);
        _enmityChange.On("RemoveCreatureEnmity", _ => null);

        _exit = new SpaceExitService(aura, creatureStat, _db, enmityChange, space, appearance, target, recast);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    private void InSpace(bool docked = true)
    {
        _inSpace.Add(Pilot);
        _clones[PilotShip] = 0x7F000000;
        if (docked)
            _db.Get<WorldProperty>(PilotProperty).Positions.Remove(PropertyLocationType.CurrentPosition);
    }

    // ---- logging in aboard

    [Test]
    public void WarpPlayerInsideShip_TakesAPilotOutOfSpaceAndJumpsThemToTheirSeat()
    {
        InSpace();
        _engine.SetReturn("GetLocalBool", true);
        _engine.SetReturn("GetAreaFromLocation", Interior);

        _exit.WarpPlayerInsideShip(Pilot);

        _inSpace.Should().BeEmpty();
        _db.Get<Player>($"uuid-{Pilot}").ActiveShipId.Should().Be(Guid.Empty.ToString());
        _aura.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
        _engine.CallsTo("AssignCommand").Should().HaveCount(2, "the stop and the jump to the seat");
        _engine.CallsTo("DeleteLocalLocation").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_INSTANCE_LOCATION");
        _engine.CallsTo("DeleteLocalBool").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_INSTANCE_LOCATION_SET");
    }

    [Test]
    public void WarpPlayerInsideShip_LeavesAPlayerOnFootWhereTheyAreButReappliesTheirAuras()
    {
        _engine.SetReturn("GetLocalBool", true);
        _engine.SetReturn("GetAreaFromLocation", Interior);

        _exit.WarpPlayerInsideShip(Walker);

        _aura.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Walker);
        _engine.CountOf("AssignCommand").Should().Be(0, "only a pilot returns to the seat");
        _engine.CallsTo("DeleteLocalLocation").Should().ContainSingle("the stored seat is forgotten either way");
        _db.Saved.Should().BeEmpty();
    }

    [Test]
    public void WarpPlayerInsideShip_StaysPutWhenTheShipInteriorIsGone()
    {
        InSpace();
        _engine.SetReturn("GetLocalBool", true);
        _engine.SetReturn("GetAreaFromLocation", 0u);

        _exit.WarpPlayerInsideShip(Pilot);

        _engine.CountOf("AssignCommand").Should().Be(0);
        _inSpace.Should().BeEmpty("space mode is left either way");
    }

    // ---- leaving space mode

    [Test]
    public void ExitSpaceMode_OfAPlayerOnFootChangesNothing()
    {
        _exit.ExitSpaceMode(Walker);

        _space.Calls.Select(call => call.Member).Should().Equal("IsPlayerInSpaceMode");
        _appearance.Calls.Should().BeEmpty();
        _db.Saved.Should().BeEmpty();
        _engine.CountOf("ExecuteScript").Should().Be(0);
    }

    [Test]
    public void ExitSpaceMode_PutsTheCharacterBackAndSavesThePlayerAndTheShip()
    {
        InSpace();

        _exit.ExitSpaceMode(Pilot);

        var player = _db.Get<Player>($"uuid-{Pilot}");
        var ship = _db.Get<PlayerShip>(PilotShip);
        _space.Calls.Select(call => call.Member).Where(member => !member.StartsWith("get_") && member != "GetShipDetailByItemTag")
            .Should().Equal("IsPlayerInSpaceMode");
        _target.Calls.Select(call => call.Member).Should().Equal("ClearCurrentTarget");
        _recast.Calls.Select(call => call.Member).Should().Equal("ClearShipModuleRecasts");
        _recast.Calls.Single(call => call.Member == "ClearShipModuleRecasts").Arguments.Should().Equal(Pilot, player);
        _appearance.Calls.Select(call => call.Member).Should().Equal("RestoreCharacterAppearance", "DestroyPilotClone");
        _appearance.Calls.Single(call => call.Member == "RestoreCharacterAppearance").Arguments.Should().Equal(Pilot, player);
        _creatureStat.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
        _enmityChange.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Pilot);
        ship.PlayerHotBars["uuid-101"].Should().Be("fresh-hotbar", "the ship's hot bar is saved");
        player.ActiveShipId.Should().Be(Guid.Empty.ToString());
        _creatures.CallsTo("RemoveFeat").Select(call => (FeatType)call.Arguments[1]!).Should().BeEquivalentTo(_feats.Keys);
        _creatures.CallsTo("DeserializeQuickbar").Should().ContainSingle().Which.Arguments[1].Should().Be("pilot-hotbar");
        _players.CountOf("SetQuickBarSlot").Should().Be(0, "the saved hot bar loaded");
        _inSpace.Should().BeEmpty();
        _engine.CallsTo("ExecuteScript").Should().ContainSingle().Which.Arguments.Should().Equal("space_exit", Pilot);
        _db.Saved.Should().Contain(saved => ReferenceEquals(saved, player)).And.Contain(saved => ReferenceEquals(saved, ship));
    }

    [Test]
    public void ExitSpaceMode_StartsAFreshHotBarWhenTheSavedOneWillNotLoad()
    {
        InSpace();
        _creatures.SetReturn("DeserializeQuickbar", false);

        _exit.ExitSpaceMode(Pilot);

        _players.CountOf("SetQuickBarSlot").Should().Be(36, "every slot cleared");
        _db.Get<Player>($"uuid-{Pilot}").SerializedHotBar.Should().Be("fresh-hotbar");
    }

    // ---- the ship clone

    [Test]
    public void CloneShip_LeavesTheShipInSpaceAtThePilotsLocationAndRecordsIt()
    {
        InSpace(docked: false);
        _engine.SetReturn("GetLocation", EngineStructures.Create<Location>(9));
        _engine.SetReturn("GetAreaFromLocation", SpaceArea);
        _engine.SetReturn("GetResRef", "space_probe");
        _engine.SetReturn("GetPositionFromLocation", new System.Numerics.Vector3(1f, 2f, 3f));
        _engine.SetReturn("GetFacingFromLocation", 45f);
        _engine.SetReturn("CreateObject", Clone);

        _exit.CloneShip(Pilot);

        _clones[PilotShip].Should().Be(Clone);
        var position = _db.Get<WorldProperty>(PilotProperty).Positions[PropertyLocationType.CurrentPosition];
        (position.AreaResref, position.X, position.Y, position.Z, position.Orientation).Should().Be(("space_probe", 1f, 2f, 3f, 45f));
        _engine.CallsTo("CreateObject").Should().ContainSingle().Which.Arguments[1].Should().Be("player_starship");
        _engine.CallsTo("SetCreatureAppearanceType").Should().ContainSingle().Which.Arguments.Should().Equal(Clone, AppearanceType.SWLORDewback);
        _engine.CallsTo("SetName").Should().ContainSingle().Which.Arguments.Should().Equal(Clone, "Probe Ship");
    }

    [Test]
    public void CloneShip_LeavesAShipThatAlreadyHasAClonePlaced()
    {
        _clones[PilotShip] = 4001;

        _exit.CloneShip(Pilot);

        _clones[PilotShip].Should().Be(4001);
        _engine.CountOf("CreateObject").Should().Be(0);
        _db.Saved.Should().BeEmpty();
    }

    [Test]
    public void CloneShip_ForgetsAShipThatIsDocked()
    {
        InSpace();

        _exit.CloneShip(Pilot);

        _clones.Should().BeEmpty();
        _engine.CountOf("CreateObject").Should().Be(0);
    }
}
