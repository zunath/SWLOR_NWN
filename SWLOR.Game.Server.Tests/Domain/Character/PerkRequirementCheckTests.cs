using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Tests.Support;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The checks of the perk requirements (P5-12h): the bodies that were the members of the eight rule types, now on the perk
/// instance, in their live form (a creature) and their record form (a saved player and beast), with the requirement text. The beast
/// role, quest and skill rules reach their service through a registered check. Every concrete rule type must have a case in each
/// member, found by reflection over the interface's implementations.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PerkRequirementCheckTests : PerkTestBase
{
    private TestPerkService Perk => _bench.Catalog;

    private sealed class RegisteredCheck : IPerkRequirementCheck
    {
        public RegisteredCheck(PerkRequirementCategory category) => Category = category;

        public PerkRequirementCategory Category { get; }

        public List<string> Log { get; } = new();

        public string CheckRequirements(IPerkRequirement requirement, Player dbPlayer, Beast activeBeast)
        {
            Log.Add($"check:{dbPlayer?.Id}:{activeBeast?.Id}");
            return "registered answer";
        }

        public string GetRequirementText(IPerkRequirement requirement)
        {
            Log.Add("text");
            return "registered text";
        }
    }

    [Test]
    public void A_beast_level_requirement_needs_a_tamed_beast_of_the_level()
    {
        var requirement = new PerkRequirementBeastLevel(10);

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be("You do not have a beast tamed.", "no player record");

        var player = AddPlayer();
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be("You do not have a beast tamed.", "no active beast");

        player.ActiveBeastId = "beast-a";
        _bench.Db.With(player);
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be("You do not have a beast tamed.", "the beast record is gone");

        _bench.Db.With(new Beast { Id = "beast-a", Level = 4 });
        Perk.CheckRequirements(requirement, PerkBench.Player)
            .Should().Be("Your beast's level is too low. (Its level is 4 versus required level 10)");
        Perk.CheckRequirements(requirement, player, new Beast { Level = 10 }).Should().BeEmpty();
        Perk.GetRequirementText(requirement).Should().Be("Beast Level 10");
        requirement.RequiredLevel.Should().Be(10);
    }

    [Test]
    public void A_cannot_have_perk_requirement_fails_while_the_player_owns_the_perk()
    {
        _bench.CacheData();
        var requirement = new PerkRequirementCannotHavePerk(Plain);
        AddPlayer();

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().BeEmpty();

        AddPlayer(player => player.Perks[Plain] = 1);
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be($"You cannot have perk: {Plain}");
        Perk.GetRequirementText(requirement).Should().Be($"Cannot have perk: {Plain}");

        var player = new Player { Perks = { [Plain] = 0 } };
        Perk.CheckRequirements(requirement, player, null).Should().BeEmpty("a perk bought to level 0 is not owned");
    }

    [Test]
    public void A_cannot_have_perk_requirement_for_no_perk_is_always_met()
    {
        var requirement = new PerkRequirementCannotHavePerk(PerkType.Invalid);

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().BeEmpty("it does not even read the record");
        Perk.CheckRequirements(requirement, new Player(), null).Should().BeEmpty();
    }

    [Test]
    public void A_character_type_requirement_needs_the_type()
    {
        _bench.CacheData();
        var requirement = new PerkRequirementCharacterType(CharacterType.ForceSensitive);
        AddPlayer(player => player.CharacterType = CharacterType.Standard);

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be("Only ForceSensitive character types may access this perk.");

        AddPlayer(player => player.CharacterType = CharacterType.ForceSensitive);
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().BeEmpty();
        Perk.GetRequirementText(requirement).Should().Be("Character Type: Force Sensitive");
    }

    [Test]
    public void A_must_have_perk_requirement_reads_the_live_level_of_a_creature_and_the_recorded_level_of_a_player()
    {
        _bench.CacheData();
        var requirement = new PerkRequirementMustHavePerk(Plain, 2);
        var expected = $"You must have perk {Plain} at level 2.";

        AddPlayer();
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be(expected, "the player does not have the perk");

        AddPlayer(player => player.Perks[Plain] = 1);
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be(expected, "level 1 is below level 2");
        Perk.CheckRequirements(requirement, new Player { Perks = { [Plain] = 1 } }, null).Should().Be(expected);
        Perk.CheckRequirements(requirement, new Player(), null).Should().Be(expected);

        Perk.CheckRequirements(requirement, new Player { Perks = { [Plain] = 2 } }, null).Should().BeEmpty();
        Perk.GetRequirementText(requirement).Should().Be($"Must have perk {Plain} at level 2.");
        (requirement.MustHavePerkType, requirement.MustHavePerkLevel).Should().Be((Plain, 2));
    }

    [Test]
    public void A_must_have_perk_requirement_for_no_perk_is_always_met()
    {
        var requirement = new PerkRequirementMustHavePerk(PerkType.Invalid);

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().BeEmpty();
        Perk.CheckRequirements(requirement, new Player(), null).Should().BeEmpty();
    }

    [Test]
    public void A_skill_requirement_reaches_the_check_the_skill_service_registers()
    {
        var requirement = new PerkRequirementSkill(SkillType.Armor, 10);
        var check = new RegisteredCheck(PerkRequirementCategory.Skill);
        var player = AddPlayer();

        // The bench registers the real skill check, so the answer of the replacement is the proof that the table is read.
        Perk.RegisterRequirementCheck(check);

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be("registered answer");
        Perk.CheckRequirements(requirement, player, null).Should().Be("registered answer");
        Perk.GetRequirementText(requirement).Should().Be("registered text");
        check.Log.Should().Equal($"check:{player.Id}:", $"check:{player.Id}:", "text");
    }

    [Test]
    public void An_unlock_requirement_needs_the_perk_unlocked()
    {
        var requirement = new PerkRequirementUnlock(Unlockable);
        AddPlayer();

        Perk.CheckRequirements(requirement, PerkBench.Player).Should().Be("Perk has not been unlocked yet.");

        AddPlayer(player => player.UnlockedPerks[Unlockable] = DateTime.UtcNow);
        Perk.CheckRequirements(requirement, PerkBench.Player).Should().BeEmpty();
        Perk.GetRequirementText(requirement).Should().Be("Perk must be unlocked.");
        requirement.PerkType.Should().Be(Unlockable);
    }

    [Test]
    public void The_beast_role_and_quest_requirements_reach_their_registered_check()
    {
        var player = AddPlayer(player => player.ActiveBeastId = "beast-a");
        var beast = new Beast { Id = "beast-a" };
        _bench.Db.With(beast);
        var role = new PerkRequirementBeastRole(BeastRoleType.Tank);
        var quest = new PerkRequirementQuest("quest-a");
        var roleCheck = new RegisteredCheck(PerkRequirementCategory.BeastRole);
        var questCheck = new RegisteredCheck(PerkRequirementCategory.Quest);

        var unregistered = () => Perk.CheckRequirements(role, PerkBench.Player);
        unregistered.Should().Throw<InvalidOperationException>().WithMessage("*BeastRole*");

        Perk.RegisterRequirementCheck(roleCheck);
        Perk.RegisterRequirementCheck(questCheck);

        Perk.CheckRequirements(role, PerkBench.Player).Should().Be("registered answer", "the live form reads the record and the active beast first");
        Perk.CheckRequirements(quest, PerkBench.Player).Should().Be("registered answer");
        Perk.CheckRequirements(quest, player, beast).Should().Be("registered answer");
        Perk.GetRequirementText(role).Should().Be("registered text");
        Perk.GetRequirementText(quest).Should().Be("registered text");

        roleCheck.Log.Should().Equal($"check:{player.Id}:{beast.Id}", "text");
        questCheck.Log.Should().Equal($"check:{player.Id}:", $"check:{player.Id}:{beast.Id}", "text");
        role.RequiredRole.Should().Be(BeastRoleType.Tank);
        quest.QuestId.Should().Be("quest-a");
    }

    [Test]
    public void A_registered_check_replaces_the_one_before_it_for_its_category()
    {
        var first = new RegisteredCheck(PerkRequirementCategory.Quest);
        var second = new RegisteredCheck(PerkRequirementCategory.Quest);
        Perk.RegisterRequirementCheck(first);
        Perk.RegisterRequirementCheck(second);

        Perk.GetRequirementText(new PerkRequirementQuest("quest-a")).Should().Be("registered text");

        first.Log.Should().BeEmpty();
        second.Log.Should().Equal("text");
    }

    [Test]
    public void An_unknown_rule_type_has_no_case_in_any_member()
    {
        var rule = new ScriptedPerkRequirement(_ => string.Empty);

        var record = () => Perk.CheckRequirements(rule, new Player(), null);
        var text = () => Perk.GetRequirementText(rule);

        record.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*ScriptedPerkRequirement*");
        text.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void Every_concrete_rule_type_has_a_case_in_every_member()
    {
        var ruleTypes = typeof(IPerkRequirement).Assembly.GetTypes()
            .Where(type => typeof(IPerkRequirement).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        ruleTypes.Should().HaveCount(8).And.Contain(typeof(PerkRequirementQuest)).And.Contain(typeof(PerkRequirementBeastRole));

        // The three rules that need a service this one cannot take are answered by registered checks, so each answers here.
        Perk.RegisterRequirementCheck(new RegisteredCheck(PerkRequirementCategory.BeastRole));
        Perk.RegisterRequirementCheck(new RegisteredCheck(PerkRequirementCategory.Quest));
        Perk.RegisterRequirementCheck(new RegisteredCheck(PerkRequirementCategory.Skill));
        foreach (var type in ruleTypes)
        {
            var rule = (IPerkRequirement)RuntimeHelpers.GetUninitializedObject(type);

            // A case may fail on the values the uninitialized rule lacks, but never with the error of a missing case.
            Run(() => Perk.CheckRequirements(rule, new Player(), null), $"{type.Name} record check");
            Run(() => Perk.CheckRequirements(rule, PerkBench.Player), $"{type.Name} live check");
            Run(() => Perk.GetRequirementText(rule), $"{type.Name} text");
        }
    }

    [Test]
    public void The_rule_types_hold_only_their_values()
    {
        foreach (var type in typeof(IPerkRequirement).Assembly.GetTypes()
                     .Where(type => typeof(IPerkRequirement).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false }))
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Should().BeEmpty($"{type.Name} keeps its values and the checks are the checker's");
            type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .Where(field => !field.Name.Contains("BackingField"))
                .Should().BeEmpty($"{type.Name} exposes the values the checker reads as properties");
        }
    }

    private static void Run(Action action, string what)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException error)
        {
            Assert.Fail($"{what} has no case: {error.Message}");
        }
        catch (Exception)
        {
            // The case ran and read a value the uninitialized rule does not hold.
        }
    }
}
