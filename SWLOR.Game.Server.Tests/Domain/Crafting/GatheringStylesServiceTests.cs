using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Gathering;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// Unit tests of the Gathering styles service: which styles a player owns, which is active, how a selection applies one effect, removes
/// the others and records the perk, and how a refunded perk removes the effect and forgets the selection. The four services it takes
/// are scripted over the collections of <see cref="StyleServiceHarness"/>.
/// </summary>
[TestFixture]
public class GatheringStylesServiceTests
{
    private const uint Player = 0x1000u;

    private StyleServiceHarness _world = null!;
    private GatheringStylesService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _world = new StyleServiceHarness();
        _service = new GatheringStylesService(_world.CraftStyleEffects, _world.Perk, _world.StatusEffect, _world.StatusEffectApplication);
    }

    [Test]
    public void The_styles_are_listed_in_window_order_with_their_perks_and_status_effects()
    {
        GatheringStylesService.All.Should().Equal(GatheringStyle.StripMining, GatheringStyle.CarefulHands);
        GatheringStylesService.PerkOf(GatheringStyle.StripMining).Should().Be(PerkType.StripMiningStyle);
        GatheringStylesService.PerkOf(GatheringStyle.CarefulHands).Should().Be(PerkType.CarefulHandsStyle);
        GatheringStylesService.PerkOf(GatheringStyle.None).Should().Be(PerkType.Invalid);
        GatheringStylesService.StatusEffectKeyOf(GatheringStyle.StripMining).Should().Be(StatusEffectKey.StripMining);
        GatheringStylesService.StatusEffectKeyOf(GatheringStyle.CarefulHands).Should().Be(StatusEffectKey.CarefulHands);
        GatheringStylesService.StatusEffectKeyOf(GatheringStyle.None).Should().Be(StatusEffectKey.Invalid);
        GatheringStylesService.Definitions.Select(definition => (definition.Skill, definition.Perk, definition.StatusEffect)).Should().Equal(
            (SkillType.Gathering, PerkType.StripMiningStyle, StatusEffectKey.StripMining),
            (SkillType.Gathering, PerkType.CarefulHandsStyle, StatusEffectKey.CarefulHands));
        GatheringStylesService.Skill.Should().Be(SkillType.Gathering);
    }

    [Test]
    public void IsOwned_is_true_for_a_bought_style_only()
    {
        _service.IsOwned(Player, GatheringStyle.StripMining).Should().BeFalse("the perk is not bought");

        _world.PerkLevels[PerkType.StripMiningStyle] = 1;

        _service.IsOwned(Player, GatheringStyle.StripMining).Should().BeTrue();
        _service.IsOwned(Player, GatheringStyle.CarefulHands).Should().BeFalse("the other style's perk is not bought");
        _service.IsOwned(Player, GatheringStyle.None).Should().BeFalse("no style is never owned");
    }

    [Test]
    public void Owned_lists_the_bought_styles_in_window_order()
    {
        _service.Owned(Player).Should().BeEmpty();

        _world.PerkLevels[PerkType.CarefulHandsStyle] = 2;
        _service.Owned(Player).Should().Equal(GatheringStyle.CarefulHands);

        _world.PerkLevels[PerkType.StripMiningStyle] = 1;
        _service.Owned(Player).Should().Equal(GatheringStyle.StripMining, GatheringStyle.CarefulHands);
    }

    [Test]
    public void Active_is_the_style_whose_status_effect_the_player_holds_or_None()
    {
        _service.Active(Player).Should().Be(GatheringStyle.None);

        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.CarefulHands));

        _service.Active(Player).Should().Be(GatheringStyle.CarefulHands);
    }

    [Test]
    public void Select_applies_an_owned_style_removes_the_other_and_records_its_perk()
    {
        _world.PerkLevels[PerkType.StripMiningStyle] = 1;
        _world.PerkLevels[PerkType.CarefulHandsStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));

        _service.Select(Player, GatheringStyle.CarefulHands);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));
        _world.Applied.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.CarefulHands));
        _world.Recorded.Should().Equal((SkillType.Gathering, PerkType.CarefulHandsStyle));
        _service.Active(Player).Should().Be(GatheringStyle.CarefulHands);
    }

    [Test]
    public void Select_of_the_active_style_does_not_apply_it_again_but_records_it()
    {
        _world.PerkLevels[PerkType.StripMiningStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));

        _service.Select(Player, GatheringStyle.StripMining);

        _world.Applied.Should().BeEmpty();
        _world.Removed.Should().BeEmpty();
        _world.Recorded.Should().Equal((SkillType.Gathering, PerkType.StripMiningStyle));
    }

    [Test]
    public void Select_of_a_style_the_player_does_not_own_clears_every_style_and_records_none()
    {
        _world.PerkLevels[PerkType.CarefulHandsStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.CarefulHands));

        _service.Select(Player, GatheringStyle.StripMining);

        _world.Applied.Should().BeEmpty();
        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.CarefulHands));
        _world.Recorded.Should().Equal((SkillType.Gathering, PerkType.Invalid));
        _service.Active(Player).Should().Be(GatheringStyle.None);
    }

    [Test]
    public void Select_of_None_clears_the_style_the_player_owns_and_records_none()
    {
        _world.PerkLevels[PerkType.StripMiningStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));

        _service.Select(Player, GatheringStyle.None);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));
        _world.Recorded.Should().Equal((SkillType.Gathering, PerkType.Invalid));
    }

    [Test]
    public void RemoveUnowned_removes_an_active_style_whose_perk_was_refunded_and_forgets_only_the_unowned_selections()
    {
        _world.PerkLevels[PerkType.StripMiningStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.CarefulHands));

        _service.RemoveUnowned(Player);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.CarefulHands));
        _world.Held.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));
        _world.Cleared.Should().Equal((SkillType.Gathering, PerkType.CarefulHandsStyle));
    }

    [Test]
    public void RemoveUnowned_with_no_style_bought_removes_every_effect_and_forgets_both_selections()
    {
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));

        _service.RemoveUnowned(Player);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.StripMining));
        _world.Cleared.Should().Equal((SkillType.Gathering, PerkType.StripMiningStyle), (SkillType.Gathering, PerkType.CarefulHandsStyle));
    }

    [Test]
    public void The_descriptions_and_names_read_the_perk_rules()
    {
        GatheringStylesService.Name(GatheringStyle.StripMining).Should().Be("Strip Mining");
        GatheringStylesService.Name(GatheringStyle.CarefulHands).Should().Be("Careful Hands");
        GatheringStylesService.Name(GatheringStyle.None).Should().Be("None");
        GatheringStylesService.ProspectingDescription(GatheringStyle.CarefulHands).Should().BeEmpty("Careful Hands does nothing in Prospecting");
        GatheringStylesService.SearchDescription(GatheringStyle.StripMining).Should().BeEmpty("Strip Mining does nothing in Search");
        GatheringStylesService.Description(GatheringStyle.StripMining).Should().StartWith("In Prospecting: ").And.NotContain("In Search");
        GatheringStylesService.Description(GatheringStyle.CarefulHands).Should().StartWith("In Search: ").And.NotContain("In Prospecting");
        GatheringStylesService.Description(GatheringStyle.None).Should().BeEmpty();
        GatheringStylesService.StyleRank.Should().Be(20);
    }
}
