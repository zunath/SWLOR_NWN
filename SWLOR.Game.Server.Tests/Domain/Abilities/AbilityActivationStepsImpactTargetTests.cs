using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The legality check of a committed delayed impact (P5-16u2): the activator, a required target, its line of sight and hostility,
/// a location target's area and a companion's authorization each end it.
/// </summary>
[TestFixture]
public class AbilityActivationStepsImpactTargetTests
{
    private const uint Activator = AbilityStepsHarness.Activator;
    private const uint Target = AbilityStepsHarness.Target;
    private const uint AreaA = 701;
    private const uint AreaB = 702;

    private AbilityStepsHarness _harness = null!;
    private readonly Location _here = AbilityStepsHarness.Place(1);
    private readonly Location _elsewhere = AbilityStepsHarness.Place(2);

    [SetUp]
    public void SetUp()
    {
        _harness = new AbilityStepsHarness();
        _harness.ValidObjects(Activator, Target);
        _harness.Engine.SetReturn("GetCurrentHitPoints", 30);
        _harness.Engine.SetReturn("LineOfSightObject", true);
        _harness.Engine.SetReturn("LineOfSightVector", true);
        _harness.Engine.SetReturn("GetIsReactionTypeHostile", true);
        _harness.Engine.SetReturnHandler("GetArea", args => AreaA);
        _harness.Engine.SetReturnHandler("GetAreaFromLocation", args => ReferenceEquals(args[0], _elsewhere) ? AreaB : AreaA);
    }

    [TearDown]
    public void TearDown() => _harness.Dispose();

    private static AbilityDetail Ability(bool requiresTarget = true, bool hostile = false) => new()
    {
        RequiresTarget = requiresTarget,
        IsHostileAbility = hostile
    };

    private bool Valid(AbilityDetail ability, Location? location = null) =>
        _harness.Steps.IsDelayedImpactTargetValid(Activator, Target, location ?? _here, ability);

    [Test]
    public void A_live_target_in_sight_is_valid()
    {
        Valid(Ability(hostile: true)).Should().BeTrue();
    }

    [Test]
    public void An_invalid_activator_ends_the_impact()
    {
        _harness.ValidObjects(Target);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void A_dead_activator_ends_the_impact()
    {
        _harness.Engine.SetReturnHandler("GetCurrentHitPoints", args => (uint)args[0]! == Activator ? 0 : 30);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void An_invalid_target_ends_the_impact_that_requires_one()
    {
        _harness.ValidObjects(Activator);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void A_dead_target_ends_the_impact_that_requires_one()
    {
        _harness.Engine.SetReturnHandler("GetCurrentHitPoints", args => (uint)args[0]! == Target ? 0 : 30);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void A_target_in_another_area_ends_the_impact()
    {
        _harness.Engine.SetReturnHandler("GetArea", args => (uint)args[0]! == Target ? AreaB : AreaA);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void A_target_out_of_sight_of_the_activator_ends_the_impact()
    {
        _harness.Engine.SetReturn("LineOfSightObject", false);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void A_target_behind_a_wall_by_position_ends_the_impact()
    {
        _harness.Engine.SetReturn("LineOfSightVector", false);

        Valid(Ability()).Should().BeFalse();
    }

    [Test]
    public void A_target_that_is_no_longer_hostile_ends_a_hostile_impact_only()
    {
        _harness.Engine.SetReturn("GetIsReactionTypeHostile", false);

        Valid(Ability(hostile: true)).Should().BeFalse();
        Valid(Ability(hostile: false)).Should().BeTrue();
    }

    [Test]
    public void An_ability_without_a_required_target_ignores_the_target_checks()
    {
        _harness.ValidObjects(Activator);

        Valid(Ability(requiresTarget: false)).Should().BeTrue();
    }

    [Test]
    public void A_location_target_in_another_area_ends_the_impact()
    {
        var ability = new AbilityDetail
        {
            RequiresTarget = false,
            IsAreaAbility = true,
            Targeting = new AbilityTargetingDetail(
                default, AbilityTargetingShapeType.Rect, 5f, 2f, AbilityTargetingFlags.None, null)
        };
        ability.RequiresLocationTarget.Should().BeTrue();

        Valid(ability, _elsewhere).Should().BeFalse();
        Valid(ability, _here).Should().BeTrue();
    }

    [Test]
    public void A_hostile_companion_impact_needs_its_owners_authorization()
    {
        _harness.Companions.Add(Activator);
        _harness.HostileAbilityAuthorized = false;

        Valid(Ability(hostile: true)).Should().BeFalse();

        _harness.HostileAbilityAuthorized = true;
        Valid(Ability(hostile: true)).Should().BeTrue();
    }
}
