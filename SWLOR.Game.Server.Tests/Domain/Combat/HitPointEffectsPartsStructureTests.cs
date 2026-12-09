using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// What the temporary hit point and ability scaling services and their two new parts promise: the melee damage taken part and the Heavy
/// Vibroblade activation part take the services their moved members read, the hosts they left no longer declare those members, no service
/// takes another deferred, and the container hands out one instance of each, the one the services that call it hold.
/// </summary>
[TestFixture]
public class HitPointEffectsPartsStructureTests
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static IEnumerable<Type> Services(Type service) => service.GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType);

    private static object? Field(object service, string name) =>
        service.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service);

    [Test]
    public void TheServicesAndTheNewPartsTakeTheServicesTheirMembersRead()
    {
        Services(typeof(TemporaryHitPointEffectsService)).Should().Equal(
            typeof(ITemporaryHitPointRecording), typeof(ICharacterRecording), typeof(IStatusEffectService));
        Services(typeof(AbilityEffectScalingService)).Should().Equal(
            typeof(ICombatAbilityMagnitudeService), typeof(ICombatResourcesService), typeof(ITemporaryHitPointEffectsService));
        Services(typeof(CombatMeleeDamageTakenEffectsService)).Should().Equal(
            typeof(ICombatResourcesService), typeof(ICombatTriggeredDamageService), typeof(IStatService), typeof(ITemporaryStatModifierService),
            typeof(ICombatRecorderService), typeof(IAbilityEffectScalingService));
        Services(typeof(CombatHeavyVibrobladeActivationService)).Should().Equal(
            typeof(ICombatQueriesService), typeof(ICombatResourcesService), typeof(IStatService), typeof(IStatusEffectApplicationService),
            typeof(ICombatRecorderService), typeof(ICombatAbilityOffenseEffectsService), typeof(ITemporaryHitPointEffectsService));
    }

    [TestCase(typeof(TemporaryHitPointEffectsService))]
    [TestCase(typeof(AbilityEffectScalingService))]
    [TestCase(typeof(CombatMeleeDamageTakenEffectsService))]
    [TestCase(typeof(CombatHeavyVibrobladeActivationService))]
    [TestCase(typeof(CombatDamageTakenEffectsService))]
    [TestCase(typeof(CombatAbilityWeaponActivationService))]
    public void NoServiceTakesAServiceDeferred(Type service)
    {
        Services(service).Where(type => type.IsGenericType &&
                (type.GetGenericTypeDefinition() == typeof(Lazy<>) || type.GetGenericTypeDefinition() == typeof(Func<>)))
            .Should().BeEmpty();
    }

    [Test]
    public void TheHostsNoLongerDeclareTheMembersThatMoved()
    {
        var melee = new[] { "ApplyMeleeDamageTakenEffects", "ApplyMeleeDamageTakenPoisonDamage" };
        var heavyVibroblade = new[] { "ApplyHeavyVibrobladeActivatedEffects", "ApplyGuardiansResolve" };

        typeof(CombatDamageTakenEffectsService).GetMethods(Declared).Select(method => method.Name).Intersect(melee).Should().BeEmpty();
        typeof(ICombatDamageTakenEffectsService).GetMethods().Select(method => method.Name).Intersect(melee).Should().BeEmpty();
        typeof(CombatAbilityWeaponActivationService).GetMethods(Declared).Select(method => method.Name).Intersect(heavyVibroblade).Should().BeEmpty();
        typeof(CombatMeleeDamageTakenEffectsService).GetMethods(Declared).Select(method => method.Name).Should().Contain(melee);
        typeof(CombatHeavyVibrobladeActivationService).GetMethods(Declared).Select(method => method.Name).Should().Contain(heavyVibroblade);
    }

    [Test]
    public void TheContainerHandsOutOneInstanceOfEachPartAndTheHostsHoldIt()
    {
        using var facades = new FacadeContainer();
        var melee = facades.Get<ICombatMeleeDamageTakenEffectsService>();
        var heavyVibroblade = facades.Get<ICombatHeavyVibrobladeActivationService>();

        melee.Should().BeOfType<CombatMeleeDamageTakenEffectsService>().And.BeSameAs(facades.Get<ICombatMeleeDamageTakenEffectsService>());
        heavyVibroblade.Should().BeOfType<CombatHeavyVibrobladeActivationService>().And.BeSameAs(facades.Get<ICombatHeavyVibrobladeActivationService>());
        Field(facades.Get<ICombatWeaponDamageMitigationService>(), "_meleeDamageTakenEffects").Should().BeSameAs(melee);
        Field(facades.Get<ICombatAbilityWeaponActivationService>(), "_heavyVibrobladeActivation").Should().BeSameAs(heavyVibroblade);
    }

    [Test]
    public void TheContainerHandsOutOneTemporaryHitPointServiceAndOneScalingServiceWhichTheirCallersHold()
    {
        using var facades = new FacadeContainer();
        var temporaryHitPoints = facades.Get<ITemporaryHitPointEffectsService>();
        var scaling = facades.Get<IAbilityEffectScalingService>();

        temporaryHitPoints.Should().BeOfType<TemporaryHitPointEffectsService>().And.BeSameAs(facades.Get<ITemporaryHitPointEffectsService>());
        scaling.Should().BeOfType<AbilityEffectScalingService>().And.BeSameAs(facades.Get<IAbilityEffectScalingService>());
        Field(facades.Get<ICreatureStatService>(), "_temporaryHitPointEffects").Should().BeSameAs(temporaryHitPoints);
        Field(facades.Get<ICombatAbilityCostEffectsService>(), "_temporaryHitPointEffects").Should().BeSameAs(temporaryHitPoints);
        Field(facades.Get<ICombatDamageTakenEffectsService>(), "_temporaryHitPointEffects").Should().BeSameAs(temporaryHitPoints);
        Field(facades.Get<ICombatDamageTakenService>(), "_temporaryHitPointEffects").Should().BeSameAs(temporaryHitPoints);
        Field(facades.Get<ICombatHeavyVibrobladeActivationService>(), "_temporaryHitPointEffects").Should().BeSameAs(temporaryHitPoints);
        Field(scaling, "_temporaryHitPointEffects").Should().BeSameAs(temporaryHitPoints);
        Field(facades.Get<ICombatDamageTakenService>(), "_abilityEffectScaling").Should().BeSameAs(scaling);
        Field(facades.Get<ICombatMeleeDamageTakenEffectsService>(), "_abilityEffectScaling").Should().BeSameAs(scaling);
    }
}
