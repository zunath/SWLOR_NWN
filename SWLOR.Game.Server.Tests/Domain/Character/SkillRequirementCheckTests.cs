using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The skill rank requirement of a perk (P5-12h): the check that was a member of <see cref="PerkRequirementSkill"/> is the skill
/// catalog's, registered with the perk instance from a boot handler because the perk instance cannot take the skill service (which
/// reaches the perk instance through the twin pistol equipment and the item service).
/// </summary>
[TestFixture]
[NonParallelizable]
public class SkillRequirementCheckTests : SkillTestBase
{
    private IPerkRequirementCheck Check => _service;

    [Test]
    public void The_check_answers_the_skill_category()
    {
        Check.Category.Should().Be(PerkRequirementCategory.Skill);
    }

    [Test]
    public void A_rank_below_the_requirement_says_both_ranks()
    {
        var requirement = new PerkRequirementSkill(SkillType.Armor, 10);
        var player = new Player { Skills = { [SkillType.Armor] = new PlayerSkill { Rank = 3 } } };

        Check.CheckRequirements(requirement, player, null!)
            .Should().Be("Your skill rank is too low. (Your rank is 3 versus required rank 10)");
    }

    [Test]
    public void A_rank_at_the_requirement_meets_it()
    {
        var requirement = new PerkRequirementSkill(SkillType.Armor, 10);
        var player = new Player { Skills = { [SkillType.Armor] = new PlayerSkill { Rank = 10 } } };

        Check.CheckRequirements(requirement, player, null!).Should().BeEmpty();
        (requirement.Type, requirement.RequiredRank).Should().Be((SkillType.Armor, 10));
    }

    [Test]
    public void A_skill_the_record_does_not_hold_is_an_error_as_it_was()
    {
        var check = () => Check.CheckRequirements(new PerkRequirementSkill(SkillType.Armor, 10), new Player(), null!);

        check.Should().Throw<KeyNotFoundException>();
    }

    [Test]
    public void The_text_names_the_skill_and_the_rank()
    {
        Check.GetRequirementText(new PerkRequirementSkill(SkillType.Armor, 10))
            .Should().Be($"{_service.Catalog.GetSkillDetails(SkillType.Armor).Name} rank 10");
    }

    [Test]
    public void The_check_answers_only_a_skill_requirement()
    {
        var check = () => Check.CheckRequirements(new PerkRequirementQuest("quest"), new Player(), null!);
        var text = () => Check.GetRequirementText(new PerkRequirementBeastLevel(3));

        check.Should().Throw<ArgumentOutOfRangeException>();
        text.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void The_registration_is_a_rerun_handler_of_the_module_cache()
    {
        var method = typeof(SkillService).GetMethod(nameof(SkillService.RegisterPerkRequirementCheck))!;

        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>()
            .Should().ContainSingle().Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>()
            .Should().ContainSingle().Which.Script.Should().Be(ScriptName.OnModuleCacheBefore);
    }
}
