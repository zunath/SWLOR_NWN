using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The callers of the queued weapon ability part (P5-16u3, D6 of the UsePerkFeat split map): the death service takes the clearing port
/// as a listener list and calls its implementers once, at the old call site, with the player it was given; companion control takes
/// the dequeue part directly and asks it once, without a message, when abilities are disabled.
/// </summary>
[TestFixture]
public class QueuedWeaponAbilityClearingConsumerTests
{
    private const uint Player = 501;

    private sealed class DeathSeam : DeathService
    {
        public DeathSeam(IEnumerable<IQueuedWeaponAbilityClearing> clearings)
            : base(null!, null!, null!, null!, null!, null!, null!, null!, Array.Empty<ICreatureRevivedListener>(), null!, null!, clearings, Array.Empty<IPlayerDeathListener>())
        {
        }

        public void Clear(uint player) => ClearQueuedAbility(player);
    }

    private sealed class CompanionSeam : CompanionControlService
    {
        public CompanionSeam(ICombatWeaponAbilityDequeueService dequeue)
            : base(null!, null!, null!, null!, null!, null!, null!, null!, null!, dequeue, Array.Empty<IAbilityActivationInterruption>())
        {
        }

        public void Dequeue(uint companion) => DequeueWeaponAbility(companion);
    }

    private sealed class RecordingDequeue : ICombatWeaponAbilityDequeueService
    {
        public List<string> Calls { get; } = new();

        public void DequeueWeaponAbility(uint target, bool sendMessage = true, string? expectedAbilityId = null) =>
            Calls.Add($"{target} {sendMessage} {expectedAbilityId ?? "any"}");
    }

    [Test]
    public void The_death_service_calls_its_one_implementer_once_with_the_player()
    {
        var clearing = new RecordingQueuedWeaponAbilityClearing();

        new DeathSeam(new[] { clearing }).Clear(Player);

        clearing.Calls.Should().Equal(Player);
    }

    [Test]
    public void The_death_service_calls_every_registered_implementer_in_order()
    {
        var first = new RecordingQueuedWeaponAbilityClearing();
        var second = new RecordingQueuedWeaponAbilityClearing();

        new DeathSeam(new[] { first, second }).Clear(Player);

        first.Calls.Should().Equal(Player);
        second.Calls.Should().Equal(Player);
    }

    [Test]
    public void The_death_service_with_no_implementer_clears_nothing()
    {
        var clear = () => new DeathSeam(Array.Empty<IQueuedWeaponAbilityClearing>()).Clear(Player);

        clear.Should().NotThrow();
    }

    [Test]
    public void The_registered_implementer_of_the_container_is_the_queued_part_itself()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        var clearings = provider.GetServices<IQueuedWeaponAbilityClearing>().ToArray();

        clearings.Should().ContainSingle().Which.Should()
            .BeSameAs(provider.GetRequiredService<ICombatQueuedWeaponAbilityService>());
    }

    [Test]
    public void Companion_control_asks_the_dequeue_part_once_without_a_message()
    {
        var dequeue = new RecordingDequeue();

        new CompanionSeam(dequeue).Dequeue(Player);

        dequeue.Calls.Should().Equal($"{Player} False any");
    }
}
