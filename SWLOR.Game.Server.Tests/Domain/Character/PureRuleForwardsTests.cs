using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Research;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// P5-12c (map decision D3). The service members that are one-line forwards to a pure rule are replaced, at the call, by the rule.
/// Each forward is pinned here over every input, so a later change to a forward fails this fixture and the callers that were
/// redirected (the seven service-free helpers, <see cref="CreatureStatusEffect"/> and the fishing lifecycle) never drift from
/// what the service answers. The helpers' own results are pinned against the rules they now call.
/// </summary>
[TestFixture]
public class PureRuleForwardsTests
{
    private static readonly int[] Levels = { 0, 1, 2, 5, 10, 25, 49, 50, 99, 100 };
    private static readonly int[] Stats = { -5, 0, 1, 7, 20, 100, 250 };
    private static readonly int[] Bonuses = { -10, 0, 3, 40, 500 };

    private FacadeContainer _container = null!;

    private IStatService Stat => _container.Get<IStatService>();
    private ICombatRatingService CombatRating => _container.Get<ICombatRatingService>();
    private ISkillXPService SkillXP => _container.Get<ISkillXPService>();
    private IResistanceService Resistance => _container.Get<IResistanceService>();

    [OneTimeSetUp]
    public void BuildContainer() => _container = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeContainer() => _container.Dispose();

    [Test]
    public void The_stat_metadata_forwards_answer_what_the_rules_answer_for_every_stat_type()
    {
        foreach (var stat in Enum.GetValues<StatType>())
        {
            Stat.GetStatTypeCategory(stat).Should().Be(StatRules.GetStatTypeCategory(stat), stat.ToString());
            Stat.GetStatTypeAggregation(stat).Should().Be(StatRules.GetStatTypeAggregation(stat), stat.ToString());
            Stat.GetStatTypeDeflectionSource(stat).Should().Be(StatRules.GetStatTypeDeflectionSource(stat), stat.ToString());
            Stat.GetGrantedDeflectionStatType(stat).Should().Be(StatRules.GetGrantedDeflectionStatType(stat), stat.ToString());
        }
    }

    [Test]
    public void AggregateStatAdjustment_forwards_over_every_stat_type_and_a_grid_of_values()
    {
        int[] values = { -4, -1, 0, 1, 2, 3, 5, 12 };
        foreach (var stat in Enum.GetValues<StatType>())
        foreach (var current in values)
        foreach (var adjustment in values)
            Stat.AggregateStatAdjustment(stat, current, adjustment)
                .Should().Be(StatRules.AggregateStatAdjustment(stat, current, adjustment), $"{stat} {current} {adjustment}");
    }

    [Test]
    public void IsBeneficialStatAdjustment_forwards_over_every_stat_type_and_value_sign()
    {
        foreach (var stat in Enum.GetValues<StatType>())
        foreach (var value in new[] { -100, -1, 0, 1, 100 })
            Stat.IsBeneficialStatAdjustment(stat, value)
                .Should().Be(StatRules.IsBeneficialStatAdjustment(stat, value), $"{stat} {value}");
    }

    [Test]
    public void The_combat_rating_forwards_answer_what_the_rules_answer_over_a_grid()
    {
        foreach (var level in Levels)
        foreach (var stat in Stats)
        foreach (var bonus in Bonuses)
        {
            CombatRating.GetAttack(level, stat, bonus).Should().Be(StatRules.GetAttack(level, stat, bonus));
            CombatRating.GetAccuracy(level, stat, bonus).Should().Be(StatRules.GetAccuracy(level, stat, bonus));
            CombatRating.GetEvasion(level, stat, bonus).Should().Be(StatRules.GetEvasion(level, stat, bonus));
            CombatRating.CalculateDefense(stat, level, bonus).Should().Be(StatRules.CalculateDefense(stat, level, bonus));
        }
    }

    [Test]
    public void GetDeltaXP_forwards_over_every_delta_the_chart_can_be_asked()
    {
        for (var delta = -60; delta <= 60; delta++)
            SkillXP.GetDeltaXP(delta).Should().Be(SkillXPChart.GetDeltaXP(delta), delta.ToString());
    }

    [Test]
    public void The_resistance_cost_table_forwards_answer_what_the_rules_answer()
    {
        for (var resistance = -150; resistance <= 150; resistance++)
            Resistance.EncodeItemPropertyCostTableValue(resistance)
                .Should().Be(ResistanceRules.EncodeItemPropertyCostTableValue(resistance), resistance.ToString());

        for (var value = -5; value <= 260; value++)
            Resistance.DecodeItemPropertyCostTableValue(value)
                .Should().Be(ResistanceRules.DecodeItemPropertyCostTableValue(value), value.ToString());
    }

    [Test]
    public void GatheringLevels_pay_the_chart_xp_of_the_level_against_the_rank()
    {
        for (var tier = 0; tier <= 6; tier++)
        for (var rank = 0; rank <= 100; rank += 5)
        {
            GatheringLevels.XpPerUnit(tier, rank).Should().Be(SkillXPChart.GetDeltaXP(GatheringLevels.ForTier(tier) - rank));
            GatheringLevels.RefiningXp(100, tier, rank, 3).Should().Be(
                (int)Math.Round(
                    100d * 3 * SkillXPChart.GetDeltaXP(GatheringLevels.ForTier(tier) - rank) / SkillXPChart.GetDeltaXP(0),
                    MidpointRounding.AwayFromZero));
        }
    }

    [Test]
    public void ResearchXpRules_start_from_the_chart_xp_of_the_recipe_level_against_the_rank()
    {
        for (var level = 0; level <= 100; level += 4)
        for (var rank = 0; rank <= 100; rank += 4)
            ResearchXpRules.BaseXp(level, rank).Should().Be(SkillXPChart.GetDeltaXP(level - rank));
    }

    [Test]
    public void StatusEffectSelectors_call_beneficial_by_the_rule_for_every_stat_type()
    {
        foreach (var stat in Enum.GetValues<StatType>())
        foreach (var value in new[] { -3, 3 })
        {
            var effect = new ProbeEffect { Persists = false };
            effect.StatGroup.Stats[stat] = value;

            StatusEffectSelectors.IsBeneficialCombatStatusEffect(effect)
                .Should().Be(StatRules.IsBeneficialStatAdjustment(stat, value), $"{stat} {value}");
        }
    }

    [Test]
    public void CreatureStatusEffect_combines_two_effects_by_the_aggregation_of_each_stat_type()
    {
        foreach (var stat in Enum.GetValues<StatType>())
        foreach (var (first, second) in new[] { (2, 3), (1, 6), (4, 4) })
        {
            var tracker = new CreatureStatusEffect();
            var a = new ProbeEffect();
            var b = new ProbeEffect();
            a.StatGroup.Stats[stat] = first;
            b.StatGroup.Stats[stat] = second;
            tracker.Add(a);
            tracker.Add(b);

            var expected = StatRules.GetStatTypeAggregation(stat) == StatTypeAggregation.Additive
                ? first + second
                : StatRules.AggregateStatAdjustment(stat, StatRules.AggregateStatAdjustment(stat, 0, first), second);
            tracker.StatGroup.Stats[stat].Should().Be(expected, $"{stat} {first} {second}");
        }
    }
}
