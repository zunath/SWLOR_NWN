using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The attack resume list of the ability activation steps (P5-16u2): the Creatures attack resume part registers itself, the steps part
/// calls it once with the arguments it was given, and an empty list is a fault (the <c>StatusEffectService</c> melee listener form).
/// </summary>
[TestFixture]
public class AbilityActivationStepsServiceTests
{
    private const uint Activator = 301;
    private const uint Target = 302;

    private sealed class Listener : IAbilityAttackResumeListener
    {
        public List<(uint Activator, uint Target, bool ClearActions)> Calls { get; } = new();

        public void ResumeAttack(uint activator, uint target, bool clearActions = true) =>
            Calls.Add((activator, target, clearActions));
    }

    private static AbilityActivationStepsService Steps() =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!);

    [Test]
    public void One_registered_listener_is_called_once_with_the_arguments_of_the_resume()
    {
        var steps = Steps();
        var listener = new Listener();
        steps.RegisterAttackResumeListener(listener);

        steps.ResumeAttack(Activator, Target, false);

        listener.Calls.Should().Equal((Activator, Target, false));
    }

    [Test]
    public void The_resume_keeps_the_default_of_clearing_the_actions()
    {
        var steps = Steps();
        var listener = new Listener();
        steps.RegisterAttackResumeListener(listener);

        steps.ResumeAttack(Activator, Target);

        listener.Calls.Should().Equal((Activator, Target, true));
    }

    [Test]
    public void Registering_the_same_listener_twice_keeps_one_entry()
    {
        var steps = Steps();
        var listener = new Listener();
        steps.RegisterAttackResumeListener(listener);
        steps.RegisterAttackResumeListener(listener);

        steps.ResumeAttack(Activator, Target);

        listener.Calls.Should().HaveCount(1);
    }

    [Test]
    public void An_empty_listener_list_throws_instead_of_skipping_the_resume()
    {
        var steps = Steps();

        var resume = () => steps.ResumeAttack(Activator, Target);

        resume.Should().Throw<InvalidOperationException>().WithMessage("No attack resume listener is registered with the activation steps.");
    }
}
