using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Feature.AbilityDefinition.TwinPistol;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Service;

public class TwinPistolPresentationTests
{
    [Test]
    public void CrossSkillRanksKeepANeutralFallbackAndReservePairedClipsForCompatibleEquipment()
    {
        var abilities = typeof(TwinPistolAbilityDefinitionBase).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(TwinPistolAbilityDefinitionBase).IsAssignableFrom(type))
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities())
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        abilities.Should().HaveCount(22);
        AbilityAnimationBinding.Apply(abilities, ActiveAbilityAnimationCatalog.Entries
            .Where(entry => entry.Feats.Any(abilities.ContainsKey)));
        foreach (var ability in abilities.Values)
        {
            ability.AnimationEquipmentRequirement.Should().Be(AnimationEquipmentRequirement.TwinPistol);
            AbilityAnimationBinding.ActivationClip(ability, true, 0, equipmentCompatible: false).Should().BeNull();
            AbilityAnimationBinding.ImpactClip(ability, true, equipmentCompatible: false).Should().BeNull();
            if (ability.IsChanneled)
            {
                // The explicit channel owns its activation choreography; cross-trained
                // weapons use the neutral impact gesture for each fired volley instead.
                ability.HasGeneratedAnimationBinding.Should().BeFalse();
                AbilityAnimationBinding.ActivationType(ability, true, 0, equipmentCompatible: false).Should().Be(Animation.Invalid);
                ability.ImpactAnimationType.Should().Be(Animation.CastOutAnimation);
                AbilityAnimationBinding.ActivationClip(ability, true, 0).Should().Be(AuthoredAnimation.FocusedBurst);
            }
            else if (ability.UsesAuthoredImpactAnimation)
            {
                ability.ImpactAnimationType.Should().Be(Animation.CastOutAnimation);
                AbilityAnimationBinding.ImpactClip(ability, true).Should().NotBeNull();
            }
            else
            {
                AbilityAnimationBinding.ActivationType(ability, true, 0, equipmentCompatible: false).Should().Be(Animation.CastOutAnimation);
                AbilityAnimationBinding.ActivationClip(ability, true, 0).Should().NotBeNull();
            }
        }
    }

    [TestCase(0f)]
    [TestCase(90f)]
    [TestCase(180f)]
    [TestCase(270f)]
    public void CompanionLaunchRemainsLeftOfTheActorAtEveryCardinalFacing(float facing)
    {
        var radians = facing * MathF.PI / 180f;
        var forward = new Vector3(MathF.Cos(radians), MathF.Sin(radians), 0f);
        var left = new Vector3(-forward.Y, forward.X, 0f);
        var origin = new Vector3(20f, 30f, 2f);
        var delta = PairedRangedPresentation.ResolveMuzzle(origin, facing, true) - origin;
        Vector3.Dot(delta, left).Should().BeGreaterThan(.05f);
        Vector3.Dot(delta, forward).Should().BeGreaterThan(.5f);
        delta.Z.Should().BeGreaterThan(1f);
    }

    [TestCase(0f)]
    [TestCase(90f)]
    [TestCase(180f)]
    [TestCase(270f)]
    public void MainAndCompanionMuzzlesRemainDistinctAfterMovementAndTurning(float facing)
    {
        var radians = facing * MathF.PI / 180f;
        var forward = new Vector3(MathF.Cos(radians), MathF.Sin(radians), 0f);
        var right = new Vector3(forward.Y, -forward.X, 0f);
        var origin = new Vector3(35f, 45f, 3f);
        var main = PairedRangedPresentation.ResolveMuzzle(origin, facing, false);
        var companion = PairedRangedPresentation.ResolveMuzzle(origin, facing, true);

        var (mainOffset, companionOffset) = PairedMuzzleCatalog.Bodies[PairedMuzzleCatalog.ReferenceBody];
        foreach (var (point, offset) in new[] { (main, mainOffset), (companion, companionOffset) })
        {
            Vector3.Dot(point - origin, right).Should().BeApproximately(offset.X, .00001f);
            Vector3.Dot(point - origin, forward).Should().BeApproximately(offset.Y, .00001f);
            (point.Z - origin.Z).Should().BeApproximately(offset.Z, .00001f);
        }
    }

    [Test]
    public void EveryPlayableFrameHasItsOwnMuzzlesWithTheMainHandToTheRight()
    {
        PairedMuzzleCatalog.Bodies.Keys.Should().BeEquivalentTo(
            "pmh", "pfh", "pme", "pfe", "pmd", "pfd", "pmo", "pfo", "pmz", "pfz");
        foreach (var (body, (main, companion)) in PairedMuzzleCatalog.Bodies)
        {
            (main.X - companion.X).Should().BeGreaterThan(.04f, body);
            main.Y.Should().BeInRange(.7f, 1.2f, body);
            companion.Y.Should().BeInRange(.7f, 1.2f, body);
            main.Z.Should().BeInRange(1.1f, 1.75f, body);
            companion.Z.Should().BeInRange(1.1f, 1.75f, body);
        }
        // Read from the female skeleton: her arms are lower and closer together than the male human's.
        PairedMuzzleCatalog.Get("pfh", false).Should().Be(PairedMuzzleCatalog.Bodies["pfh"].Main)
            .And.NotBe(PairedMuzzleCatalog.Get("pmh", false));
        PairedMuzzleCatalog.Get("c_wolf", true).Should().Be(PairedMuzzleCatalog.Bodies["pmh"].Companion);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void VisualScaleChangesOnlyTheAuthoredOffset(bool companion)
    {
        var origin = new Vector3(20f, 30f, 2f);
        var normal = PairedRangedPresentation.ResolveMuzzle(origin, 45f, companion) - origin;
        var large = PairedRangedPresentation.ResolveMuzzle(origin, 45f, companion, 2f) - origin;
        Vector3.Distance(large, normal * 2f).Should().BeLessThan(.00001f);
        PairedRangedPresentation.FlightSeconds(0f).Should().BeGreaterThan(0f);
        PairedRangedPresentation.FlightSeconds(25f).Should().Be(.5f);
    }

    [TestCase(1000, .45f)]
    [TestCase(1750, .45f)]
    [TestCase(3500, .9f)]
    [TestCase(4833, 1.24277f)]
    public void CompanionKeepsItsPlaceInTheStretchedSwingClip(int swingMilliseconds, float expectedSeconds)
    {
        PairedRangedAttackCycle.CompanionDelaySeconds(swingMilliseconds).Should().BeApproximately(expectedSeconds, .0001f);
    }

    [TestCase(true, 11u, true)]
    [TestCase(true, 12u, true)]
    [TestCase(true, 13u, false)]
    [TestCase(false, 11u, false)]
    [TestCase(false, 12u, false)]
    [TestCase(true, 0x7f000000u, false)]
    public void ActiveProjectilesRequireTheCurrentPairAndOneOfItsTwoWeapons(bool activePair, uint weapon, bool expected)
    {
        PairedRangedPresentation.ShouldPresentAbilityWeapon(activePair, weapon, 11u, 12u).Should().Be(expected);
    }

    [Test]
    public void SimultaneousBothHandRushAndOtherLegalLaunchesKeepIndependentAnchorsUntilArrival()
    {
        var leases = new long[PairedRangedPresentation.SourceAnchorCount];
        var slots = Enumerable.Range(0, 15)
            .Select(_ => PairedRangedPresentation.LeaseProjectileAnchor(leases, 1000, 25f)).ToArray();
        slots.Should().OnlyContain(slot => slot >= 0);
        slots.Distinct().Should().HaveCount(15, "each overlapping hand and target retains its own source");
        leases.Count(until => until == 1600).Should().Be(15);
        PairedRangedPresentation.LeaseProjectileAnchor(leases, 1000, 25f).Should().BeGreaterThanOrEqualTo(0);
        PairedRangedPresentation.LeaseProjectileAnchor(leases, 1000, 25f).Should().Be(-1,
            "cosmetic overload cannot reposition an in-flight source or grow the object pool");
        PairedRangedPresentation.LeaseProjectileAnchor(leases, 1599, 25f).Should().Be(-1);
        PairedRangedPresentation.LeaseProjectileAnchor(leases, 1600, 25f).Should().Be(1,
            "the companion takes the first slot waiting at the left barrel");
    }

    [Test]
    public void EachHandFiresFromTheSlotsWaitingAtItsBarrelBeforeBorrowingAnother()
    {
        var leases = new long[PairedRangedPresentation.SourceAnchorCount];
        var companionSlots = Enumerable.Range(0, 8)
            .Select(_ => PairedRangedPresentation.LeaseProjectileAnchor(leases, 1000, 25f, true)).ToArray();
        companionSlots.Should().OnlyContain(slot => PairedRangedPresentation.IsCompanionSlot(slot),
            "the eight companion slots are parked at the left barrel");
        var mainSlot = PairedRangedPresentation.LeaseProjectileAnchor(leases, 1000, 25f, false);
        PairedRangedPresentation.IsCompanionSlot(mainSlot).Should().BeFalse("the right hand keeps its own parked slots");
        var borrowed = PairedRangedPresentation.LeaseProjectileAnchor(leases, 1000, 25f, true);
        borrowed.Should().BeGreaterThanOrEqualTo(0, "a busy hand borrows a free slot from the other barrel");
        PairedRangedPresentation.IsCompanionSlot(borrowed).Should().BeFalse();
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(14, false)]
    [TestCase(15, true)]
    public void SlotsAlternateBetweenTheRightAndLeftBarrels(int slot, bool companion)
    {
        var origin = new Vector3(20f, 30f, 2f);
        PairedRangedPresentation.ResolveSlotMuzzle(origin, 45f, slot)
            .Should().Be(PairedRangedPresentation.ResolveMuzzle(origin, 45f, companion));
    }

    [Test]
    public void TheInertCompanionHasItsOwnGripAndNeverMatchesAShieldOrMeleePair()
    {
        var companion = AbilityAnimationEquipment.ResolveGrip(BaseItem.CompanionPistol, 1, 1, 0, 3);
        companion.Should().Be(AnimationWeaponGrip.CompanionPistol);
        AbilityAnimationEquipment.IsCompatible(AnimationEquipmentRequirement.TwinPistol,
            AnimationWeaponGrip.Pistol, companion).Should().BeTrue();
        AbilityAnimationEquipment.IsCompatible(AnimationEquipmentRequirement.WeaponAndShield,
            AnimationWeaponGrip.OneHanded, companion).Should().BeFalse();
        AbilityAnimationEquipment.IsCompatible(AnimationEquipmentRequirement.DualWield,
            AnimationWeaponGrip.OneHanded, companion).Should().BeFalse();
        AbilityAnimationEquipment.IsCompatible(AnimationEquipmentRequirement.TwinPistol,
            AnimationWeaponGrip.Pistol, AnimationWeaponGrip.Empty).Should().BeFalse();
    }
}
