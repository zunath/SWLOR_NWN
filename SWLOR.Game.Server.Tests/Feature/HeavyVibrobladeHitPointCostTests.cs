using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Feature.AbilityDefinition.HeavyVibroblade;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The hit point cost of the Heavy Vibroblade abilities that spend their user's HP: the refusal at 1 HP, the Might-scaled
/// percent, and the payment, made as the user's own action, which never takes the user below 1 HP.
/// </summary>
[TestFixture]
public class HeavyVibrobladeHitPointCostTests
{
    private const uint Activator = 801;

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private List<string> _calls = null!;
    private bool _recording;
    private int _hitPoints;
    private int _might;

    [SetUp]
    public void SetUp()
    {
        _calls = new List<string>();
        _recording = false;
        _hitPoints = 100;
        _might = 0;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetCurrentHitPoints", _ => _hitPoints);
        _engine.SetReturnHandler("GetMaxHitPoints", _ => 200);
        _engine.SetReturnHandler("GetAbilityScore", args => (AbilityType)args[1]! == AbilityType.Might ? _might : 0);
        _engineScope = NWScriptRuntime.Override(_engine);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private HeavyVibrobladeHitPointCost Cost() => new(
        ScriptedService.Create<ICombatRecorderService>(_calls, (member, _) => member == "get_IsRecording" ? _recording : null),
        ScriptedService.Create<ICombatDamageTakenEffectsService>(_calls),
        ScriptedService.Create<ICombatAbilityCostEffectsService>(_calls));

    // Runs the payment the cost assigned to the activator, as the engine would.
    private void RunAssignedPayment()
    {
        var assigned = _engine.CallsTo("AssignCommand").Should().ContainSingle().Subject;
        assigned.Arguments[0].Should().Be(Activator, "the payment is the activator's own action");
        ((Action)assigned.Arguments[1]!)();
    }

    [TestCase(0, "You need more than 1 HP to use this ability.")]
    [TestCase(1, "You need more than 1 HP to use this ability.")]
    [TestCase(2, "")]
    public void An_ability_that_costs_hit_points_is_refused_at_one_hit_point(int hitPoints, string expected)
    {
        _hitPoints = hitPoints;

        HeavyVibrobladeHitPointCost.ValidateCanSpendHitPoints(Activator).Should().Be(expected);
    }

    [TestCase(0, 40)]
    [TestCase(20, 20)]
    [TestCase(27, 13)]
    public void The_percent_scales_down_with_the_activators_might(int might, int expected)
    {
        _might = might;

        HeavyVibrobladeHitPointCost.GetHitPointCostPercent(Activator, 40, 10).Should().Be(expected);
        HeavyVibrobladeHitPointCost.CalculateHitPointCostPercent(40, 10, might).Should().Be(expected);
    }

    [Test]
    public void The_definitions_base_answers_with_the_cost_rules()
    {
        _hitPoints = 1;
        _might = 20;

        DefinitionBase.Validate(Activator).Should().Be(HeavyVibrobladeHitPointCost.ValidateCanSpendHitPoints(Activator));
        DefinitionBase.Percent(Activator, 40, 10).Should().Be(20);
    }

    [Test]
    public void The_payment_is_measured_when_it_lands_and_feeds_the_low_hp_and_spend_riders()
    {
        Cost().SacrificeHitPoints(Activator, 10);
        _engine.CountOf("ApplyEffectToObject").Should().Be(0, "nothing is paid until the assigned action runs");

        RunAssignedPayment();

        _engine.CountOf("ApplyEffectToObject").Should().Be(1);
        _calls.Should().Equal(
            "get_IsRecording()",
            $"ApplyLowHPDamageTakenEffects({Activator}, 20)",
            $"ApplyHitPointSpendAbilityEffects({Activator}, 20, 20)");
    }

    [Test]
    public void The_payment_stops_at_one_hit_point_and_the_spend_riders_see_the_full_cost()
    {
        _hitPoints = 5;
        Cost().SacrificeHitPoints(Activator, 40, 10);

        RunAssignedPayment();

        _calls.Should().Equal(
            "get_IsRecording()",
            $"ApplyLowHPDamageTakenEffects({Activator}, 4)",
            $"ApplyHitPointSpendAbilityEffects({Activator}, 4, 80)");
    }

    [Test]
    public void A_recording_expects_the_payment_before_it_lands()
    {
        _recording = true;
        Cost().SacrificeHitPoints(Activator, 10);

        RunAssignedPayment();

        _calls.Should().StartWith(new[] { "get_IsRecording()", $"ExpectHitPointCost({Activator}, 20)" });
    }

    [Test]
    public void At_one_hit_point_nothing_is_paid()
    {
        _hitPoints = 1;
        Cost().SacrificeHitPoints(Activator, 10);

        RunAssignedPayment();

        _engine.CountOf("ApplyEffectToObject").Should().Be(0);
        _calls.Should().BeEmpty();
    }

    // The Heavy Vibroblade definitions call the cost through their base.
    private sealed class DefinitionBase : HeavyVibrobladeActiveAbilityDefinitionBase
    {
        public static string Validate(uint activator) => ValidateCanSpendHitPoints(activator);

        public static int Percent(uint activator, int basePercent, int minimumPercent) =>
            GetHitPointCostPercent(activator, basePercent, minimumPercent);
    }
}
