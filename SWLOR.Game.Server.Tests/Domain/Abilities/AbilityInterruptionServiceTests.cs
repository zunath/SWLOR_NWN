using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The reload hook of the ability interruption part (P5-16u2): it interrupts every creature that has a cast, from a snapshot of the
/// activators, so an interruption that releases its activation does not change the list it walks.
/// </summary>
[TestFixture]
public class AbilityInterruptionServiceTests
{
    private sealed class Seams : AbilityInterruptionService
    {
        private readonly IAbilityImpactState _state;

        public Seams(IAbilityImpactState state)
            : base(state, null!, null!, null!, null!, null!, null!, null!, null!)
        {
            _state = state;
        }

        public List<uint> Interrupted { get; } = new();

        protected override void InterruptActivationForReload(uint activator)
        {
            Interrupted.Add(activator);
            _state.RemoveActiveAbilityActivation(activator);
        }
    }

    [Test]
    public void The_hook_interrupts_every_creature_with_a_cast_and_leaves_the_others_alone()
    {
        var store = new AbilityImpactStore();
        store.SetActiveAbilityActivation(11, new AbilityActiveActivation { ActivationId = "a" });
        store.SetActiveAbilityActivation(12, new AbilityActiveActivation { ActivationId = "b" });
        store.SetQueuedWeaponTraits(13, null!);
        var interruption = new Seams(store);

        interruption.QuiesceForReload(new uint[] { 13 });

        interruption.Interrupted.Should().BeEquivalentTo(new uint[] { 11, 12 });
        store.GetActiveAbilityActivators().Should().BeEmpty();
    }

    [Test]
    public void The_hook_does_nothing_when_no_creature_has_a_cast()
    {
        var interruption = new Seams(new AbilityImpactStore());

        interruption.QuiesceForReload(Array.Empty<uint>());

        interruption.Interrupted.Should().BeEmpty();
    }
}
