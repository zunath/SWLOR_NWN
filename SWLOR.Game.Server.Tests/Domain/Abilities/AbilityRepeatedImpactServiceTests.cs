using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The recurring and batched impacts a cast captures: each runs as its own impact through the lifecycle, hands its summary to
/// the hit riders, and puts back the impact that was in progress when it ran.
/// </summary>
[TestFixture]
public class AbilityRepeatedImpactServiceTests : AbilityServiceTestBase
{
    [Test]
    public void A_pulse_begins_and_ends_its_impact_through_the_lifecycle_then_hands_the_summary_to_the_hit_riders()
    {
        var calls = new List<string>();
        object?[]? begun = null;
        var lifecycle = ScriptedService.Create<IAbilityImpactLifecycleService>(calls, (member, arguments) =>
        {
            if (member == nameof(IAbilityImpactLifecycleService.BeginAbilityImpact))
                begun = arguments;
            return member == nameof(IAbilityImpactLifecycleService.EndAbilityImpact) ? new AbilityImpactSummary() : null;
        });
        var part = new AbilityRepeatedImpactService(lifecycle, ImpactState, ScriptedService.Create<ICombatRecorderService>(calls),
            ScriptedService.Create<IAbilityDamageDeliveryService>(calls), ScriptedService.Create<ICombatAbilityHitRidersService>(calls));
        var ability = Hostile();
        Lifecycle.BeginAbilityImpact(Caster, ability);
        var cast = ImpactState.GetTrackedAbilityImpact(Caster);

        var pulse = part.CaptureRepeatedAbilityImpact(Caster, () => calls.Add("Pulse()"), baseDamage: 10);
        calls.Select(Member).Should().Equal(nameof(IAbilityImpactLifecycleService.PrepareCombatImpactDamageBonuses));
        calls.Clear();
        pulse();

        calls.Select(Member).Should().Equal(
            "BeginAbilityAttribution",
            nameof(IAbilityImpactLifecycleService.BeginAbilityImpact),
            "Pulse",
            nameof(IAbilityImpactLifecycleService.EndAbilityImpact),
            "get_IsRecording",
            "ApplyAbilityImpactEffects");
        begun.Should().NotBeNull().And.HaveCount(15, "the pulse begins with the bonuses already resolved");
        begun![0].Should().Be(Caster);
        begun[1].Should().BeSameAs(ability);
        begun[2].Should().Be(0);
        begun[3].Should().Be(0);
        begun[7].Should().Be(false, "a pulse is not an attack attempt");
        begun[10].Should().BeSameAs(cast.Sequence);
        ImpactState.GetTrackedAbilityImpact(Caster).Should().BeSameAs(cast);
    }

    [Test]
    public void A_pulse_puts_back_the_impact_in_progress_and_hands_its_summary_to_the_hit_riders()
    {
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        var cast = ImpactState.GetTrackedAbilityImpact(Caster);
        var pulse = RepeatedImpact.CaptureRepeatedAbilityImpact(Caster, () => Bench.Log.Add("Pulse"));
        Bench.Log.Clear();

        pulse();

        LogOf("Pulse", "ApplyAbilityImpactEffects").Should().Equal("Pulse", $"ApplyAbilityImpactEffects:{Caster}:0");
        ImpactState.GetTrackedAbilityImpact(Caster).Should().BeSameAs(cast);
    }

    [Test]
    public void A_capture_with_no_impact_in_progress_runs_the_impact_as_it_is()
    {
        var runs = 0;
        Action impact = () => runs++;

        var captured = RepeatedImpact.CaptureRepeatedAbilityImpact<int>(Caster, _ => impact());
        captured(0);

        runs.Should().Be(1);
        LogOf("ApplyAbilityImpactEffects").Should().BeEmpty("nothing was tracked, so there is no summary to hand on");
    }

    [Test]
    public void A_batch_hands_its_summary_to_the_hit_riders_once_on_its_final_impact()
    {
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        var cast = ImpactState.GetTrackedAbilityImpact(Caster);
        var seen = new List<uint>();
        var apply = RepeatedImpact.CaptureRepeatedAbilityImpactBatch<uint>(Caster, seen.Add)(2);
        Bench.Log.Clear();

        apply(Target);
        LogOf("ApplyAbilityImpactEffects").Should().BeEmpty("the batch has one impact left");
        apply(Other);

        seen.Should().Equal(Target, Other);
        LogOf("ApplyAbilityImpactEffects").Should().Equal($"ApplyAbilityImpactEffects:{Caster}:0");
        ImpactState.GetTrackedAbilityImpact(Caster).Should().BeSameAs(cast);
    }

    [Test]
    public void A_pulse_of_a_dead_caster_does_nothing_unless_it_may_outlive_the_caster()
    {
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        var runs = 0;
        var living = RepeatedImpact.CaptureRepeatedAbilityImpact(Caster, () => runs++);
        var corpse = RepeatedImpact.CaptureRepeatedAbilityImpact(Caster, () => runs++, requiresLivingActivator: false);
        Bench.Hp[Caster] = 0;
        Bench.Log.Clear();

        living();
        runs.Should().Be(0);
        LogOf("ApplyAbilityImpactEffects").Should().BeEmpty();

        corpse();
        runs.Should().Be(1);
    }

    private static string Member(string call) => call[..call.IndexOf('(')];
}
