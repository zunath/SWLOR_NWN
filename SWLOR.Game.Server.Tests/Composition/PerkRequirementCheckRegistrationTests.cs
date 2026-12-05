using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Composition;

/// <summary>
/// The perk instance reaches the beast catalog, the quest registry and the skill catalog through checks they register from boot handlers (P5-12h). A
/// reload builds a new container and runs the rerun handlers again, so each container's perk instance holds the three checks after its
/// own handlers have run and not before.
/// </summary>
[TestFixture]
public class PerkRequirementCheckRegistrationTests
{
    private static void RunTheBootHandlers(FacadeContainer container)
    {
        ((BeastMasteryService)container.Get<IBeastMasteryService>()).RegisterPerkRequirementCheck();
        ((QuestService)container.Get<IQuestService>()).RegisterPerkRequirementCheck();
        ((SkillService)container.Get<ISkillService>()).RegisterPerkRequirementCheck();
    }

    private static Action[] Reads(IPerkService perk) => new Action[]
    {
        () => perk.GetRequirementText(new PerkRequirementBeastRole(BeastRoleType.Bruiser)),
        () => perk.GetRequirementText(new PerkRequirementQuest("quest")),
        () => perk.GetRequirementText(new PerkRequirementSkill(SkillType.Armor, 1))
    };

    [Test]
    public void The_three_checks_are_registered_by_the_boot_handlers_of_their_services()
    {
        using var container = new FacadeContainer();
        var perk = container.Get<IPerkService>();

        foreach (var read in Reads(perk))
            read.Should().Throw<InvalidOperationException>("no check is registered before the handlers run");

        RunTheBootHandlers(container);

        // The empty catalogs answer with the lookup of their own service, so the check reached it.
        foreach (var read in Reads(perk))
            read.Should().Throw<KeyNotFoundException>("the registered check reads its service's catalog");
    }

    [Test]
    public void A_new_container_after_a_reload_registers_again_into_its_own_perk_instance()
    {
        using var first = new FacadeContainer();
        RunTheBootHandlers(first);
        using var reloaded = new FacadeContainer();
        var perk = reloaded.Get<IPerkService>();

        perk.Should().NotBeSameAs(first.Get<IPerkService>());
        foreach (var read in Reads(perk))
            read.Should().Throw<InvalidOperationException>("the reloaded generation starts with an empty table");

        RunTheBootHandlers(reloaded);

        foreach (var read in Reads(perk))
            read.Should().Throw<KeyNotFoundException>();
    }

    [Test]
    public void Running_a_handler_twice_keeps_one_check_per_category()
    {
        using var container = new FacadeContainer();
        var perk = container.Get<IPerkService>();

        RunTheBootHandlers(container);
        RunTheBootHandlers(container);

        foreach (var read in Reads(perk))
            read.Should().Throw<KeyNotFoundException>();
    }
}
