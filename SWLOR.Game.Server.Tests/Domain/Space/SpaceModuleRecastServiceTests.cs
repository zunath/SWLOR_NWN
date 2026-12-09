using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the module recasts, a part of the space service: a timed module's deadline published on the hot bar, the fitted
/// artwork and the unexpired cooldowns put back when a pilot enters space, and both cleared (with the saved recast times) when a
/// pilot leaves. The engine is a fake, the database is in memory, and the stay part, the recast display and the cooldown visual
/// are scripted.
/// </summary>
[TestFixture]
public class SpaceModuleRecastServiceTests
{
    private const uint Pilot = 101;
    private const uint Staff = 102;
    private const uint Walker = 103;
    private const string Laser = "probe_laser";
    private const string Plating = "probe_plating";

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private InMemoryDBService _db = null!;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _recastDisplay = null!;
    private ScriptedProxy _visual = null!;
    private ShipStatus _ship = null!;
    private ShipModuleFeat _highFeat = null!;
    private ShipModuleFeat _lowFeat = null!;
    private Dictionary<string, ShipModuleDetail> _details = null!;
    private SpaceModuleRecastService _recast = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != 0x7F000000);
        _engine.SetReturnHandler("GetIsPC", _ => true);
        _engine.SetReturnHandler("GetIsDM", args => (uint)args[0]! == Staff);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _scope = NWScriptRuntime.Override(_engine);

        _highFeat = new ShipModuleFeat("Slot #1", 0, 0, "ife_sm1", RecastGroup.ShipModule1);
        _lowFeat = new ShipModuleFeat("Slot #11", 0, 0, "ife_sm11", RecastGroup.ShipModule11);
        _details = new Dictionary<string, ShipModuleDetail>
        {
            [Laser] = new ShipModuleDetail { Texture = "laser_tex", CalculateRecastAction = (_, _, _) => 8f },
            [Plating] = new ShipModuleDetail { Texture = "plating_tex" }
        };
        _ship = new ShipStatus();
        _ship.HighPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Laser };
        _ship.LowPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Plating };
        _db = new InMemoryDBService().With(new Player($"uuid-{Walker}")).With(new Player($"uuid-{Pilot}")
        {
            RecastTimes = new Dictionary<RecastGroup, DateTime>
            {
                [RecastGroup.ShipModule1] = DateTime.UtcNow.AddSeconds(5),
                [RecastGroup.ShipModule11] = DateTime.UtcNow.AddSeconds(5),
                [RecastGroup.Flash] = DateTime.UtcNow.AddSeconds(5)
            }
        });

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("GetShipStatus", args => (uint)args[0]! == Pilot ? _ship : null)
            .On("get_ShipModuleFeats", _ => new Dictionary<FeatType, ShipModuleFeat>
            {
                [FeatType.ShipModule1] = _highFeat,
                [FeatType.ShipModule11] = _lowFeat,
                [FeatType.ShipModule21] = new ShipModuleFeat("Slot #21", 0, 0, "ife_sm21")
            })
            .On("HighSlotToFeat", _ => FeatType.ShipModule1)
            .On("LowSlotToFeat", _ => FeatType.ShipModule11)
            .On("TryGetShipModuleDetail", args =>
            {
                var found = _details.TryGetValue((string)args[0]!, out var detail);
                args[1] = detail;
                return found;
            });
        var display = ScriptedProxy.Create<IRecastService>(out _recastDisplay);
        _recastDisplay.On("ApplyRecastDelay", _ => null);
        var visual = ScriptedProxy.Create<IAbilityCooldownVisualService>(out _visual);
        _visual.On("ClearRecastDelay", _ => null);

        _recast = new SpaceModuleRecastService(visual, _db, display, space);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [Test]
    public void ApplyShipModuleRecast_PublishesATimedModuleWithItsRecordedStart()
    {
        var started = DateTime.UtcNow.AddSeconds(-2);
        var ends = started.AddSeconds(8);
        var module = new ShipStatus.ShipStatusModule { ItemTag = Laser, RecastStartedAt = started, RecastTime = ends };

        _recast.ApplyShipModuleRecast(Pilot, _highFeat, module, _ship);

        _recastDisplay.Calls.Should().ContainSingle().Which.Arguments
            .Should().Equal(Pilot, RecastGroup.ShipModule1, started, ends, "ife_sm1", "laser_tex");
    }

    [Test]
    public void ApplyShipModuleRecast_InfersTheStartOfAnOlderRecordFromItsDeadlineAndTheModulesRecast()
    {
        var ends = DateTime.UtcNow.AddSeconds(5);
        var module = new ShipStatus.ShipStatusModule { ItemTag = Laser, RecastTime = ends };

        _recast.ApplyShipModuleRecast(Pilot, _highFeat, module, _ship);

        _recastDisplay.Calls.Should().ContainSingle().Which.Arguments
            .Should().Equal(Pilot, RecastGroup.ShipModule1, ends.AddSeconds(-8), ends, "ife_sm1", "laser_tex");
    }

    [Test]
    public void ApplyShipModuleRecast_IgnoresAnExpiredModuleAnUnknownModuleOneWithNoRecastAndACreatureThatIsNoPlayerOrIsStaff()
    {
        var live = DateTime.UtcNow.AddSeconds(5);

        _recast.ApplyShipModuleRecast(Pilot, _highFeat, new ShipStatus.ShipStatusModule { ItemTag = Laser, RecastTime = DateTime.UtcNow.AddSeconds(-1) }, _ship);
        _recast.ApplyShipModuleRecast(Pilot, _highFeat, new ShipStatus.ShipStatusModule { ItemTag = "unregistered", RecastTime = live }, _ship);
        _recast.ApplyShipModuleRecast(Pilot, _lowFeat, new ShipStatus.ShipStatusModule { ItemTag = Plating, RecastTime = live }, _ship);
        _recast.ApplyShipModuleRecast(Staff, _highFeat, new ShipStatus.ShipStatusModule { ItemTag = Laser, RecastTime = live }, _ship);
        _recast.ApplyShipModuleRecast(0x7F000000, _highFeat, new ShipStatus.ShipStatusModule { ItemTag = Laser, RecastTime = live }, _ship);

        _recastDisplay.Calls.Should().BeEmpty();
    }

    [Test]
    public void RestoreShipModuleRecasts_ClearsTheSlotsThenPutsBackEachFittedModulesArtworkAndRecast()
    {
        var ends = DateTime.UtcNow.AddSeconds(5);
        _ship.HighPowerModules[1].RecastTime = ends;
        _ship.HighPowerModules[1].RecastStartedAt = ends.AddSeconds(-8);

        _recast.RestoreShipModuleRecasts(Pilot);

        _visual.Calls.Select(call => call.Arguments[1]).Should().Contain(RecastGroup.ShipModule1);
        var overrides = _engine.CallsTo("SetTextureOverride").Select(call => (call.Arguments[0], call.Arguments[1])).ToList();
        overrides.Should().ContainInOrder(("ife_sm1", string.Empty), ("ife_sm1", "laser_tex"));
        overrides.Should().Contain(("ife_sm11", "plating_tex"));
        _recastDisplay.Calls.Should().ContainSingle("only the laser has a recast running").Which.Arguments[1].Should().Be(RecastGroup.ShipModule1);
        _db.Get<Player>($"uuid-{Pilot}").RecastTimes.Keys.Should().Equal(new[] { RecastGroup.Flash }, "regular ability recasts survive");
    }

    [Test]
    public void RestoreShipModuleRecasts_WithoutAShipOnlyClears()
    {
        _recast.RestoreShipModuleRecasts(Walker);

        _recastDisplay.Calls.Should().BeEmpty();
        _engine.CallsTo("SetTextureOverride").Should().OnlyContain(call => (string)call.Arguments[1]! == string.Empty);
    }

    [Test]
    public void RestoreShipModuleRecasts_LeavesStaffAndNonPlayersAlone()
    {
        _recast.RestoreShipModuleRecasts(Staff);
        _recast.RestoreShipModuleRecasts(0x7F000000);

        _visual.Calls.Should().BeEmpty();
        _engine.CallsTo("SetTextureOverride").Should().BeEmpty();
    }

    [Test]
    public void ClearShipModuleRecasts_ClearsEverySlotsTimerAndArtworkAndSavesThePlayerOnce()
    {
        _recast.ClearShipModuleRecasts(Pilot);

        _visual.Calls.Select(call => (RecastGroup)call.Arguments[1]!).Should().Equal(RecastGroup.ShipModule1, RecastGroup.ShipModule11);
        _engine.CallsTo("SetTextureOverride").Select(call => ((string)call.Arguments[0]!, (string)call.Arguments[1]!))
            .Should().Equal(("ife_sm1", string.Empty), ("ife_sm11", string.Empty));
        var player = _db.Get<Player>($"uuid-{Pilot}");
        player.RecastTimes.Keys.Should().Equal(RecastGroup.Flash);
        _db.Saved.Should().ContainSingle().Which.Should().BeSameAs(player);
    }

    [Test]
    public void ClearShipModuleRecasts_UsesThePlayerRecordItWasGiven()
    {
        var given = new Player("uuid-given") { RecastTimes = new Dictionary<RecastGroup, DateTime> { [RecastGroup.ShipModule1] = DateTime.UtcNow } };

        _recast.ClearShipModuleRecasts(Pilot, given);

        given.RecastTimes.Should().BeEmpty();
        _db.Saved.Should().ContainSingle().Which.Should().BeSameAs(given);
    }
}
