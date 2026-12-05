using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Quests;

/// <summary>
/// The quest requirement of a perk (P5-12h): the check that was a member of <see cref="PerkRequirementQuest"/> is the quest
/// registry's, registered with the perk instance from a boot handler because the perk instance cannot take the quest registry.
/// </summary>
[TestFixture]
public class QuestRequirementCheckTests
{
    private const string QuestId = "story_quest";

    private QuestService _service = null!;
    private IPerkRequirementCheck Check => _service;

    [SetUp]
    public void SetUp()
    {
        _service = QuestServices.Create(new InMemoryDBService());
        _service.RegisterRuntimeQuest(new QuestDetail { QuestId = QuestId, Name = "The Story" });
    }

    [Test]
    public void The_check_answers_the_quest_category()
    {
        Check.Category.Should().Be(PerkRequirementCategory.Quest);
    }

    [Test]
    public void A_quest_the_player_never_completed_names_the_quest()
    {
        var requirement = new PerkRequirementQuest(QuestId);
        var expected = "You have not completed the quest 'The Story'.";

        Check.CheckRequirements(requirement, new Player(), null!).Should().Be(expected, "the quest is not in the journal");

        var player = new Player { Quests = { [QuestId] = new PlayerQuest { TimesCompleted = 0 } } };
        Check.CheckRequirements(requirement, player, null!).Should().Be(expected, "the quest is accepted but not completed");
    }

    [Test]
    public void A_completed_quest_meets_the_requirement()
    {
        var player = new Player { Quests = { [QuestId] = new PlayerQuest { TimesCompleted = 1 } } };

        Check.CheckRequirements(new PerkRequirementQuest(QuestId), player, null!).Should().BeEmpty();
    }

    [Test]
    public void The_text_names_the_quest_and_an_unregistered_quest_is_an_error()
    {
        Check.GetRequirementText(new PerkRequirementQuest(QuestId)).Should().Be("Quest: The Story Completed");

        var unknown = () => Check.GetRequirementText(new PerkRequirementQuest("not_registered"));

        unknown.Should().Throw<KeyNotFoundException>("the old check read the registry with GetQuestById");
    }

    [Test]
    public void The_check_answers_only_a_quest_requirement()
    {
        var check = () => Check.CheckRequirements(new PerkRequirementBeastLevel(3), new Player(), null!);
        var text = () => Check.GetRequirementText(new PerkRequirementBeastLevel(3));

        check.Should().Throw<ArgumentOutOfRangeException>();
        text.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void The_registration_is_a_rerun_handler_of_the_module_cache()
    {
        var method = typeof(QuestService).GetMethod(nameof(QuestService.RegisterPerkRequirementCheck))!;

        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>()
            .Should().ContainSingle().Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>()
            .Should().ContainSingle().Which.Script.Should().Be(ScriptName.OnModuleCacheBefore);
    }
}
