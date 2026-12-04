using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The resume target and the delayed resume of the ability activation steps (P5-16u2): a companion resumes on its authorized
/// target, a delay is scheduled unless a player's attack lost its target, and the scheduled call resumes through the listener.
/// </summary>
[TestFixture]
public class AbilityActivationStepsResumeTests
{
    private AbilityStepsHarness _harness = null!;

    [SetUp]
    public void SetUp() => _harness = new AbilityStepsHarness();

    [TearDown]
    public void TearDown() => _harness.Dispose();

    private static void RunDelayed(AbilityStepsHarness harness)
    {
        var call = harness.Engine.CallsTo("DelayCommand").Single();
        ((Action)call.Arguments[1]!)();
    }

    [Test]
    public void A_companion_resumes_on_the_target_its_owner_authorized()
    {
        _harness.Companions.Add(AbilityStepsHarness.Activator);
        _harness.CompanionTarget = AbilityStepsHarness.Target;

        var target = _harness.Steps.GetResumeAttackTarget(
            AbilityStepsHarness.Activator, AbilityStepsHarness.Other, new AbilityDetail());

        target.Should().Be(AbilityStepsHarness.Target);
    }

    [Test]
    public void A_player_whose_attack_target_is_gone_does_not_schedule_a_resume()
    {
        _harness.ValidObjects(AbilityStepsHarness.Activator);
        _harness.Engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! == AbilityStepsHarness.Activator);

        _harness.Steps.ResumeAttackAfterDelay(AbilityStepsHarness.Activator, AbilityStepsHarness.Invalid, 2f);

        _harness.Engine.CountOf("DelayCommand").Should().Be(0);
    }

    [Test]
    public void A_creature_of_a_player_whose_attack_target_is_gone_does_not_schedule_a_resume()
    {
        _harness.ValidObjects(AbilityStepsHarness.Activator, AbilityStepsHarness.Other);
        _harness.Engine.SetReturnHandler("GetMaster", args => AbilityStepsHarness.Other);
        _harness.Engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! == AbilityStepsHarness.Other);

        _harness.Steps.ResumeAttackAfterDelay(AbilityStepsHarness.Activator, AbilityStepsHarness.Invalid, 2f);

        _harness.Engine.CountOf("DelayCommand").Should().Be(0);
    }

    [Test]
    public void A_registered_companion_schedules_its_resume_even_with_no_target()
    {
        _harness.Companions.Add(AbilityStepsHarness.Activator);
        _harness.Engine.SetReturnHandler("GetIsPC", args => true);

        _harness.Steps.ResumeAttackAfterDelay(AbilityStepsHarness.Activator, AbilityStepsHarness.Invalid, 1.5f, false);

        _harness.Engine.CallsTo("DelayCommand").Single().Arguments[0].Should().Be(1.5f);
        RunDelayed(_harness);
        _harness.Log.Should().Equal($"Resume:{AbilityStepsHarness.Activator}:{AbilityStepsHarness.Invalid}:False");
    }

    [Test]
    public void An_autonomous_creature_schedules_its_resume_even_when_the_saved_target_is_gone()
    {
        _harness.ValidObjects(AbilityStepsHarness.Activator);

        _harness.Steps.ResumeAttackAfterDelay(AbilityStepsHarness.Activator, AbilityStepsHarness.Target, 3f);

        _harness.Log.Should().BeEmpty("the resume waits for the delay");
        RunDelayed(_harness);
        _harness.Log.Should().Equal($"Resume:{AbilityStepsHarness.Activator}:{AbilityStepsHarness.Target}:True");
    }

    [Test]
    public void A_player_with_a_live_target_schedules_its_resume()
    {
        _harness.ValidObjects(AbilityStepsHarness.Activator, AbilityStepsHarness.Target);
        _harness.Engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! == AbilityStepsHarness.Activator);

        _harness.Steps.ResumeAttackAfterDelay(AbilityStepsHarness.Activator, AbilityStepsHarness.Target, 2f);

        RunDelayed(_harness);
        _harness.Log.Should().Equal($"Resume:{AbilityStepsHarness.Activator}:{AbilityStepsHarness.Target}:True");
    }
}
