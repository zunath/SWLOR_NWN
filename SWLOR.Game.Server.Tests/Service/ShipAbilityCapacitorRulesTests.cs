using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition.Piloting;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>Piloting abilities pay ship capacitor, and the pilot's base STM budget moves into the ship (plan section 5).</summary>
public class ShipAbilityCapacitorRulesTests
{
    [TestCase(0, 10)]
    [TestCase(10, 25)]
    [TestCase(11, 26)]
    [TestCase(20, 40)]
    public void PilotCapacitor_IsTheGroundsBaseMaxStamina(int might, int expected)
    {
        ShipAbilityCapacitorRules.PilotCapacitor(might).Should().Be(expected, "10 + MGT x 3 / 2");
    }

    [TestCase(0, 10 / 30.0)]
    [TestCase(10, 12 / 30.0)]
    [TestCase(20, 15 / 30.0)]
    public void PilotCapacitorRegen_IsTheGroundsBaseStaminaRegen(int might, double expected)
    {
        ShipAbilityCapacitorRules.PilotCapacitorRegenPerSecond(might).Should().BeApproximately(expected, 1e-9,
            "(10 + MGT / 4) every 30 s");
    }

    [Test]
    public void Cost_TakesTheDiscountButNeverGoesBelowZero()
    {
        ShipAbilityCapacitorRules.Cost(8, 0).Should().Be(8);
        ShipAbilityCapacitorRules.Cost(8, -3).Should().Be(5, "Evasive Reload takes 3 off the next hostile ability");
        ShipAbilityCapacitorRules.Cost(2, -3).Should().Be(0);
        ShipAbilityCapacitorRules.Cost(0, -3).Should().Be(0, "a free ability stays free");
    }

    [Test]
    public void Refund_KeepsOneCapacitorOfTheCostPaid()
    {
        ShipAbilityCapacitorRules.Refund(10, 0, 4).Should().Be(4, "Double Shot III restores 4 of its 10");
        ShipAbilityCapacitorRules.Refund(4, 0, 2).Should().Be(2, "Double Shot I restores 2 of its 4");
        ShipAbilityCapacitorRules.Refund(4, 2, 2).Should().Be(1, "the second crit of the same use returns what is left less 1");
        ShipAbilityCapacitorRules.Refund(1, 0, 4).Should().Be(0, "a use that cost 1 returns nothing");
        ShipAbilityCapacitorRules.Refund(0, 0, 4).Should().Be(0);
    }

    [Test]
    public void PilotMight_AddsCapacitorAfterTheHullsPercentBonus()
    {
        var hull = RevampShipCatalog.Hulls.First(h => h.CapacitorPercent != 0);
        var fits = Array.Empty<ShipFittedModule>();

        var weak = ShipStatCalculator.Calculate(hull, fits, 10, 0, 0);
        var strong = ShipStatCalculator.Calculate(hull, fits, 10, 20, 0);

        (strong.MaxCapacitor - weak.MaxCapacitor).Should().Be(30, "20 MGT is worth 30 capacitor on any hull");
        strong.CapacitorRegenPerSecond.Should().Be(weak.CapacitorRegenPerSecond,
            "the MGT regen is added where the ship regenerates (Space.GetShipCapacitorRegenPerSecond)");
    }

    [Test]
    public void EverySpaceAbility_PaysCapacitorAndNoStamina()
    {
        var abilities = typeof(PilotingAbilityConfiguration).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(PilotingAbilityConfiguration).Namespace &&
                           typeof(IAbilityListDefinition).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities().Values)
            .ToList();

        abilities.Should().NotBeEmpty();
        foreach (var ability in abilities)
        {
            ability.CanBeUsedInSpace.Should().BeTrue(ability.Name);
            ability.Requirements.OfType<AbilityRequirementStamina>().Should().BeEmpty($"{ability.Name} spends no STM");
            ability.Requirements.OfType<AbilityRequirementFP>().Should().BeEmpty($"{ability.Name} spends no FP");
        }

        abilities.Count(a => a.Requirements.OfType<AbilityRequirementShipCapacitor>().Any())
            .Should().BeGreaterThan(30, "every Piloting ability but the goads and the free orders pays capacitor");
    }
}
