using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// <c>FindStatusEffect</c> answers what <c>GetStatusEffect&lt;T&gt;</c> answers, including the subclass rule, for a tracked and an
/// untracked creature; <c>CreatureStatusEffect.FindEffect</c> keeps the subclass rule that <c>GetEffect(Type)</c> does not.
/// </summary>
[TestFixture]
public class StatusEffectQueriesTests : StatusEffectServiceTestBase
{
    [Test]
    public void FindStatusEffectReturnsTheEffectOfTheExactType()
    {
        var bleed = new BleedStatusEffect();
        Tracked(Target).Add(bleed);

        Service.FindStatusEffect(Target, typeof(BleedStatusEffect)).Should().BeSameAs(bleed);
        Service.GetStatusEffect<BleedStatusEffect>(Target).Should().BeSameAs(bleed);
    }

    [Test]
    public void FindStatusEffectReturnsNullForAnUntrackedCreature()
    {
        Service.FindStatusEffect(Bystander, typeof(BleedStatusEffect)).Should().BeNull();
        Service.GetStatusEffect<BleedStatusEffect>(Bystander).Should().BeNull();
    }

    [Test]
    public void FindStatusEffectReturnsNullWhenTheTrackedCreatureHasNoEffectOfTheType()
    {
        Tracked(Target).Add(new BleedStatusEffect());

        Service.FindStatusEffect(Target, typeof(PoisonStatusEffect)).Should().BeNull();
        Service.GetStatusEffect<PoisonStatusEffect>(Target).Should().BeNull();
    }

    [Test]
    public void FindStatusEffectFindsNothingForTheInvalidKeysType()
    {
        Tracked(Target).Add(new BleedStatusEffect());
        var invalidType = new StatusEffectKeyTable().GetStatusEffectType(StatusEffectKey.Invalid);

        invalidType.Should().BeNull();
        Service.FindStatusEffect(Target, invalidType).Should().BeNull();
        Service.GetStatusEffect(Target, invalidType).Should().BeNull("the exact-type read also finds nothing for no type");
    }

    [Test]
    public void FindStatusEffectMatchesASubclassAsTheGenericReadDoes()
    {
        var bleed = new BleedStatusEffect();
        Tracked(Target).Add(bleed);

        Service.FindStatusEffect(Target, typeof(StatusEffectBase)).Should().BeSameAs(bleed);
        Service.GetStatusEffect<StatusEffectBase>(Target).Should().BeSameAs(bleed);
        Service.GetStatusEffect(Target, typeof(StatusEffectBase)).Should().BeNull("the Type read matches the exact class only");
    }

    [Test]
    public void FindStatusEffectAnswersWhatTheGenericReadAnswersForEveryKeyOnACreatureHoldingOneOfEach()
    {
        var tracker = Tracked(Target);
        var table = new StatusEffectKeyTable();
        var keys = Enum.GetValues<StatusEffectKey>().Where(key => key != StatusEffectKey.Invalid).ToList();
        foreach (var key in keys)
            tracker.Add((IStatusEffect)Activator.CreateInstance(table.GetStatusEffectType(key))!);

        foreach (var key in keys)
        {
            var type = Service.GetStatusEffectType(key);
            var found = Service.FindStatusEffect(Target, type);

            found.Should().NotBeNull();
            found!.GetType().Should().Be(type);
        }
    }

    [Test]
    public void FindEffectKeepsTheSubclassRuleAndGetEffectOfATypeKeepsTheExactRule()
    {
        var tracker = new CreatureStatusEffect();
        var bleed = new BleedStatusEffect();
        tracker.Add(bleed);

        tracker.FindEffect(typeof(BleedStatusEffect)).Should().BeSameAs(bleed);
        tracker.FindEffect(typeof(StatusEffectBase)).Should().BeSameAs(bleed);
        tracker.FindEffect(typeof(PoisonStatusEffect)).Should().BeNull();
        tracker.GetEffect(typeof(StatusEffectBase)).Should().BeNull();
        tracker.GetEffect<StatusEffectBase>().Should().BeSameAs(bleed);
    }
}
