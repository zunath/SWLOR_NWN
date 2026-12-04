using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The activation targeting telegraphs of the ability activation steps (P5-16u2): one telegraph per targeting shape, where it stands
/// and which way it faces, which targetings draw nothing, and the cancel of a list of ids.
/// </summary>
[TestFixture]
public class AbilityActivationStepsTelegraphTests
{
    private const uint Activator = AbilityStepsHarness.Activator;
    private const uint Target = AbilityStepsHarness.Target;
    private const float Delay = 2f;

    private static readonly Vector3 ActivatorAt = new(1f, 1f, 0f);
    private static readonly Vector3 TargetAt = new(1f, 5f, 0f);

    private AbilityStepsHarness _harness = null!;
    private readonly Location _nowhere = AbilityStepsHarness.Place(0);
    private readonly Location _somewhere = AbilityStepsHarness.Place(9);

    [SetUp]
    public void SetUp()
    {
        _harness = new AbilityStepsHarness();
        _harness.ValidObjects(Activator, Target);
        _harness.Engine.SetReturnHandler("GetPosition", args => (uint)args[0]! == Activator ? ActivatorAt : TargetAt);
        _harness.Engine.SetReturnHandler("GetAreaFromLocation", args => ReferenceEquals(args[0], _somewhere) ? 700u : AbilityStepsHarness.Invalid);
        _harness.Engine.SetReturnHandler("GetPositionFromLocation", args => new Vector3(7f, 8f, 0f));
    }

    [TearDown]
    public void TearDown() => _harness.Dispose();

    private static AbilityTargetingDetail Targeting(
        AbilityTargetingShapeType shape, float sizeX = 3f, float sizeY = 2f, AbilityTargetingFlags flags = AbilityTargetingFlags.None) =>
        new(default, shape, sizeX, sizeY, flags, null);

    private List<string> Display(AbilityDetail ability, float delay = Delay, uint target = Target, Location? location = null) =>
        _harness.Steps.DisplayActivationTargetingTelegraphs(Activator, target, location ?? _nowhere, ability, delay);

    private static float FacingTarget => (float)Math.Atan2(TargetAt.Y - ActivatorAt.Y, TargetAt.X - ActivatorAt.X);

    [Test]
    public void No_activation_delay_shows_no_telegraph()
    {
        var ids = Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Sphere) }, delay: 0f);

        ids.Should().BeEmpty();
        _harness.Log.Should().BeEmpty();
    }

    [Test]
    public void A_sphere_stands_on_the_target_and_is_hostile_for_a_hostile_ability()
    {
        var ids = Display(new AbilityDetail { IsHostileAbility = true, Targeting = Targeting(AbilityTargetingShapeType.Sphere) });

        ids.Should().Equal("t1");
        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Sphere", TargetAt, 3f, Delay, true));
    }

    [Test]
    public void A_hemisphere_on_the_caster_is_hostile_when_its_targeting_harms_enemies()
    {
        var flags = AbilityTargetingFlags.OriginOnSelf | AbilityTargetingFlags.HarmsEnemies;

        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.HSphere, flags: flags) });

        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Sphere", ActivatorAt, 3f, Delay, true));
    }

    [Test]
    public void A_friendly_sphere_is_not_hostile()
    {
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Sphere) });

        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Sphere", TargetAt, 3f, Delay, false));
    }

    [Test]
    public void The_dynamic_size_of_the_targeting_sizes_the_telegraph()
    {
        var targeting = new AbilityTargetingDetail(
            default, AbilityTargetingShapeType.Sphere, 3f, 2f, AbilityTargetingFlags.None, (_, size) => size * 2f);

        Display(new AbilityDetail { Targeting = targeting });

        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Sphere", TargetAt, 6f, Delay, false));
    }

    [Test]
    public void A_rect_is_a_line_from_the_target_toward_it_from_the_caster()
    {
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Rect, 6f, 1.5f) });

        var origin = CombatImpactShapeGeometry.ResolveOrigin(TargetAt, FacingTarget, CombatImpactAreaShape.Line, false);
        var length = CombatImpactShapeGeometry.ResolveLength(CombatImpactAreaShape.Line, 6f, false);
        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Line", origin, FacingTarget, length, 1.5f, Delay, false));
    }

    [Test]
    public void A_rect_from_the_caster_with_a_back_offset_starts_behind_it()
    {
        var flags = AbilityTargetingFlags.OriginOnSelf | AbilityTargetingFlags.BackOffsetOrigin;

        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Rect, 6f, 1.5f, flags) });

        var origin = CombatImpactShapeGeometry.ResolveOrigin(ActivatorAt, FacingTarget, CombatImpactAreaShape.Line, true);
        var length = CombatImpactShapeGeometry.ResolveLength(CombatImpactAreaShape.Line, 6f, true);
        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Line", origin, FacingTarget, length, 1.5f, Delay, false));
    }

    [Test]
    public void A_cone_from_the_caster_opens_toward_the_target()
    {
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Cone, 8f, 4f, AbilityTargetingFlags.OriginOnSelf) });

        var origin = CombatImpactShapeGeometry.ResolveOrigin(ActivatorAt, FacingTarget, CombatImpactAreaShape.Cone, false);
        var length = CombatImpactShapeGeometry.ResolveLength(CombatImpactAreaShape.Cone, 8f, false);
        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Cone", origin, FacingTarget, length, 4f, Delay, false));
    }

    [Test]
    public void A_cone_with_a_back_offset_starts_behind_the_caster()
    {
        var flags = AbilityTargetingFlags.OriginOnSelf | AbilityTargetingFlags.BackOffsetOrigin;

        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Cone, 8f, 4f, flags) });

        var origin = CombatImpactShapeGeometry.ResolveOrigin(ActivatorAt, FacingTarget, CombatImpactAreaShape.Cone, true);
        var length = CombatImpactShapeGeometry.ResolveLength(CombatImpactAreaShape.Cone, 8f, true);
        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Cone", origin, FacingTarget, length, 4f, Delay, false));
    }

    [Test]
    public void A_targeting_with_no_shape_no_size_or_no_detail_shows_nothing()
    {
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.None) }).Should().BeEmpty();
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Sphere, sizeX: 0f) }).Should().BeEmpty();
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Rect, sizeY: -1f) }).Should().BeEmpty();
        Display(new AbilityDetail { Targeting = null }).Should().BeEmpty();

        _harness.Log.Should().BeEmpty();
    }

    [Test]
    public void A_blank_telegraph_id_is_not_kept()
    {
        _harness.TelegraphId = " ";

        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Sphere) }).Should().BeEmpty();
    }

    [Test]
    public void The_additional_targetings_each_add_their_own_telegraph()
    {
        var ability = new AbilityDetail
        {
            Targeting = Targeting(AbilityTargetingShapeType.Sphere),
            AdditionalActivationTargeting = new List<AbilityTargetingDetail>
            {
                Targeting(AbilityTargetingShapeType.Sphere, 5f),
                Targeting(AbilityTargetingShapeType.None)
            }
        };

        var ids = Display(ability);

        ids.Should().HaveCount(2);
        _harness.Log.Should().Equal(
            AbilityStepsHarness.Entry("Sphere", TargetAt, 3f, Delay, false),
            AbilityStepsHarness.Entry("Sphere", TargetAt, 5f, Delay, false));
    }

    [Test]
    public void With_no_target_a_sphere_stands_on_the_chosen_location()
    {
        _harness.ValidObjects(Activator, 700);

        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Sphere) }, location: _somewhere);

        _harness.Log.Should().Equal(AbilityStepsHarness.Entry("Sphere", new Vector3(7f, 8f, 0f), 3f, Delay, false));
    }

    [Test]
    public void With_no_target_and_no_location_a_sphere_stands_on_the_caster_and_a_line_faces_its_facing()
    {
        _harness.ValidObjects(Activator);
        _harness.Engine.SetReturn("GetFacing", 90f);

        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Sphere) });
        Display(new AbilityDetail { Targeting = Targeting(AbilityTargetingShapeType.Rect) });

        var facing = 90f * ((float)Math.PI / 180f);
        var origin = CombatImpactShapeGeometry.ResolveOrigin(ActivatorAt, facing, CombatImpactAreaShape.Line, false);
        var length = CombatImpactShapeGeometry.ResolveLength(CombatImpactAreaShape.Line, 3f, false);
        _harness.Log.Should().Equal(
            AbilityStepsHarness.Entry("Sphere", ActivatorAt, 3f, Delay, false),
            AbilityStepsHarness.Entry("Line", origin, facing, length, 2f, Delay, false));
    }

    [Test]
    public void Cancelling_the_telegraphs_skips_the_blank_ids()
    {
        _harness.Steps.CancelActivationTargetingTelegraphs(new List<string> { "a", "", " ", "b" });

        _harness.Log.Should().Equal("Cancel:a", "Cancel:b");
    }
}
