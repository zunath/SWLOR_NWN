using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// Unit tests of the Plasma Forge styles service: which styles a player owns, which is active, how a selection applies one effect, removes
/// the others and records the perk, and how a refunded perk removes the effect and forgets the selection. The four services it takes
/// are scripted over the collections of <see cref="StyleServiceHarness"/>.
/// </summary>
[TestFixture]
public class ForgeStylesServiceTests
{
    private const uint Player = 0x1000u;

    private StyleServiceHarness _world = null!;
    private ForgeStylesService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _world = new StyleServiceHarness();
        _service = new ForgeStylesService(_world.CraftStyleEffects, _world.Perk, _world.StatusEffect, _world.StatusEffectApplication);
    }

    [Test]
    public void The_styles_are_listed_in_window_order_with_their_perks_and_status_effects()
    {
        ForgeStylesService.All.Should().Equal(ForgeStyle.HotForging, ForgeStyle.ColdWorking);
        ForgeStylesService.PerkOf(ForgeStyle.HotForging).Should().Be(PerkType.HotForgingStyle);
        ForgeStylesService.PerkOf(ForgeStyle.ColdWorking).Should().Be(PerkType.ColdWorkingStyle);
        ForgeStylesService.PerkOf(ForgeStyle.None).Should().Be(PerkType.Invalid);
        ForgeStylesService.StatusEffectKeyOf(ForgeStyle.HotForging).Should().Be(StatusEffectKey.HotForging);
        ForgeStylesService.StatusEffectKeyOf(ForgeStyle.ColdWorking).Should().Be(StatusEffectKey.ColdWorking);
        ForgeStylesService.StatusEffectKeyOf(ForgeStyle.None).Should().Be(StatusEffectKey.Invalid);
        ForgeStylesService.Definitions.Select(definition => (definition.Skill, definition.Perk, definition.StatusEffect)).Should().Equal(
            (SkillType.Smithery, PerkType.HotForgingStyle, StatusEffectKey.HotForging),
            (SkillType.Smithery, PerkType.ColdWorkingStyle, StatusEffectKey.ColdWorking));
        ForgeStylesService.Skill.Should().Be(SkillType.Smithery);
    }

    [Test]
    public void IsOwned_is_true_for_a_bought_style_only()
    {
        _service.IsOwned(Player, ForgeStyle.HotForging).Should().BeFalse("the perk is not bought");

        _world.PerkLevels[PerkType.HotForgingStyle] = 1;

        _service.IsOwned(Player, ForgeStyle.HotForging).Should().BeTrue();
        _service.IsOwned(Player, ForgeStyle.ColdWorking).Should().BeFalse("the other style's perk is not bought");
        _service.IsOwned(Player, ForgeStyle.None).Should().BeFalse("no style is never owned");
    }

    [Test]
    public void Owned_lists_the_bought_styles_in_window_order()
    {
        _service.Owned(Player).Should().BeEmpty();

        _world.PerkLevels[PerkType.ColdWorkingStyle] = 2;
        _service.Owned(Player).Should().Equal(ForgeStyle.ColdWorking);

        _world.PerkLevels[PerkType.HotForgingStyle] = 1;
        _service.Owned(Player).Should().Equal(ForgeStyle.HotForging, ForgeStyle.ColdWorking);
    }

    [Test]
    public void Active_is_the_style_whose_status_effect_the_player_holds_or_None()
    {
        _service.Active(Player).Should().Be(ForgeStyle.None);

        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.ColdWorking));

        _service.Active(Player).Should().Be(ForgeStyle.ColdWorking);
    }

    [Test]
    public void Select_applies_an_owned_style_removes_the_other_and_records_its_perk()
    {
        _world.PerkLevels[PerkType.HotForgingStyle] = 1;
        _world.PerkLevels[PerkType.ColdWorkingStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));

        _service.Select(Player, ForgeStyle.ColdWorking);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));
        _world.Applied.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.ColdWorking));
        _world.Recorded.Should().Equal((SkillType.Smithery, PerkType.ColdWorkingStyle));
        _service.Active(Player).Should().Be(ForgeStyle.ColdWorking);
    }

    [Test]
    public void Select_of_the_active_style_does_not_apply_it_again_but_records_it()
    {
        _world.PerkLevels[PerkType.HotForgingStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));

        _service.Select(Player, ForgeStyle.HotForging);

        _world.Applied.Should().BeEmpty();
        _world.Removed.Should().BeEmpty();
        _world.Recorded.Should().Equal((SkillType.Smithery, PerkType.HotForgingStyle));
    }

    [Test]
    public void Select_of_a_style_the_player_does_not_own_clears_every_style_and_records_none()
    {
        _world.PerkLevels[PerkType.ColdWorkingStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.ColdWorking));

        _service.Select(Player, ForgeStyle.HotForging);

        _world.Applied.Should().BeEmpty();
        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.ColdWorking));
        _world.Recorded.Should().Equal((SkillType.Smithery, PerkType.Invalid));
        _service.Active(Player).Should().Be(ForgeStyle.None);
    }

    [Test]
    public void Select_of_None_clears_the_style_the_player_owns_and_records_none()
    {
        _world.PerkLevels[PerkType.HotForgingStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));

        _service.Select(Player, ForgeStyle.None);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));
        _world.Recorded.Should().Equal((SkillType.Smithery, PerkType.Invalid));
    }

    [Test]
    public void RemoveUnowned_removes_an_active_style_whose_perk_was_refunded_and_forgets_only_the_unowned_selections()
    {
        _world.PerkLevels[PerkType.HotForgingStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.ColdWorking));

        _service.RemoveUnowned(Player);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.ColdWorking));
        _world.Held.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));
        _world.Cleared.Should().Equal((SkillType.Smithery, PerkType.ColdWorkingStyle));
    }

    [Test]
    public void RemoveUnowned_with_no_style_bought_removes_every_effect_and_forgets_both_selections()
    {
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));

        _service.RemoveUnowned(Player);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.HotForging));
        _world.Cleared.Should().Equal((SkillType.Smithery, PerkType.HotForgingStyle), (SkillType.Smithery, PerkType.ColdWorkingStyle));
    }

    [Test]
    public void Restore_applies_the_selected_styles_again_through_the_craft_style_effects()
    {
        _service.Restore(Player);

        _world.Restored.Should().Equal(Player);
    }

    [Test]
    public void The_descriptions_and_names_read_the_perk_rules()
    {
        ForgeStylesService.Name(ForgeStyle.HotForging).Should().Be("Hot Forging");
        ForgeStylesService.Name(ForgeStyle.ColdWorking).Should().Be("Cold Working");
        ForgeStylesService.Name(ForgeStyle.None).Should().Be("None");
        ForgeStylesService.Description(ForgeStyle.None).Should().StartWith("No style");
        ForgeStylesService.Describe(0, 0, 0).Should().BeEmpty("a style that changes nothing says nothing");
        ForgeStylesService.Describe(5, 0, 0).Should().Be("The working range moves up 5 Thermal.");
        ForgeStylesService.Describe(-5, 0, 5).Should().Be("The working range moves down 5 Thermal. Vibro-Hone gains 5% more Finish.");
        ForgeStylesService.Describe(0, -3, 4).Should().Be("Hydro-Press gains 3% less Shape and Vibro-Hone gains 4% more Finish.");
    }
}
