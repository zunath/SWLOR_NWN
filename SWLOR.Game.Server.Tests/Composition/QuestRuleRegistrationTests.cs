using System.Collections;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Composition;

/// <summary>
/// The quest registry and the quest encounters reach the objective checker and the quest lifecycle, and the quest rewards reach the guild giver,
/// through registrations their owners make from boot handlers (P5-12i1, P5-12i2): the checker and the lifecycle read the registry and the guild
/// service sits above the quests, so none can be taken through a constructor. A reload builds a new container and runs the rerun handlers again, so each container's
/// instances hold the registration after its own handlers have run and not before.
/// </summary>
[TestFixture]
public class QuestRuleRegistrationTests
{
    private static List<object> Registered(object service, string field) =>
        ((IList)service.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service)!).Cast<object>().ToList();

    private static void RunTheBootHandlers(FacadeContainer container)
    {
        ((QuestObjectiveService)container.Get<IQuestObjectiveService>()).RegisterQuestRules();
        ((QuestLifecycleService)container.Get<IQuestLifecycleService>()).RegisterQuestLifecycle();
        ((GuildService)container.Get<IGuildService>()).RegisterQuestRewardGiver();
    }

    [Test]
    public void The_checker_and_the_giver_are_registered_by_the_boot_handlers_of_their_services()
    {
        using var container = new FacadeContainer();
        var quest = container.Get<IQuestService>();
        var encounters = container.Get<IQuestEncounterService>();
        var rewards = container.Get<IQuestRewardService>();
        Registered(quest, "_rules").Should().BeEmpty("no handler has run");
        Registered(encounters, "_rules").Should().BeEmpty();
        Registered(quest, "_lifecycles").Should().BeEmpty();
        Registered(encounters, "_lifecycles").Should().BeEmpty();
        Registered(rewards, "_givers").Should().BeEmpty();

        RunTheBootHandlers(container);

        Registered(quest, "_rules").Should().ContainSingle().Which.Should().BeSameAs(container.Get<IQuestObjectiveService>());
        Registered(encounters, "_rules").Should().ContainSingle().Which.Should().BeSameAs(container.Get<IQuestObjectiveService>());
        Registered(quest, "_lifecycles").Should().ContainSingle().Which.Should().BeSameAs(container.Get<IQuestLifecycleService>());
        Registered(encounters, "_lifecycles").Should().ContainSingle().Which.Should().BeSameAs(container.Get<IQuestLifecycleService>());
        Registered(rewards, "_givers").Should().ContainSingle().Which.Should().BeSameAs(container.Get<IGuildService>());
    }

    [Test]
    public void A_new_container_after_a_reload_registers_again_into_its_own_instances()
    {
        using var first = new FacadeContainer();
        RunTheBootHandlers(first);
        using var reloaded = new FacadeContainer();
        var quest = reloaded.Get<IQuestService>();

        quest.Should().NotBeSameAs(first.Get<IQuestService>());
        Registered(quest, "_rules").Should().BeEmpty("the reloaded generation starts with an empty list");
        Registered(quest, "_lifecycles").Should().BeEmpty();
        Registered(reloaded.Get<IQuestRewardService>(), "_givers").Should().BeEmpty();

        RunTheBootHandlers(reloaded);

        Registered(quest, "_rules").Should().ContainSingle().Which.Should().BeSameAs(reloaded.Get<IQuestObjectiveService>());
        Registered(quest, "_lifecycles").Should().ContainSingle().Which.Should().BeSameAs(reloaded.Get<IQuestLifecycleService>());
        Registered(reloaded.Get<IQuestRewardService>(), "_givers").Should().ContainSingle().Which.Should().BeSameAs(reloaded.Get<IGuildService>());
    }

    [Test]
    public void Running_the_handlers_twice_keeps_one_registration_each()
    {
        using var container = new FacadeContainer();

        RunTheBootHandlers(container);
        RunTheBootHandlers(container);

        Registered(container.Get<IQuestService>(), "_rules").Should().ContainSingle();
        Registered(container.Get<IQuestEncounterService>(), "_rules").Should().ContainSingle();
        Registered(container.Get<IQuestService>(), "_lifecycles").Should().ContainSingle();
        Registered(container.Get<IQuestEncounterService>(), "_lifecycles").Should().ContainSingle();
        Registered(container.Get<IQuestRewardService>(), "_givers").Should().ContainSingle();
    }
}
