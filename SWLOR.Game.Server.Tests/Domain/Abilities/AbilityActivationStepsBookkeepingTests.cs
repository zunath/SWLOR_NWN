using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The bookkeeping steps of the ability activation steps (P5-16u2): the idle snapshots, the active cast, the stealth break and the
/// requirement effects.
/// </summary>
[TestFixture]
public class AbilityActivationStepsBookkeepingTests
{
    private const uint Activator = AbilityStepsHarness.Activator;
    private const uint Target = AbilityStepsHarness.Target;

    private AbilityStepsHarness _harness = null!;

    [SetUp]
    public void SetUp() => _harness = new AbilityStepsHarness();

    [TearDown]
    public void TearDown() => _harness.Dispose();

    // The harness gives the steps the fake of the checker's interface, which reads this scripted requirement.
    private static ScriptedAbilityRequirement Requirement(List<string> log) => new()
    {
        Paid = (player, _) => log.Add($"Pay:{player}")
    };

    [Test]
    public void The_idle_snapshots_of_both_bonus_parts_are_cleared()
    {
        _harness.Steps.ClearAbilityActivationIdleSnapshots(Activator);

        _harness.Log.Should().Equal($"ClearIdle:{Activator}", $"ClearWeaponIdle:{Activator}");
    }

    [Test]
    public void The_active_cast_is_forgotten_only_when_it_is_the_given_activation()
    {
        _harness.ImpactState.SetActiveAbilityActivation(Activator, new AbilityActiveActivation { ActivationId = "a" });

        _harness.Steps.ClearActiveAbilityActivation(Activator, "b");
        _harness.ImpactState.TryGetActiveAbilityActivation(Activator, out _).Should().BeTrue("another activation id leaves the cast alone");

        _harness.Steps.ClearActiveAbilityActivation(Activator, "a");
        _harness.ImpactState.TryGetActiveAbilityActivation(Activator, out _).Should().BeFalse();
    }

    [Test]
    public void Clearing_a_creature_without_a_cast_changes_nothing()
    {
        var clear = () => _harness.Steps.ClearActiveAbilityActivation(Activator, "a");

        clear.Should().NotThrow();
    }

    [Test]
    public void An_ability_that_keeps_stealth_leaves_the_creature_alone()
    {
        _harness.Steps.HandleStealthBreaking(Activator, new AbilityDetail { BreaksStealth = false });

        _harness.Log.Should().BeEmpty();
        _harness.Engine.CountOf("SetActionMode").Should().Be(0);
        _harness.Engine.CountOf("RemoveEffect").Should().Be(0);
    }

    [Test]
    public void An_ability_that_breaks_stealth_ends_the_stealth_mode_and_removes_the_invisibility_effects()
    {
        _harness.Engine.SetReturnHandler("GetActionMode", args => (ActionMode)args[1]! == ActionMode.Stealth);

        _harness.Steps.HandleStealthBreaking(Activator, new AbilityDetail { BreaksStealth = true });

        _harness.Log.Should().Equal($"TrackStealth:{Activator}");
        _harness.Engine.CallsTo("SetActionMode").Single().Arguments.Should().Equal(Activator, ActionMode.Stealth, false);
        var removed = (EffectTypeScript[])_harness.Engine.CallsTo("RemoveEffect").Single().Arguments[1]!;
        removed.Should().BeEquivalentTo(new[] { EffectTypeScript.Invisibility, EffectTypeScript.ImprovedInvisibility });
    }

    [Test]
    public void A_creature_not_in_stealth_mode_only_loses_its_invisibility_effects()
    {
        _harness.Steps.HandleStealthBreaking(Activator, new AbilityDetail { BreaksStealth = true });

        _harness.Engine.CountOf("SetActionMode").Should().Be(0);
        _harness.Engine.CountOf("RemoveEffect").Should().Be(1);
    }

    [Test]
    public void The_requirements_pay_and_the_melee_technique_begins_without_a_matching_cast()
    {
        var ability = new AbilityDetail { Requirements = new List<IAbilityActivationRequirement> { Requirement(_harness.Log) } };

        _harness.Steps.ApplyRequirementEffects(Activator, Target, ability, FeatType.Flash1);

        _harness.Log.Should().Equal("BeginCost", $"Pay:{Activator}", $"BeginPaid:{Activator}:{Target}");
    }

    [Test]
    public void The_same_checker_registered_twice_pays_the_requirements_once()
    {
        _harness.Steps.RegisterRequirementCheck(_harness.RequirementCheck);
        var ability = new AbilityDetail { Requirements = new List<IAbilityActivationRequirement> { Requirement(_harness.Log) } };

        _harness.Steps.ApplyRequirementEffects(Activator, Target, ability, FeatType.Flash1);

        _harness.Log.Should().Equal("BeginCost", $"Pay:{Activator}", $"BeginPaid:{Activator}:{Target}");
    }

    [Test]
    public void A_cast_of_the_same_ability_commits_its_weapon_traits()
    {
        var ability = new AbilityDetail { Requirements = new List<IAbilityActivationRequirement>() };
        _harness.ImpactState.SetActiveAbilityActivation(
            Activator, new AbilityActiveActivation { ActivationId = "a", Ability = ability });

        _harness.Steps.ApplyRequirementEffects(Activator, Target, ability, FeatType.Flash1);

        _harness.Log.Should().Equal("BeginCost", $"BeginPaid:{Activator}:{Target}", $"CommitWeapon:{Activator}");
    }

    [Test]
    public void A_cast_of_another_ability_commits_nothing()
    {
        var ability = new AbilityDetail { Requirements = new List<IAbilityActivationRequirement>() };
        _harness.ImpactState.SetActiveAbilityActivation(
            Activator, new AbilityActiveActivation { ActivationId = "a", Ability = new AbilityDetail() });

        _harness.Steps.ApplyRequirementEffects(Activator, Target, ability, FeatType.Flash1);

        _harness.Log.Should().Equal("BeginCost", $"BeginPaid:{Activator}:{Target}");
    }
}
