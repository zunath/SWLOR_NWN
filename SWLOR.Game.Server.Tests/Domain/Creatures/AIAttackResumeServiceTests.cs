using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Creatures;

/// <summary>
/// The Creatures attack resume part (P5-16u2): its boot handler hands the ability activation steps the part as the listener of the
/// attack resume, so the steps reach it without naming it, and the resume of an invalid creature ends before any service is asked.
/// </summary>
[TestFixture]
public class AIAttackResumeServiceTests
{
    private IDisposable _engineScope = null!;

    [SetUp]
    public void SetUp() => _engineScope = NWScriptRuntime.Override(new FakeNWScript());

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private static AbilityActivationStepsService Steps() =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!);

    [Test]
    public void The_boot_handler_registers_the_part_with_the_steps_as_their_attack_resume_listener()
    {
        var steps = Steps();
        var resume = new AIAttackResumeService(null!, null!, null!, null!, steps);

        var before = () => steps.ResumeAttack(1, 2);
        before.Should().Throw<InvalidOperationException>("no listener is registered yet");

        resume.RegisterAttackResume();

        var after = () => steps.ResumeAttack(1, 2);
        after.Should().NotThrow("the part answers the resume and an invalid creature ends it at once");
    }

    [Test]
    public void The_boot_handler_run_again_after_a_reload_keeps_one_entry()
    {
        var steps = Steps();
        var resume = new AIAttackResumeService(null!, null!, null!, null!, steps);

        resume.RegisterAttackResume();
        resume.RegisterAttackResume();

        var run = () => steps.ResumeAttack(1, 2);
        run.Should().NotThrow();
    }
}
