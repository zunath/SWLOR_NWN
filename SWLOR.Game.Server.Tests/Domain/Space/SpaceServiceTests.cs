using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the space instance: the tables it owns and the slot-to-feat conversions, whose state used to be static and
/// now belongs to the instance. The engine is a fake, and every neighbour is unused by what these tests reach. The landing
/// point registry is a part of its own (<see cref="SpaceLandingPointServiceTests"/>).
/// </summary>
[TestFixture]
public class SpaceServiceTests
{
    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private SpaceService _space = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _scope = NWScriptRuntime.Override(_engine);
        _space = NewSpace();
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private static SpaceService NewSpace()
    {
        return new SpaceService(
            abilityAura: null!, abilityCooldownVisual: null!, area: null!, db: null!, enmityChange: null!, gui: null!,
            property: null!, race: null!, recast: null!,
            creatureStat: null!, statusEffect: null!, tintMap: null!);
    }

    // ---- slot and feat conversions

    [TestCase(1, FeatType.ShipModule1)]
    [TestCase(5, FeatType.ShipModule5)]
    [TestCase(10, FeatType.ShipModule10)]
    public void HighSlotToFeat_MapsTheTenHighSlotsToTheFirstTenFeats(int slot, FeatType expected)
    {
        _space.HighSlotToFeat(slot).Should().Be(expected);
        _space.HighFeatToSlot(expected).Should().Be(slot);
    }

    [TestCase(1, FeatType.ShipModule11)]
    [TestCase(5, FeatType.ShipModule15)]
    [TestCase(10, FeatType.ShipModule20)]
    public void LowSlotToFeat_MapsTheTenLowSlotsAfterTheHighOnes(int slot, FeatType expected)
    {
        _space.LowSlotToFeat(slot).Should().Be(expected);
        _space.LowFeatToSlot(expected).Should().Be(slot);
    }

    [TestCase(FeatType.ShipModule1, 1)]
    [TestCase(FeatType.ShipModule17, 17)]
    [TestCase(FeatType.ShipModule30, 30)]
    public void GetFeatSlotNumber_CountsFromTheFirstShipModuleFeat(FeatType feat, int expected)
    {
        _space.GetFeatSlotNumber(feat).Should().Be(expected);
    }

    // ---- tables

    [Test]
    public void ShipModuleFeats_HoldThirtySlotsAndOnlyTheFirstTwentyHaveARecastGroup()
    {
        _space.ShipModuleFeats.Should().HaveCount(30);
        foreach (var (feat, detail) in _space.ShipModuleFeats)
        {
            var slot = _space.GetFeatSlotNumber(feat);
            detail.SlotName.Should().Be("Slot #" + slot);
            (detail.RecastGroup != RecastGroup.Invalid).Should().Be(slot <= 20, "slot " + slot);
        }
    }

    [Test]
    public void ShipModuleFeats_AreOwnedByTheInstance()
    {
        var other = NewSpace();

        other.ShipModuleFeats.Should().NotBeSameAs(_space.ShipModuleFeats);
        _space.ShipModuleFeats.Remove(FeatType.ShipModule1);
        other.ShipModuleFeats.Should().ContainKey(FeatType.ShipModule1);
    }

    [Test]
    public void Registries_AreEmptyUntilTheSpaceDataLoads()
    {
        _space.IsRegisteredShip("ShipDeedLightFreighter").Should().BeFalse();
        _space.IsRegisteredShipModule("ship_laser_1").Should().BeFalse();
        _space.Invoking(x => x.GetShipDetailByItemTag("ShipDeedLightFreighter")).Should().Throw<KeyNotFoundException>();
        _space.Invoking(x => x.GetShipModuleDetailByItemTag("ship_laser_1")).Should().Throw<KeyNotFoundException>();
    }

    [Test]
    public void NpcShips_IsTheRegistryTheInstanceKeeps()
    {
        var registry = typeof(SpaceService)
            .GetField("_shipNPCs", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(_space)!;

        ((object)_space.NpcShips).Should().BeSameAs(registry, "the spawn, death and leash handlers keep this one");
        _space.NpcShips.Should().BeEmpty();
        NewSpace().NpcShips.Should().NotBeSameAs(_space.NpcShips);
    }

    // ---- module types and recovery

    [TestCase(ShipModuleType.CombatLaser, true)]
    [TestCase(ShipModuleType.IonCannon, true)]
    [TestCase(ShipModuleType.Missile, true)]
    [TestCase(ShipModuleType.StormCannon, true)]
    [TestCase(ShipModuleType.AssaultConcussionMissile, true)]
    [TestCase(ShipModuleType.LaserBattery, true)]
    [TestCase(ShipModuleType.QuadLaser, true)]
    [TestCase(ShipModuleType.BeamLaser, true)]
    [TestCase(ShipModuleType.ProtonBomb, true)]
    [TestCase(ShipModuleType.TurboLaser, false)]
    [TestCase(ShipModuleType.ShieldRepairer, false)]
    [TestCase(ShipModuleType.MiningLaser, false)]
    public void IsOffensiveShipModule_NamesTheNineWeaponsTheAiAndTheRangeCheckTreatAsOffensive(ShipModuleType type, bool offensive)
    {
        _space.IsOffensiveShipModule(type).Should().Be(offensive);
    }

    [Test]
    public void ApplyAutoShipRecovery_RestoresAShieldPointEachRechargeCycleAndACapacitorPointEachCall()
    {
        var status = new ShipStatus { Shield = 5, MaxShield = 10, ShieldRechargeRate = 2, Capacitor = 7, MaxCapacitor = 8 };

        _space.ApplyAutoShipRecovery(111, status);
        (status.Shield, status.ShieldCycle, status.Capacitor).Should().Be((5, 1, 8));

        _space.ApplyAutoShipRecovery(111, status);
        (status.Shield, status.ShieldCycle, status.Capacitor).Should().Be((6, 0, 8), "the capacitor stops at its maximum");
        _engine.CountOf("ExecuteScript").Should().Be(3, "two capacitor updates and one shield update; an NPC ship has no target window");
    }

    // ---- hot reload

    [Test]
    public void A_reload_restarts_the_poll_of_every_carried_launch_whose_closure_it_dropped()
    {
        var space = new LaunchRecordingSpace();
        var first = new PendingShipLaunch { PlayerId = "first", ShipId = "ship-1", SpaceArea = 4001 };
        var second = new PendingShipLaunch { PlayerId = "second", ShipId = "ship-2", SpaceArea = 4002, HasDeparted = true };
        var launches = (Dictionary<uint, PendingShipLaunch>)typeof(SpaceService)
            .GetField("_pendingShipLaunches", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(space)!;
        launches[11] = first;
        launches[12] = second;

        space.OnCarriedStateAdopted();

        space.Checks.Should().BeEquivalentTo(new[] { (11u, first), (12u, second) },
            "a pilot already loading the space area still enters space mode when they arrive");
    }

    private sealed class LaunchRecordingSpace : SpaceService
    {
        public LaunchRecordingSpace()
            : base(abilityAura: null!, abilityCooldownVisual: null!, area: null!, db: null!, enmityChange: null!, gui: null!,
                property: null!, race: null!, recast: null!,
                creatureStat: null!, statusEffect: null!, tintMap: null!)
        {
        }

        public List<(uint Player, PendingShipLaunch Launch)> Checks { get; } = new();

        protected override void ScheduleShipLaunchCheck(uint player, PendingShipLaunch launch) => Checks.Add((player, launch));
    }
}
