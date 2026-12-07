using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The weapon use step (P5-16u4, cut U of the UsePerkFeat split map): the weapon block of <c>TryUseAbility</c> as its own method,
/// through scripted neighbours that write each call into one ordered log. It returns <c>true</c> as the block did, whether the
/// activation action allowed the queue or refused it.
/// </summary>
[TestFixture]
public class AbilityWeaponUseServiceTests
{
    private const uint Activator = 801;
    private const uint Target = 802;
    private const FeatType Feat = (FeatType)9201;

    private readonly List<string> _calls = new();
    private BuildMessageDelegate? _message;
    private AbilityWeaponUseService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _calls.Clear();
        _message = null;
        _service = new AbilityWeaponUseService(
            ScriptedService.Create<ICombatQueuedAbilityBonusService>(_calls),
            ScriptedService.Create<IAbilityActivationStepsService>(_calls),
            ScriptedService.Create<IMessagingService>(_calls, (member, args) =>
            {
                if (member == "SendMessageNearbyToPlayers" && args[1] is BuildMessageDelegate build)
                    _message = build;
                return null;
            }),
            ScriptedService.Create<IPlayerNameService>(_calls, (member, args) =>
                member == "GetDisplayName" ? $"player{args[1]}" : null),
            ScriptedService.Create<IAbilityWeaponQueueService>(_calls),
            ScriptedService.Create<ICombatAbilityActivationService>(_calls));
    }

    private static AbilityDetail Ability(AbilityActivationAction? action, bool displaysMessage = true) => new()
    {
        Name = "Guard Counter I",
        AbilityLevel = 3,
        DisplaysActivationMessage = displaysMessage,
        ActivationAction = action
    };

    private static Location Nowhere() => EngineStructures.Create<Location>(0);

    [Test]
    public void An_ability_without_an_action_is_queued_after_the_bonuses_are_cleared_and_the_use_is_tracked()
    {
        var ability = Ability(null);

        _service.QueueReadiedWeaponAbility(Activator, Target, Feat, Nowhere(), ability).Should().BeTrue();

        _calls.Select(call => call[..call.IndexOf('(')]).Should().Equal(
            "ClearQueuedWeaponAbilityActivationBonuses",
            "SendMessageNearbyToPlayers",
            "QueueWeaponAbility",
            "TrackQueuedWeaponAbilityUse");
        _calls[2].Should().Be($"QueueWeaponAbility({Activator}, {Target}, {ability}, {Feat})");
        _calls[3].Should().Be($"TrackQueuedWeaponAbilityUse({Activator}, {ability})");
    }

    [Test]
    public void The_action_gets_the_activator_the_target_the_ability_level_and_the_location()
    {
        uint seenActivator = 0, seenTarget = 0;
        var seenLevel = 0;
        var location = Nowhere();
        Location? seenLocation = null;
        var ability = Ability((activator, target, level, targetLocation) =>
        {
            seenActivator = activator;
            seenTarget = target;
            seenLevel = level;
            seenLocation = targetLocation;
            return true;
        });

        _service.QueueReadiedWeaponAbility(Activator, Target, Feat, location, ability).Should().BeTrue();

        (seenActivator, seenTarget, seenLevel).Should().Be((Activator, Target, 3));
        seenLocation.Should().Be(location);
        _calls.Should().Contain(call => call.StartsWith("QueueWeaponAbility("));
    }

    [Test]
    public void A_refused_action_clears_every_bonus_and_the_idle_snapshots_and_still_counts_as_used()
    {
        var ability = Ability((_, _, _, _) => false);

        _service.QueueReadiedWeaponAbility(Activator, Target, Feat, Nowhere(), ability).Should().BeTrue();

        _calls.Should().Equal(
            $"ClearQueuedWeaponAbilityActivationBonuses({Activator})",
            $"ClearQueuedWeaponAbilityActivationBonuses({Activator})",
            $"ClearQueuedWeaponAbilityAttemptBonuses({Activator})",
            $"ClearAbilityActivationIdleSnapshots({Activator})");
    }

    [Test]
    public void An_ability_that_hides_its_activation_message_is_queued_without_telling_players()
    {
        var ability = Ability(null, displaysMessage: false);

        _service.QueueReadiedWeaponAbility(Activator, Target, Feat, Nowhere(), ability).Should().BeTrue();

        _calls.Should().NotContain(call => call.StartsWith("SendMessageNearbyToPlayers("));
        _calls.Should().Contain($"QueueWeaponAbility({Activator}, {Target}, {ability}, {Feat})");
    }

    [Test]
    public void The_message_names_the_activator_as_the_receiver_sees_it_and_the_ability()
    {
        var ability = Ability(null);

        _service.QueueReadiedWeaponAbility(Activator, Target, Feat, Nowhere(), ability);

        _message.Should().NotBeNull();
        _message!(900).Should().Be("player801 queues Guard Counter I for the next attack.");
    }
}
