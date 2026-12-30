using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Feature.ShipModuleDefinition;
using SWLOR.Game.Server.Feature.SpaceObjectDefinition;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A hull's built-in Defense (Design Bible "Starships (Revamp)", built-in Defense): Hull Plating gives 1/5 of the Defense
/// step (1.8 x rank) and every hull holds the other 4/5 at the pilot's Piloting rank, so a ship that fits Resist or
/// Adaptive Plating instead of Hull Plating keeps most of its Defense (decision 2026-12-11, with built-in Evasion).
/// </summary>
public class ShipBuiltInDefenseTests
{
    private static ShipModuleStep Step(string tag) => RevampModuleCatalog.Steps.Single(x => x.Tag == tag);

    private static ShipHullEntry Hull(string name) => RevampShipCatalog.Hulls.Single(x => x.Name == name);

    private static ShipFittedModule Fit(ShipModulePowerType row, int slot, string tag) =>
        new() { Row = row, Slot = slot, Step = Step(tag) };

    [Test]
    public void HullPlatingGivesOneFifthOfTheDefenseStep_AndTheHullHoldsTheRest()
    {
        foreach (var (rank, builtIn) in ShipHpSteps.DefenseByRank)
        {
            var step = (int)Math.Round(1.8 * rank, MidpointRounding.ToEven);
            var plating = Step($"sm_plate_{rank:00}").ModuleDefense;
            plating.Should().Be((int)Math.Round(step / 5.0, MidpointRounding.ToEven), $"rank {rank}");
            (builtIn + plating).Should().Be(step, $"rank {rank}: the 1.8 x rank Hull Plating carried before the split");
        }

        Step("sm_reinf_40").ModuleDefense.Should().Be(14, "Reinforced Plating counts as Hull Plating");
        Step("sm_reinf_45").ModuleDefense.Should().Be(16);
        Step("sm_plate_50").ModuleDefense.Should().Be(17, "the named rank-50 rule: rank 45 plus 30% of its step, at least 1");
        Step("sm_plate_45").Description.Should().EndWith("+16 Defense. Only your best plating's Defense counts.");
    }

    [TestCase(0, 0)]
    [TestCase(4, 0)]
    [TestCase(5, 7)]
    [TestCase(27, 36)]
    [TestCase(45, 65)]
    [TestCase(50, 65)]
    public void BuiltInDefense_FollowsThePilotsRankStep(int pilotingRank, int defense)
    {
        ShipBuiltInHpRules.Defense(pilotingRank).Should().Be(defense);
    }

    [Test]
    public void StandardFit_WithHullPlating_KeepsTheFullDefenseStep_ForEveryHull()
    {
        foreach (var hull in RevampShipCatalog.Hulls)
        {
            var plating = hull.Size == ShipSize.Capital ? "sm_reinf_45" : "sm_plate_45";
            var ship = ShipStatCalculator.Calculate(hull, new[] { Fit(ShipModulePowerType.Low, 1, plating) }, 10, 10, 45, _ => 1.0);

            ship.Defense.Should().Be(hull.Defense + 81, hull.Name);
        }
    }

    [Test]
    public void ShipWithoutHullPlating_LosesOnlyThePlatingShare()
    {
        var hull = Hull("Cutlass");
        var bare = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 50);
        var rookie = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 0);

        bare.Defense.Should().Be(hull.Defense + 65, "the rank 45 step: a rank 50 pilot gets no more");
        rookie.Defense.Should().Be(hull.Defense, "a pilot with no Piloting rank holds no built-in Defense");
    }

    [Test]
    public void BuiltInDefense_IsNotAStationModule_SoAnEmptySeatLeavesItAlone()
    {
        var hull = Hull("Republic Thranta");
        hull.StationLow.Should().BePositive();
        var empty = ShipStatCalculator.Calculate(hull, Array.Empty<ShipFittedModule>(), 10, 10, 45, _ => 0.0);

        empty.Defense.Should().Be(hull.Defense + 65);
    }

    /// <summary>
    /// A Red Hand Fighter (tier 5) against a Cutlass pilot with VIT 20 at Piloting 50 flying Adaptive Plating X in place of
    /// Hull Plating. Before the split the Cutlass had 30 Defense against the fighter's 150 Attack, so every shot hit at the
    /// 3.625 damage-ratio cap: 2.7 times what the same shot does to a ship with Hull Plating X.
    /// </summary>
    [Test]
    public void RedHandFighter_AgainstACutlassWithoutHullPlating_NoLongerHitsAtTheDamageCap()
    {
        var fighter = RevampNpcShipCatalog.Ships.Single(x => x.CreatureTag == "t5fighter");
        var weapon = fighter.Weapons.Single();
        var attack = SpaceCombatMath.Attack(fighter.Attack, weapon.Attack, fighter.Perception);
        attack.Should().Be(150);

        int MaximumDamage(params ShipFittedModule[] modules)
        {
            var ship = ShipStatCalculator.Calculate(Hull("Cutlass"), modules, 10, 10, 50);
            var defense = SpaceCombatMath.Defense(ship.Defense, 20);
            return SpaceCombatMath.DamageRange(attack, weapon.Dmg, fighter.Perception, defense, 20, false, weapon.Rank).Maximum;
        }

        var adaptive = Fit(ShipModulePowerType.Low, 1, "sm_resall_45");
        var withoutPlating = MaximumDamage(adaptive);
        var withPlating = MaximumDamage(adaptive, Fit(ShipModulePowerType.Low, 2, "sm_plate_45"));

        SpaceCombatMath.DamageRange(attack, weapon.Dmg, fighter.Perception, 30, 20, false, weapon.Rank).Maximum
            .Should().Be(85, "before the split: 10 hull + VIT 20 = 30 Defense, the 3.625 ratio cap");
        withoutPlating.Should().Be(37, "10 hull + 65 built-in + VIT 20 = 95 Defense against 150 Attack");
        withPlating.Should().Be(31, "with Hull Plating X the total is 111, as it was when Hull Plating carried all 81");
    }
}
