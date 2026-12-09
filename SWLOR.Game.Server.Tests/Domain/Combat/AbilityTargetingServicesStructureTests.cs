using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// What the ability targeting and Leadership command scaling services and the deflection ally guard part promise: each takes the
/// services its members read, the party searches and the command scaling are instance members while the checks that read no service
/// stay static, the damage taken effects no longer declare the deflection record, no service takes another deferred, and the container
/// hands out one instance of each, the one the services that call it hold and the one GameServices resolves.
/// </summary>
[TestFixture]
public class AbilityTargetingServicesStructureTests
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static IEnumerable<Type> Services(Type service) => service.GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType);

    private static object? Field(object service, string name) =>
        service.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service);

    private static MethodInfo Method(Type type, string name) => type.GetMethods(Declared).Single(method => method.Name == name);

    [Test]
    public void TheNewServicesAndThePartTakeTheServicesTheirMembersRead()
    {
        Services(typeof(AbilityTargetingService)).Should().Equal(typeof(IPartyRoster));
        Services(typeof(LeadershipCommandScalingService)).Should().Equal(typeof(IStatService));
        Services(typeof(CombatDeflectionAllyGuardService)).Should().Equal(
            typeof(ICombatDefenseMemoryService), typeof(IStatService), typeof(ITemporaryStatModifierService), typeof(IAbilityTargetingService));
    }

    [Test]
    public void TheCallersTakeTheNewServicesAndTheDamageTakenEffectsNoLongerTakeTheDefenseMemory()
    {
        Services(typeof(CombatAbilityStatusAppliedService)).Should().EndWith(new[] { typeof(IAbilityTargetingService), typeof(ILeadershipCommandScalingService) });
        Services(typeof(CombatAbilityDefenseEffectsService)).Should().EndWith(typeof(IAbilityTargetingService));
        Services(typeof(CombatAbilityWeaponActivationService)).Should().EndWith(typeof(IAbilityTargetingService));
        Services(typeof(CombatDeflectionReactionService)).Should().Contain(typeof(ICombatDeflectionAllyGuardService))
            .And.NotContain(typeof(ICombatDamageTakenEffectsService));
        Services(typeof(CombatDamageTakenEffectsService)).Should().NotContain(typeof(ICombatDefenseMemoryService));
    }

    [TestCase(typeof(AbilityTargetingService))]
    [TestCase(typeof(LeadershipCommandScalingService))]
    [TestCase(typeof(CombatDeflectionAllyGuardService))]
    [TestCase(typeof(CombatDamageTakenEffectsService))]
    [TestCase(typeof(CombatDeflectionReactionService))]
    [TestCase(typeof(CombatAbilityStatusAppliedService))]
    [TestCase(typeof(CombatAbilityDefenseEffectsService))]
    [TestCase(typeof(CombatAbilityWeaponActivationService))]
    public void NoServiceTakesAServiceDeferred(Type service)
    {
        Services(service).Where(type => type.IsGenericType &&
                (type.GetGenericTypeDefinition() == typeof(Lazy<>) || type.GetGenericTypeDefinition() == typeof(Func<>)))
            .Should().BeEmpty();
    }

    [Test]
    public void ThePartySearchesAndTheCommandScalingAreInstanceMembersAndTheOtherChecksStayStatic()
    {
        foreach (var name in new[] { "GetFriendlyTargets", "GetFriendlyTargetsNearLocation" })
            Method(typeof(AbilityTargetingService), name).IsStatic.Should().BeFalse(name + " reads the party roster");
        foreach (var name in new[] { "ValidateFriendlyTarget", "ResolveFriendlyTarget", "GetHostileTargetsNearLocation", "ResolveImpactLocation" })
            Method(typeof(AbilityTargetingService), name).IsStatic.Should().BeTrue(name + " reads no service");
        foreach (var name in new[] { "GetLeadershipCommandRadius", "ApplyLeadershipCommandRadiusBonus", "ApplyLeadershipCommandDurationBonus" })
            Method(typeof(LeadershipCommandScalingService), name).IsStatic.Should().BeFalse(name + " reads the stat service");

        typeof(IAbilityTargetingService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo("GetFriendlyTargets", "GetFriendlyTargetsNearLocation");
    }

    [Test]
    public void TheDamageTakenEffectsNoLongerDeclareTheDeflectionRecord()
    {
        var moved = new[] { "TrackDeflection", "ApplyDeflectionNearbyAllyGuard" };

        typeof(CombatDamageTakenEffectsService).GetMethods(Declared).Select(method => method.Name).Intersect(moved).Should().BeEmpty();
        typeof(ICombatDamageTakenEffectsService).GetMethods().Select(method => method.Name).Intersect(moved).Should().BeEmpty();
        typeof(CombatDeflectionAllyGuardService).GetMethods(Declared).Select(method => method.Name).Should().Contain(moved);
        typeof(ICombatDeflectionAllyGuardService).GetMethods().Select(method => method.Name).Should().Equal("TrackDeflection");
    }

    [Test]
    public void TheTacticalUplinkPartySearchLeavesTheDeviceEffectsSoTheyStayAtTenServices()
    {
        typeof(DeviceAbilityEffects).GetMethods(Declared).Select(method => method.Name).Should().NotContain("ApplyTacticalUplink");
        typeof(DeviceTacticalUplinkEffects).GetMethod("ApplyTacticalUplink", BindingFlags.Public | BindingFlags.Static).Should().NotBeNull();
    }

    [Test]
    public void TheContainerHandsOutOneInstanceOfEachAndTheCallersHoldIt()
    {
        using var facades = new FacadeContainer();
        var targeting = facades.Get<IAbilityTargetingService>();
        var leadership = facades.Get<ILeadershipCommandScalingService>();
        var allyGuard = facades.Get<ICombatDeflectionAllyGuardService>();

        targeting.Should().BeOfType<AbilityTargetingService>().And.BeSameAs(facades.Get<IAbilityTargetingService>());
        leadership.Should().BeOfType<LeadershipCommandScalingService>().And.BeSameAs(facades.Get<ILeadershipCommandScalingService>());
        allyGuard.Should().BeOfType<CombatDeflectionAllyGuardService>().And.BeSameAs(facades.Get<ICombatDeflectionAllyGuardService>());
        Field(facades.Get<ICombatAbilityStatusAppliedService>(), "_abilityTargeting").Should().BeSameAs(targeting);
        Field(facades.Get<ICombatAbilityStatusAppliedService>(), "_leadershipCommandScaling").Should().BeSameAs(leadership);
        Field(facades.Get<ICombatAbilityDefenseEffectsService>(), "_abilityTargeting").Should().BeSameAs(targeting);
        Field(facades.Get<ICombatAbilityWeaponActivationService>(), "_abilityTargeting").Should().BeSameAs(targeting);
        Field(allyGuard, "_abilityTargeting").Should().BeSameAs(targeting);
        Field(allyGuard, "_defenseMemory").Should().BeSameAs(facades.Get<ICombatDefenseMemoryService>());
        Field(facades.Get<ICombatDeflectionReactionService>(), "_deflectionAllyGuard").Should().BeSameAs(allyGuard);
        Field(targeting, "_partyRoster").Should().BeSameAs(facades.Get<IPartyRoster>());

        using (facades.Install())
        {
            GameServices.AbilityTargeting.Should().BeSameAs(targeting);
            GameServices.LeadershipCommandScaling.Should().BeSameAs(leadership);
            GameServices.CombatDeflectionAllyGuard.Should().BeSameAs(allyGuard);
        }
    }
}
