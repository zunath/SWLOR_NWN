using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.NativeSinks;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The off-hand cycle, the paired ranged cycle and the paired ranged shot, the parts the dual-wield and Twin Pistol attack cycles
/// moved into. The cycles themselves run on native combat rounds and are shown by the in-engine tests (dual wield, Power Glove
/// pair and Twin Pistol); these cover what a unit run reaches: an actor with nothing pending, the companion delay, and how the
/// container, the attack sink, the Twin Pistol ability and the Leadership port reach the parts.
/// </summary>
[TestFixture]
public class CombatOffHandCycleServiceTests
{
    private const uint Actor = 7;

    private static CombatOffHandCycleService Build(List<string> calls, IEnumerable<IQueuedWeaponAbilityHitListener>? hitListeners = null) =>
        new(ScriptedService.Create<IStatusEffectCombatEventService>(calls),
            ScriptedService.Create<IPowerGloveEquipmentService>(calls),
            ScriptedService.Create<ICombatPointService>(calls),
            ScriptedService.Create<ISkillWeaponService>(calls),
            ScriptedService.Create<ILeadershipWeaponHitRecording>(calls),
            ScriptedService.Create<ILootService>(calls),
            ScriptedService.Create<ICombatSwingAnimationService>(calls),
            ScriptedService.Create<IEquipmentPredicatesService>(calls),
            hitListeners ?? Array.Empty<IQueuedWeaponAbilityHitListener>());

    private static CombatPairedRangedCycleService BuildPaired(List<string> calls) =>
        new(ScriptedService.Create<IStatusEffectCombatEventService>(calls),
            ScriptedService.Create<ITwinPistolEquipmentService>(calls),
            ScriptedService.Create<ICombatPairedRangedShotService>(calls),
            ScriptedService.Create<ICombatPairedRangedPresentationService>(calls),
            ScriptedService.Create<ICombatShotProfileService>(calls));

    [Test]
    public void An_actor_with_nothing_pending_has_no_companion_and_no_cancel_touches_a_service()
    {
        var calls = new List<string>();
        var cycle = Build(calls);
        var paired = BuildPaired(calls);

        paired.HasPendingCompanion(Actor).Should().BeFalse();
        paired.Cancel(Actor);
        cycle.CancelPendingHand(Actor);
        paired.ForgetDestroyed(Actor);
        ((IAttackCycleCancellation)paired).CancelAttackCycle(Actor);
        ((IAttackCycleCancellation)cycle).CancelAttackCycle(Actor);

        calls.Should().BeEmpty("a swing that was never held open has nothing to end");
        paired.HasPendingCompanion(Actor).Should().BeFalse();
    }

    [Test]
    public void The_off_hand_cycle_keeps_the_registered_hit_listeners_it_calls_for_a_glove_hit()
    {
        var listener = ScriptedService.Create<IQueuedWeaponAbilityHitListener>(new List<string>());

        var field = typeof(CombatOffHandCycleService).GetField("_queuedHitListeners", BindingFlags.NonPublic | BindingFlags.Instance)!;

        ((IQueuedWeaponAbilityHitListener[])field.GetValue(Build(new List<string>(), new[] { listener }))!).Should().Equal(listener);
        ((IQueuedWeaponAbilityHitListener[])field.GetValue(Build(new List<string>()))!).Should().BeEmpty();
    }

    [Test]
    public void The_container_gives_the_off_hand_cycle_the_queued_hit_part_as_its_one_listener()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        var listeners = provider.GetServices<IQueuedWeaponAbilityHitListener>().ToArray();

        listeners.Should().ContainSingle().Which.Should().BeSameAs(provider.GetRequiredService<IAbilityQueuedWeaponHitService>());
        var field = typeof(CombatOffHandCycleService).GetField("_queuedHitListeners", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((IQueuedWeaponAbilityHitListener[])field.GetValue(provider.GetRequiredService<ICombatOffHandCycleService>())!)
            .Should().Equal(listeners);
    }

    [TestCase(0, .45f)]
    [TestCase(1750, .45f)]
    [TestCase(2000, .5142857f)]
    [TestCase(3500, .9f)]
    public void The_companion_fires_a_fixed_share_of_the_swing_and_never_before_the_floor_swing_time(int swingMilliseconds, float seconds)
    {
        CombatPairedRangedCycleService.CompanionDelaySeconds(swingMilliseconds).Should().BeApproximately(seconds, .0001f);
    }

    [Test]
    public void The_parts_are_singletons_of_each_container_and_the_port_is_the_aura_service()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var first = ContainerHost.Create(services);
        using var second = ContainerHost.Create(services);

        first.GetRequiredService<ICombatOffHandCycleService>().Should().BeOfType<CombatOffHandCycleService>()
            .And.BeSameAs(first.GetRequiredService<ICombatOffHandCycleService>());
        first.GetRequiredService<ICombatPairedRangedCycleService>().Should().BeOfType<CombatPairedRangedCycleService>()
            .And.BeSameAs(first.GetRequiredService<ICombatPairedRangedCycleService>());
        first.GetRequiredService<ICombatPairedRangedCycleService>().Should().NotBeSameAs(second.GetRequiredService<ICombatPairedRangedCycleService>(),
            "each build has pending companion shots of its own");
        first.GetRequiredService<ICombatPairedRangedShotService>().Should().BeOfType<CombatPairedRangedShotService>();
        first.GetRequiredService<ICombatOffHandCycleService>().Should().NotBeSameAs(second.GetRequiredService<ICombatOffHandCycleService>(),
            "each build has pending hands of its own");
        first.GetRequiredService<ILeadershipWeaponHitRecording>().Should().BeSameAs(first.GetRequiredService<IAbilityAuraService>(),
            "the port hands out the aura service itself");
        typeof(IAbilityAuraService).GetInterfaces().Should().Contain(typeof(ILeadershipWeaponHitRecording));
        typeof(IAbilityAuraService).GetMethod(nameof(ILeadershipWeaponHitRecording.RecordLeadershipWeaponHit)).Should().BeNull(
            "the member lives on the port");
    }

    [Test]
    public void The_attack_sink_takes_the_off_hand_cycle_the_container_builds_and_keeps_nothing_else()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        var sink = provider.GetRequiredService<IOnAIActionAttackObjectSink>();
        var action = provider.GetRequiredService<ICombatAttackActionService>();
        var sinkHeld = typeof(OnAIActionAttackObjectSink).GetField("_action", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var actionHeld = typeof(CombatAttackActionService).GetField("_offHandCycle", BindingFlags.Instance | BindingFlags.NonPublic)!;

        sinkHeld.GetValue(sink).Should().BeSameAs(action);
        actionHeld.GetValue(action).Should().BeSameAs(provider.GetRequiredService<ICombatOffHandCycleService>());
        typeof(OnAIActionAttackObjectSink).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(ICombatAttackActionService));
        var source = File.ReadAllText(Path.Combine(FindServerFolder(), "NativeSinks", "OnAIActionAttackObjectSink.cs"));
        var constructor = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<ConstructorDeclarationSyntax>().Single();
        constructor.Body!.Statements.Select(statement => statement.ToString()).Should().Equal("_action = action;");
    }

    [Test]
    public void The_Twin_Pistol_ability_ends_the_companion_shot_and_the_pending_hand_through_the_cycle()
    {
        var pairedCalls = new List<string>();
        var handCalls = new List<string>();
        var ability = new CycleSeams(new IAttackCycleCancellation[]
        {
            ScriptedService.Create<ICombatPairedRangedCycleService>(pairedCalls), ScriptedService.Create<ICombatOffHandCycleService>(handCalls)
        });

        ability.EndAttackCycles(Actor);

        pairedCalls.Should().Equal($"CancelAttackCycle({Actor})");
        handCalls.Should().Equal($"CancelAttackCycle({Actor})");
    }

    [Test]
    public void The_container_hands_a_channel_the_paired_ranged_cycle_then_the_off_hand_cycle()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        provider.GetServices<IAttackCycleCancellation>().Should().Equal(
            provider.GetRequiredService<ICombatPairedRangedCycleService>(), provider.GetRequiredService<ICombatOffHandCycleService>());
        var held = typeof(TwinPistolAbilityService).GetField("_attackCycles", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((IEnumerable<IAttackCycleCancellation>)held.GetValue(provider.GetRequiredService<ITwinPistolAbilityService>())!)
            .Should().Equal(provider.GetServices<IAttackCycleCancellation>());
    }

    [Test]
    public void Each_cycle_ends_its_own_pending_swing_when_a_channel_cancels_it()
    {
        // The port's member is the cycle's own cancel: the companion shot for the paired ranged cycle, the pending hand for the
        // dual-wield cycle.
        Forwarded(typeof(CombatPairedRangedCycleService)).Should().Be("Cancel(actor)");
        Forwarded(typeof(CombatOffHandCycleService)).Should().Be("CancelPendingHand(actor)");
    }

    private static string Forwarded(Type cycle)
    {
        var source = File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", cycle.Name + ".cs"));
        var member = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.ExplicitInterfaceSpecifier?.Name.ToString() == nameof(IAttackCycleCancellation) &&
                              method.Identifier.Text == nameof(IAttackCycleCancellation.CancelAttackCycle));
        return member.ExpressionBody!.Expression.ToString();
    }

    private sealed class CycleSeams : TwinPistolAbilityService
    {
        public CycleSeams(IEnumerable<IAttackCycleCancellation> cycles)
            : base(FacadeForwarder.For<IPairedRangedTraitsService>(), FacadeForwarder.For<ITwinPistolMasteryService>(),
                FacadeForwarder.For<IAbilityService>(), FacadeForwarder.For<IStatusEffectService>(),
                FacadeForwarder.For<ICombatQueriesService>(), FacadeForwarder.For<ICombatResourcesService>(),
                FacadeForwarder.For<IAbilityImpactState>(), FacadeForwarder.For<IAbilityRepeatedImpactService>(), FacadeForwarder.For<ICombatShotProfileService>(),
                FacadeForwarder.For<ICombatPairedRangedPresentationService>(), Array.Empty<IAbilityActivationInterruption>(), cycles)
        {
        }

        public void EndAttackCycles(uint actor) => CancelAttackCycles(actor);
    }

    private static string FindServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;
        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
