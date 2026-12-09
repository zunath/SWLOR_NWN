using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The callers that take the interruption port as a listener list (P5-16u2, D6 of the UsePerkFeat split map) call their one implementer
/// once, at the old call site, with the arguments they were given, and answer what it answered.
/// </summary>
[TestFixture]
public class AbilityActivationInterruptionConsumerTests
{
    private const uint Actor = 401;

    private sealed class PistolSeam : TwinPistolAbilityService
    {
        public PistolSeam(IEnumerable<IAbilityActivationInterruption> interruptions)
            : base(FacadeForwarder.For<IPairedRangedTraitsService>(), FacadeForwarder.For<ITwinPistolMasteryService>(),
                FacadeForwarder.For<IAbilityService>(), FacadeForwarder.For<IStatusEffectService>(),
                FacadeForwarder.For<ICombatQueriesService>(), FacadeForwarder.For<ICombatResourcesService>(),
                FacadeForwarder.For<IAbilityImpactState>(), FacadeForwarder.For<IAbilityRepeatedImpactService>(),
                FacadeForwarder.For<ICombatShotProfileService>(), FacadeForwarder.For<ICombatPairedRangedPresentationService>(),
                interruptions, new IAttackCycleCancellation[] { FacadeForwarder.For<ICombatPairedRangedCycleService>(), FacadeForwarder.For<ICombatOffHandCycleService>() })
        {
        }

        public bool Interrupt(uint actor, string activationId, CombatRecordInterruptCause cause) =>
            InterruptAbilityActivation(actor, activationId, cause);
    }

    private sealed class CompanionSeam : CompanionControlService
    {
        public CompanionSeam(IEnumerable<IAbilityActivationInterruption> interruptions)
            : base(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, interruptions)
        {
        }

        public bool Interrupt(uint activator) => InterruptAbilityActivation(activator);
    }

    [Test]
    public void The_twin_pistol_ability_calls_its_one_implementer_once_and_returns_its_answer()
    {
        var interruption = new RecordingAbilityInterruption { Result = true };
        var pistol = new PistolSeam(new[] { interruption });

        pistol.Interrupt(Actor, "cast", CombatRecordInterruptCause.Died).Should().BeTrue();

        interruption.Calls.Should().Equal($"Interrupt {Actor} cast {CombatRecordInterruptCause.Died}");
    }

    [Test]
    public void The_twin_pistol_ability_answers_false_when_the_implementer_interrupts_nothing()
    {
        var interruption = new RecordingAbilityInterruption { Result = false };
        var pistol = new PistolSeam(new[] { interruption });

        pistol.Interrupt(Actor, "cast", CombatRecordInterruptCause.Other).Should().BeFalse();

        interruption.Calls.Should().HaveCount(1);
    }

    [Test]
    public void Companion_control_calls_its_one_implementer_once_and_returns_its_answer()
    {
        var interruption = new RecordingAbilityInterruption { Result = true };
        var control = new CompanionSeam(new[] { interruption });

        control.Interrupt(Actor).Should().BeTrue();

        interruption.Calls.Should().Equal($"Interrupt {Actor}");
    }
}
