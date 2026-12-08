using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// What the death split promises about its three parts: the death service keeps the two handlers it has and takes ten services (the
/// map's limit), the respawn part takes four and owns the login handler, the dying part takes one and owns the dying handler, none takes
/// a service deferred, and the container hands out one instance of each, with the death service holding the respawn part's instance and
/// the revive rules as the listener of a player's death.
/// </summary>
[TestFixture]
public class DeathPartsStructureTests
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static ParameterInfo[] Services(Type part) => part.GetConstructors().Single().GetParameters();

    private static IEnumerable<string> Handlers(Type part) => part.GetMethods(Declared)
        .SelectMany(method => method.GetCustomAttributes<NWNEventHandler>().Select(handler => $"{method.Name}:{handler.Script}"))
        .OrderBy(name => name, StringComparer.Ordinal);

    [Test]
    public void TheDeathServiceTakesTenServicesTheRespawnPartFourAndTheDyingPartOne()
    {
        Services(typeof(DeathService)).Select(parameter => parameter.ParameterType).Should().Equal(
            typeof(IDBService), typeof(INamedAnimationService), typeof(IMessagingService), typeof(IPlayerNameService),
            typeof(IStatusEffectService), typeof(IStatusEffectApplicationService), typeof(ICombatRecorderService),
            typeof(ICombatRecordDamageService), typeof(IEnumerable<ICreatureRevivedListener>), typeof(IPlayerTemporaryEffectsService),
            typeof(IDeathRespawnService), typeof(IEnumerable<IQueuedWeaponAbilityClearing>), typeof(IEnumerable<IPlayerDeathListener>));
        Services(typeof(DeathDyingService)).Select(parameter => parameter.ParameterType).Should().Equal(typeof(ICombatDamageTakenService));
        Services(typeof(DeathRespawnService)).Select(parameter => parameter.ParameterType).Should().Equal(
            typeof(IDBService), typeof(IAreaLookup), typeof(ICityUpgradeLookup), typeof(IPlayerNameService));
    }

    [TestCase(typeof(DeathService))]
    [TestCase(typeof(DeathRespawnService))]
    [TestCase(typeof(DeathDyingService))]
    public void NoDeathPartTakesAServiceDeferred(Type part)
    {
        Services(part).Where(parameter => parameter.ParameterType.IsGenericType &&
                (parameter.ParameterType.GetGenericTypeDefinition() == typeof(Lazy<>) || parameter.ParameterType.GetGenericTypeDefinition() == typeof(Func<>)))
            .Should().BeEmpty();
    }

    [Test]
    public void TheHandlersStayWhereTheyWereTheLoginHandlerIsTheRespawnPartsOwnAndTheDyingHandlerTheDyingParts()
    {
        Handlers(typeof(DeathService)).Should().Equal(
            $"OnPlayerDeath:{ScriptName.OnModuleDeath}", $"OnPlayerRespawn:{ScriptName.OnModuleRespawn}");
        Handlers(typeof(DeathRespawnService)).Should().Equal($"InitializeRespawnPoint:{ScriptName.OnModuleEnter}");
        Handlers(typeof(DeathDyingService)).Should().Equal($"OnPlayerDying:{ScriptName.OnModuleDying}");
    }

    [Test]
    public void TheDeathServiceNoLongerDeclaresTheMembersThatMoved()
    {
        var moved = new[]
        {
            "InitializeRespawnPoint", "GetRespawnLocation", "HasRespawnArea", "IsWalkable", "SendToHomePoint", "ApplyPenalties", "WriteAudit",
            "OnPlayerDying", "TryPreventFatalDamageAndGrantTemporaryHP"
        };

        typeof(DeathService).GetMethods(Declared).Select(method => method.Name).Intersect(moved).Should().BeEmpty();
        typeof(IDeathService).GetMethods().Select(method => method.Name).Intersect(moved).Should().BeEmpty();
    }

    [Test]
    public void TheContainerHandsOutOneDyingPartAndTheReviveRulesAreTheDeathServicesOnlyListener()
    {
        using var facades = new FacadeContainer();

        facades.Get<IDeathDyingService>().Should().BeOfType<DeathDyingService>().And.BeSameAs(facades.Get<IDeathDyingService>());
        var listeners = typeof(DeathService).GetField("_deathListeners", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(facades.Get<IDeathService>()).Should().BeAssignableTo<IPlayerDeathListener[]>().Subject;
        listeners.Should().ContainSingle().Which.Should().BeSameAs(facades.Get<IReviveRulesService>());
        facades.Get<IReviveRulesService>().Should().BeOfType<ReviveRulesService>();
    }

    [Test]
    public void TheContainerHandsOutOneInstanceOfEachPartAndTheDeathServiceHoldsTheRespawnPartsInstance()
    {
        using var facades = new FacadeContainer();
        var respawn = facades.Get<IDeathRespawnService>();

        respawn.Should().BeOfType<DeathRespawnService>().And.BeSameAs(facades.Get<IDeathRespawnService>());
        facades.Get<IDeathService>().Should().BeOfType<DeathService>().And.BeSameAs(facades.Get<IDeathService>());
        typeof(DeathService).GetField("_respawn", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(facades.Get<IDeathService>())
            .Should().BeSameAs(respawn);
    }
}
