using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// Unit tests of the Circuit styles service: which styles a player owns, which is active, how a selection applies one effect, removes
/// the others and records the perk, and how a refunded perk removes the effect and forgets the selection. The four services it takes
/// are scripted over the collections of <see cref="StyleServiceHarness"/>.
/// </summary>
[TestFixture]
public class CircuitStylesServiceTests
{
    private const uint Player = 0x1000u;

    private StyleServiceHarness _world = null!;
    private CircuitStylesService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _world = new StyleServiceHarness();
        _service = new CircuitStylesService(_world.CraftStyleEffects, _world.Perk, _world.StatusEffect, _world.StatusEffectApplication);
    }

    [Test]
    public void The_styles_are_listed_in_window_order_with_their_perks_and_status_effects()
    {
        CircuitStylesService.All.Should().Equal(CircuitStyle.Overclock, CircuitStyle.SafeMode);
        CircuitStylesService.PerkOf(CircuitStyle.Overclock).Should().Be(PerkType.OverclockStyle);
        CircuitStylesService.PerkOf(CircuitStyle.SafeMode).Should().Be(PerkType.SafeModeStyle);
        CircuitStylesService.PerkOf(CircuitStyle.None).Should().Be(PerkType.Invalid);
        CircuitStylesService.StatusEffectKeyOf(CircuitStyle.Overclock).Should().Be(StatusEffectKey.Overclock);
        CircuitStylesService.StatusEffectKeyOf(CircuitStyle.SafeMode).Should().Be(StatusEffectKey.SafeMode);
        CircuitStylesService.StatusEffectKeyOf(CircuitStyle.None).Should().Be(StatusEffectKey.Invalid);
        CircuitStylesService.Definitions.Select(definition => (definition.Skill, definition.Perk, definition.StatusEffect)).Should().Equal(
            (SkillType.Engineering, PerkType.OverclockStyle, StatusEffectKey.Overclock),
            (SkillType.Engineering, PerkType.SafeModeStyle, StatusEffectKey.SafeMode));
        CircuitStylesService.Skill.Should().Be(SkillType.Engineering);
    }

    [Test]
    public void IsOwned_is_true_for_a_bought_style_only()
    {
        _service.IsOwned(Player, CircuitStyle.Overclock).Should().BeFalse("the perk is not bought");

        _world.PerkLevels[PerkType.OverclockStyle] = 1;

        _service.IsOwned(Player, CircuitStyle.Overclock).Should().BeTrue();
        _service.IsOwned(Player, CircuitStyle.SafeMode).Should().BeFalse("the other style's perk is not bought");
        _service.IsOwned(Player, CircuitStyle.None).Should().BeFalse("no style is never owned");
    }

    [Test]
    public void Owned_lists_the_bought_styles_in_window_order()
    {
        _service.Owned(Player).Should().BeEmpty();

        _world.PerkLevels[PerkType.SafeModeStyle] = 2;
        _service.Owned(Player).Should().Equal(CircuitStyle.SafeMode);

        _world.PerkLevels[PerkType.OverclockStyle] = 1;
        _service.Owned(Player).Should().Equal(CircuitStyle.Overclock, CircuitStyle.SafeMode);
    }

    [Test]
    public void Active_is_the_style_whose_status_effect_the_player_holds_or_None()
    {
        _service.Active(Player).Should().Be(CircuitStyle.None);

        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.SafeMode));

        _service.Active(Player).Should().Be(CircuitStyle.SafeMode);
    }

    [Test]
    public void Select_applies_an_owned_style_removes_the_other_and_records_its_perk()
    {
        _world.PerkLevels[PerkType.OverclockStyle] = 1;
        _world.PerkLevels[PerkType.SafeModeStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));

        _service.Select(Player, CircuitStyle.SafeMode);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));
        _world.Applied.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.SafeMode));
        _world.Recorded.Should().Equal((SkillType.Engineering, PerkType.SafeModeStyle));
        _service.Active(Player).Should().Be(CircuitStyle.SafeMode);
    }

    [Test]
    public void Select_of_the_active_style_does_not_apply_it_again_but_records_it()
    {
        _world.PerkLevels[PerkType.OverclockStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));

        _service.Select(Player, CircuitStyle.Overclock);

        _world.Applied.Should().BeEmpty();
        _world.Removed.Should().BeEmpty();
        _world.Recorded.Should().Equal((SkillType.Engineering, PerkType.OverclockStyle));
    }

    [Test]
    public void Select_of_a_style_the_player_does_not_own_clears_every_style_and_records_none()
    {
        _world.PerkLevels[PerkType.SafeModeStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.SafeMode));

        _service.Select(Player, CircuitStyle.Overclock);

        _world.Applied.Should().BeEmpty();
        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.SafeMode));
        _world.Recorded.Should().Equal((SkillType.Engineering, PerkType.Invalid));
        _service.Active(Player).Should().Be(CircuitStyle.None);
    }

    [Test]
    public void Select_of_None_clears_the_style_the_player_owns_and_records_none()
    {
        _world.PerkLevels[PerkType.OverclockStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));

        _service.Select(Player, CircuitStyle.None);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));
        _world.Recorded.Should().Equal((SkillType.Engineering, PerkType.Invalid));
    }

    [Test]
    public void RemoveUnowned_removes_an_active_style_whose_perk_was_refunded_and_forgets_only_the_unowned_selections()
    {
        _world.PerkLevels[PerkType.OverclockStyle] = 1;
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.SafeMode));

        _service.RemoveUnowned(Player);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.SafeMode));
        _world.Held.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));
        _world.Cleared.Should().Equal((SkillType.Engineering, PerkType.SafeModeStyle));
    }

    [Test]
    public void RemoveUnowned_with_no_style_bought_removes_every_effect_and_forgets_both_selections()
    {
        _world.Held.Add(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));

        _service.RemoveUnowned(Player);

        _world.Removed.Should().Equal(StyleServiceHarness.EffectOf(StatusEffectKey.Overclock));
        _world.Cleared.Should().Equal((SkillType.Engineering, PerkType.OverclockStyle), (SkillType.Engineering, PerkType.SafeModeStyle));
    }

    [Test]
    public void The_descriptions_and_names_read_the_perk_rules()
    {
        CircuitStylesService.Name(CircuitStyle.Overclock).Should().Be("Overclock");
        CircuitStylesService.Name(CircuitStyle.SafeMode).Should().Be("Safe Mode");
        CircuitStylesService.Name(CircuitStyle.None).Should().Be("None");
        CircuitStylesService.Description(CircuitStyle.None).Should().StartWith("No style");
        CircuitStylesService.StatsOf(CircuitStyle.Overclock).Keys.Should().Equal(StatType.CircuitExtraLoadPerBuildAction);
        CircuitStylesService.StatsOf(CircuitStyle.None).Should().BeEmpty();
    }
}
