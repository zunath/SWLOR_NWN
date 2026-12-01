using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The Containment Net numbers the suppression logic reads, moved from the status effect class into <see cref="ContainmentNetRules"/>.
/// </summary>
[TestFixture]
public class ContainmentNetRulesTests
{
    [Test]
    public void TheMaximumPenaltyIsTenPercentOnTheRulesAndTheEffect()
    {
        ContainmentNetRules.MaximumDamagePenaltyPercent.Should().Be(10);
    }

    [TestCase(3, 3, -10, true)]
    [TestCase(4, 3, -10, true)]
    [TestCase(2, 3, -10, false)]
    [TestCase(3, 0, -10, false)]
    [TestCase(3, -1, -10, false)]
    [TestCase(3, 3, 0, false)]
    public void ShouldRemainActiveNeedsRequiredStacksAndAnAdjustment(int stacks, int required, int adjustment, bool expected)
    {
        ContainmentNetRules.ShouldRemainActive(stacks, required, adjustment).Should().Be(expected);
    }

    [TestCase(-10, 10, -10)]
    [TestCase(-10, 0, 0)]
    [TestCase(-10, -5, 0)]
    [TestCase(-5, 5, -5)]
    [TestCase(-15, 10, -10)]
    [TestCase(0, 10, 0)]
    [TestCase(7, 0, 7)]
    public void TheCappedAdjustmentNeverExceedsTheRemainingPenalty(int adjustment, int remaining, int expected)
    {
        ContainmentNetRules.GetCappedDamageAdjustment(adjustment, remaining).Should().Be(expected);
    }

    [Test]
    public void TheEffectShowsItsAdjustmentAndSourceThroughTheCapabilityInterface()
    {
        var effect = new ContainmentNetStatusEffect(-6);

        effect.Should().BeAssignableTo<IContainmentNetStatusEffect>();
        ((IContainmentNetStatusEffect)effect).DamageAdjustmentPercent.Should().Be(-6);
        ((IContainmentNetStatusEffect)effect).StatGroup.Stats[StatType.DamageDealtPercentAdjustment].Should().Be(-6);
    }
}
