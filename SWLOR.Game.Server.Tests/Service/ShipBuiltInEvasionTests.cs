using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Feature.ShipModuleDefinition;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A hull's built-in Evasion (Design Bible "Starships (Revamp)", built-in Evasion): Thrusters give 1/5 of the Evasion
/// step (2 x rank) and every hull holds the other 4/5 at the pilot's Piloting rank, so a ship without Thrusters is not
/// hit at the 95% cap (test-server feedback 2026-12-11).
/// </summary>
public class ShipBuiltInEvasionTests
{
    private static ShipModuleStep Step(string tag) => RevampModuleCatalog.Steps.Single(x => x.Tag == tag);

    private static ShipHullEntry Hull(string name) => RevampShipCatalog.Hulls.Single(x => x.Name == name);

    private static ShipFittedModule Fit(ShipModulePowerType row, int slot, string tag) =>
        new() { Row = row, Slot = slot, Step = Step(tag) };

    [Test]
    public void ThrustersGiveOneFifthOfTheEvasionStep_AndTheHullHoldsTheRest()
    {
        foreach (var (rank, builtIn) in ShipHpSteps.EvasionByRank)
        {
            var thrusters = Step($"sm_thrust_{rank:00}").ModuleEvasion;
            thrusters.Should().Be(2 * rank / 5, $"rank {rank}");
            (builtIn + thrusters).Should().Be(2 * rank, $"rank {rank}: the ground's 2 x skill rank");
        }

        Step("sm_advthr_40").ModuleEvasion.Should().Be(16, "Advanced Thrusters count as Thrusters");
        Step("sm_advthr_45").ModuleEvasion.Should().Be(18);
        Step("sm_thrust_50").ModuleEvasion.Should().Be(19, "the named rank-50 rule: rank 45 plus 30% of its step, at least 1");
        Step("sm_thrust_45").Description.Should().StartWith("+18 Evasion");
    }

    [TestCase(0, 0)]
    [TestCase(4, 0)]
    [TestCase(5, 8)]
    [TestCase(27, 40)]
    [TestCase(45, 72)]
    [TestCase(50, 72)]
    public void BuiltInEvasion_FollowsThePilotsRankStep(int pilotingRank, int evasion)
    {
        ShipBuiltInHpRules.Evasion(pilotingRank).Should().Be(evasion);
    }

    [Test]
    public void StandardFit_WithThrusters_KeepsTheFullEvasionStep_ForEveryHull()
    {
        foreach (var hull in RevampShipCatalog.Hulls)
        {
            var thrusters = hull.Size == ShipSize.Capital ? "sm_advthr_45" : "sm_thrust_45";
            var ship = ShipStatCalculator.Calculate(hull, new[] { Fit(ShipModulePowerType.Low, 1, thrusters) }, 10, 10, 45, _ => 1.0);

            ship.Evasion.Should().Be(hull.Evasion + 90, hull.Name);
        }
    }

    [Test]
    public void ShipWithoutThrusters_LosesOnlyTheThrustersShare()
    {
        var hull = Hull("Cutlass");
        var bare = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 50);
        var rookie = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 0);

        bare.Evasion.Should().Be(hull.Evasion + 72, "the rank 45 step: a rank 50 pilot gets no more");
        rookie.Evasion.Should().Be(hull.Evasion, "a pilot with no Piloting rank holds no built-in Evasion");
    }

    [Test]
    public void BuiltInEvasion_IsNotAStationModule_SoAnEmptySeatLeavesItAlone()
    {
        var hull = Hull("Republic Thranta");
        hull.StationLow.Should().BePositive();
        var empty = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 45, _ => 0.0);

        empty.Evasion.Should().Be(hull.Evasion + 72);
    }

    /// <summary>
    /// The reported case: a Red Hand Fighter (tier 5) against a Cutlass pilot with AGI 27 at Piloting 50, Adaptive Plating X
    /// and no Thrusters. Before the split the Cutlass had 95 Evasion and every Red Hand shot was at the 95% cap.
    /// </summary>
    [Test]
    public void RedHandFighter_AgainstACutlassWithoutThrusters_NoLongerHitsAtTheCap()
    {
        var fighter = RevampNpcShipCatalog.Ships.Single(x => x.CreatureTag == "t5fighter");
        var weapon = fighter.Weapons.Single();
        var accuracy = SpaceCombatMath.Accuracy(fighter.Accuracy, weapon.Accuracy, fighter.Agility, fighter.Perception, SpaceWeaponFamily.Energy);
        accuracy.Should().Be(181);

        int HitChance(params ShipFittedModule[] modules)
        {
            var ship = ShipStatCalculator.Calculate(Hull("Cutlass"), modules, 10, 10, 50);
            return SpaceCombatMath.HitChance(accuracy, SpaceCombatMath.Evasion(ship.Evasion, 27), ShipSize.Small, ShipSize.Small, false);
        }

        var adaptive = Fit(ShipModulePowerType.Low, 1, "sm_resall_45");
        HitChance(adaptive).Should().Be(82, "18 hull + 72 built-in - 4 + AGI 27 x 3 = 167 Evasion against 181 Accuracy");
        HitChance(adaptive, Fit(ShipModulePowerType.Low, 2, "sm_thrust_45")).Should().Be(73,
            "with Thrusters X the total is 185, as it was when Thrusters carried all 90");
    }
}
