using System.Collections;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the NPC ship AI, a part of the space service: its <c>mod_cache_bef</c> handler schedules one repeating tick a
/// second (a hot reload reruns it), and each tick drops the ships that died or vanished, lets every other ship in the stay
/// part's registry recover, pick its highest enmity target, start its leash when it strays, fire the modules it can use and
/// close in or keep its distance. The tick is the game's static scheduler's item, run by hand and cancelled after each test;
/// the engine is a fake and the stay part, the enmity and the leash are scripted.
/// </summary>
[TestFixture]
[NonParallelizable]
public class SpaceNpcAIServiceTests
{
    private const uint Pilot = 101;
    private const uint Raider = 111;
    private const uint Wreck = 121;
    private const uint Corpse = 122;
    private const uint Invalid = 0x7F000000;
    private const string Laser = "npc_laser";
    private const string ShieldRepairer = "npc_shield";

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _targetProxy = null!;
    private ScriptedProxy _enmity = null!;
    private ScriptedProxy _leash = null!;
    private readonly Dictionary<uint, ShipStatus> _npcShips = new();
    private readonly Dictionary<string, ShipModuleDetail> _details = new();
    private readonly HashSet<uint> _leashEvading = new();
    private ShipStatus _raider = null!;
    private ShipStatus _pilot = null!;
    private uint _target;
    private float _distance;
    private bool _strays;
    private List<object> _scheduledBefore = null!;
    private SpaceNpcAIService _ai = null!;

    [SetUp]
    public void SetUp()
    {
        _scheduledBefore = ScheduledItems().Cast<object>().ToList();
        _npcShips.Clear();
        _details.Clear();
        _leashEvading.Clear();
        _target = Pilot;
        _distance = 10f;
        _strays = false;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Pilot or Raider or Corpse);
        _engine.SetReturnHandler("GetIsDead", args => (uint)args[0]! == Corpse);
        _engine.SetReturnHandler("GetLocalBool", args => _leashEvading.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetDistanceBetween", _ => _distance);
        _scope = NWScriptRuntime.Override(_engine);

        _details[Laser] = new ShipModuleDetail
        {
            Type = ShipModuleType.CombatLaser,
            CalculateCapacitorAction = (_, _, _) => 5,
            ModuleMaxDistanceAction = (_, _, _, _, _) => 12f,
        };
        _details[ShieldRepairer] = new ShipModuleDetail { Type = ShipModuleType.ShieldRepairer };

        _raider = _npcShips[Raider] = new ShipStatus { Capacitor = 50, MaxShield = 20, Shield = 20, MaxHull = 30, Hull = 30 };
        _raider.HighPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = Laser };
        _pilot = new ShipStatus { Shield = 10, Hull = 10 };

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("get_NpcShips", _ => _npcShips)
            .On("ApplyAutoShipRecovery", _ => null)
            .On("GetShipModuleDetailByItemTag", args => _details[(string)args[0]!])
            .On("GetShipStatus", args => (uint)args[0]! == Pilot ? _pilot : null)
            .On("IsOffensiveShipModule", args => (ShipModuleType)args[0]! == ShipModuleType.CombatLaser);
        var target = ScriptedProxy.Create<ISpaceTargetService>(out _targetProxy);
        _targetProxy.On("SetCurrentTarget", _ => null);
        var enmity = ScriptedProxy.Create<IEnmityService>(out _enmity);
        _enmity.On("GetHighestEnmityTarget", _ => _target);
        var leash = ScriptedProxy.Create<ICombatLeash>(out _leash);
        _leash.On("TryStartCombatLeashEvade", _ => _strays);

        _ai = new SpaceNpcAIService(enmity, leash, space, target);
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        foreach (var item in NewScheduledItems())
            ((IDisposable)item).Dispose();
    }

    [Test]
    public void ScheduleSpaceNpcAI_SchedulesOneTickASecond()
    {
        _ai.ScheduleSpaceNpcAI();

        var tick = NewScheduledItems().Should().ContainSingle().Which.Should().BeOfType<ScheduledItem>().Subject;
        tick.Repeating.Should().BeTrue();
        tick.Schedule.Should().Be(1d);
    }

    [Test]
    public void ScheduleSpaceNpcAI_IsACacheBootHandlerThatAReloadReruns()
    {
        var handler = typeof(SpaceNpcAIService).GetMethod(nameof(SpaceNpcAIService.ScheduleSpaceNpcAI), Type.EmptyTypes)!;

        handler.GetCustomAttribute<NWNEventHandler>()!.Script.Should().Be(ScriptName.OnModuleCacheBefore);
        handler.GetCustomAttribute<BootPhaseAttribute>()!.Reload.Should().Be(BootReload.Rerun);
    }

    [Test]
    public void A_tick_fires_the_weapons_in_range_and_keeps_its_distance()
    {
        Tick();

        _space.Calls.Where(call => call.Member == "ApplyAutoShipRecovery").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Raider, _raider);
        _targetProxy.Calls.Where(call => call.Member == "SetCurrentTarget").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Raider, Pilot);
        // The shortest weapon reaches 12 m, so the ship holds at three quarters of it.
        Orders(Raider).Should().Equal(
            "ClearAllActions",
            $"ActionUseFeat {FeatType.ShipModule1} {Pilot}",
            $"ActionMoveAwayFromObject {Pilot} True 9");
    }

    [Test]
    public void A_tick_closes_in_on_a_target_beyond_its_weapons()
    {
        _distance = 20f;

        Tick();

        Orders(Raider).Should().Equal(
            "ClearAllActions",
            $"ActionMoveToObject {Pilot} True 9");
    }

    [Test]
    public void A_module_still_recasting_or_short_of_capacitor_waits()
    {
        _raider.HighPowerModules[1].RecastTime = DateTime.UtcNow.AddMinutes(1);
        _raider.HighPowerModules[2] = new ShipStatus.ShipStatusModule { ItemTag = Laser };
        _details[Laser].CalculateCapacitorAction = (_, _, _) => 60;

        Tick();

        Orders(Raider).Should().Equal(
            "ClearAllActions",
            $"ActionMoveAwayFromObject {Pilot} True 9");
    }

    [Test]
    public void A_tick_uses_the_shield_repairer_in_a_low_slot_once_three_quarters_of_the_shield_is_lost()
    {
        _raider.LowPowerModules[1] = new ShipStatus.ShipStatusModule { ItemTag = ShieldRepairer };
        _raider.Shield = 6;

        Tick();
        _raider.Shield = 5;
        Tick();

        var ticks = _engine.CallsTo("AssignCommand");
        ticks.Should().HaveCount(2);
        Orders(ticks[0]).Should().NotContain(order => order.Contains(FeatType.ShipModule11.ToString()), "14 of 20 lost is short of three quarters");
        Orders(ticks[1]).Should().Contain($"ActionUseFeat {FeatType.ShipModule11} {Pilot}", "the first low slot is the eleventh module feat");
    }

    [Test]
    public void A_tick_drops_the_ships_that_died_or_vanished()
    {
        _npcShips[Wreck] = new ShipStatus();
        _npcShips[Corpse] = new ShipStatus();

        Tick();

        _npcShips.Keys.Should().Equal(Raider);
        _engine.CallsTo("AssignCommand").Select(call => (uint)call.Arguments[0]!).Should().Equal(Raider);
    }

    [Test]
    public void A_ship_returning_on_its_leash_does_not_act()
    {
        _leashEvading.Add(Raider);

        Tick();

        _space.Calls.Should().NotContain(call => call.Member == "ApplyAutoShipRecovery");
        _enmity.Calls.Should().BeEmpty();
        _engine.CountOf("AssignCommand").Should().Be(0);
    }

    [Test]
    public void A_ship_that_strays_starts_its_leash_instead_of_attacking()
    {
        _strays = true;

        Tick();

        _space.Calls.Where(call => call.Member == "ApplyAutoShipRecovery").Should().ContainSingle("it still recovers");
        _leash.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Raider, Pilot);
        _targetProxy.Calls.Should().BeEmpty();
        _engine.CountOf("AssignCommand").Should().Be(0);
    }

    [Test]
    public void A_ship_without_a_target_only_recovers()
    {
        _target = Invalid;

        Tick();

        _space.Calls.Where(call => call.Member == "ApplyAutoShipRecovery").Should().ContainSingle();
        _leash.Calls.Should().BeEmpty();
        _engine.CountOf("AssignCommand").Should().Be(0);
    }

    // Schedules the AI and runs its tick once.
    private void Tick()
    {
        if (NewScheduledItems().Count == 0)
            _ai.ScheduleSpaceNpcAI();
        ((ScheduledItem)NewScheduledItems().Single()).Execute();
    }

    // The orders a creature's one assigned command gives, in order.
    private List<string> Orders(uint creature) =>
        Orders(_engine.CallsTo("AssignCommand").Should().ContainSingle(call => (uint)call.Arguments[0]! == creature).Subject);

    private List<string> Orders(RecordedCall assigned)
    {
        var before = _engine.Calls.Count;
        ((Action)assigned.Arguments[1]!)();
        return _engine.Calls.Skip(before).Select(call => call.Member switch
        {
            "ClearAllActions" => call.Member,
            "ActionUseFeat" => $"{call.Member} {call.Arguments[0]} {call.Arguments[1]}",
            "ActionMoveToObject" or "ActionMoveAwayFromObject" => $"{call.Member} {call.Arguments[0]} {call.Arguments[1]} {call.Arguments[2]}",
            _ => call.Member,
        }).ToList();
    }

    private static IList ScheduledItems() =>
        (IList)typeof(Scheduler).GetField("_scheduledItems", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    private List<object> NewScheduledItems() => ScheduledItems().Cast<object>().Except(_scheduledBefore).ToList();
}
