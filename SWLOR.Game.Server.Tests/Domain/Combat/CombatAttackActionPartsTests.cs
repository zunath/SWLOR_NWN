using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.NativeSinks;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The action, ready attack, movement, round and swing parts the attack action moved into. The parts run on native
/// creatures and combat rounds, which the in-engine tests (combat pipeline, melee techniques, dual wield, Twin Pistol) show; these
/// cover what a unit run reaches: the two per-creature tables of the movement part, how the container builds the parts and the
/// attack sink (which only forwards to the action part), and that the parts keep only what they are given.
/// </summary>
[TestFixture]
public class CombatAttackActionPartsTests
{
    private static CombatAttackMovementService NewMovement() =>
        new(ScriptedService.Create<ICombatLeash>(new List<string>()), ScriptedService.Create<ICombatAttackTimingService>(new List<string>()));

    private static float DirectionOf(CombatAttackMovementService movement, uint attacker) =>
        (float)typeof(CombatAttackMovementService)
            .GetMethod("GetRangedRepositionDirection", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(movement, new object[] { attacker })!;

    private static void Alternate(CombatAttackMovementService movement, uint attacker) =>
        typeof(CombatAttackMovementService)
            .GetMethod("AlternateRangedRepositionDirection", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(movement, new object[] { attacker });

    [Test]
    public void A_new_movement_part_has_empty_tables_and_the_properties_return_the_same_tables()
    {
        var movement = NewMovement();

        movement.CreatureAttackDelays.Should().BeEmpty();
        movement.RangedRepositionDirections.Should().BeEmpty();
        movement.CreatureAttackDelays.Should().BeSameAs(movement.CreatureAttackDelays);
        movement.RangedRepositionDirections.Should().BeSameAs(movement.RangedRepositionDirections);
    }

    [TestCase(10u, 1f)]
    [TestCase(11u, -1f)]
    public void A_ranged_attacker_without_an_entry_circles_to_the_side_its_id_picks(uint attacker, float direction)
    {
        var movement = NewMovement();

        DirectionOf(movement, attacker).Should().Be(direction);
        movement.RangedRepositionDirections.Should().BeEmpty("reading the direction records nothing");
    }

    [Test]
    public void An_alternated_direction_is_kept_until_the_entry_is_removed()
    {
        var movement = NewMovement();

        Alternate(movement, 10);
        DirectionOf(movement, 10).Should().Be(-1f);
        movement.RangedRepositionDirections[10].Should().Be(-1f);
        Alternate(movement, 10);
        DirectionOf(movement, 10).Should().Be(1f);

        movement.RangedRepositionDirections.Remove(10);
        DirectionOf(movement, 10).Should().Be(1f, "an even id starts on the positive side again");
        movement.RangedRepositionDirections[11] = 1f;
        DirectionOf(movement, 11).Should().Be(1f, "a recorded side wins over the id's parity");
    }

    [Test]
    public void Each_movement_part_has_tables_of_its_own()
    {
        var first = NewMovement();
        var second = NewMovement();

        first.CreatureAttackDelays[5] = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Alternate(first, 6);

        second.CreatureAttackDelays.Should().BeEmpty();
        second.RangedRepositionDirections.Should().BeEmpty();
    }

    [Test]
    public void The_parts_are_singletons_of_each_container_and_the_sink_holds_that_containers_parts()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var first = ContainerHost.Create(services);
        using var second = ContainerHost.Create(services);

        first.GetRequiredService<ICombatAttackMovementService>().Should().BeOfType<CombatAttackMovementService>()
            .And.BeSameAs(first.GetRequiredService<ICombatAttackMovementService>());
        first.GetRequiredService<ICombatAttackRoundService>().Should().BeOfType<CombatAttackRoundService>();
        first.GetRequiredService<ICombatAttackSwingService>().Should().BeOfType<CombatAttackSwingService>();
        first.GetRequiredService<ICombatAttackMovementService>().Should().NotBeSameAs(second.GetRequiredService<ICombatAttackMovementService>(),
            "each build has tables of its own");

        first.GetRequiredService<ICombatAttackReadyService>().Should().BeOfType<CombatAttackReadyService>()
            .And.BeSameAs(first.GetRequiredService<ICombatAttackReadyService>());
        first.GetRequiredService<ICombatAttackActionService>().Should().BeOfType<CombatAttackActionService>()
            .And.BeSameAs(first.GetRequiredService<ICombatAttackActionService>());

        var sink = first.GetRequiredService<IOnAIActionAttackObjectSink>();
        Held(sink, "_action").Should().BeSameAs(first.GetRequiredService<ICombatAttackActionService>());
        var action = first.GetRequiredService<ICombatAttackActionService>();
        Held(action, "_movement").Should().BeSameAs(first.GetRequiredService<ICombatAttackMovementService>());
        Held(action, "_ready").Should().BeSameAs(first.GetRequiredService<ICombatAttackReadyService>());
        var ready = first.GetRequiredService<ICombatAttackReadyService>();
        Held(ready, "_movement").Should().BeSameAs(first.GetRequiredService<ICombatAttackMovementService>());
        Held(ready, "_round").Should().BeSameAs(first.GetRequiredService<ICombatAttackRoundService>());
        Held(ready, "_swing").Should().BeSameAs(first.GetRequiredService<ICombatAttackSwingService>());
        Held(first.GetRequiredService<ICombatAttackRoundService>(), "_movement").Should().BeSameAs(first.GetRequiredService<ICombatAttackMovementService>());
        Held(first.GetRequiredService<ICombatAttackRoundService>(), "_swing").Should().BeSameAs(first.GetRequiredService<ICombatAttackSwingService>());
        Held(first.GetRequiredService<ICombatAttackSwingService>(), "_offHandCycle").Should().BeSameAs(first.GetRequiredService<ICombatOffHandCycleService>());
        Held(action, "_offHandCycle").Should().BeSameAs(first.GetRequiredService<ICombatOffHandCycleService>());
        Held(first.GetRequiredService<ICombatAttackSwingService>(), "_pairedRangedCycle").Should().BeSameAs(first.GetRequiredService<ICombatPairedRangedCycleService>());
        Held(action, "_pairedRangedCycle").Should().BeSameAs(first.GetRequiredService<ICombatPairedRangedCycleService>());
        first.GetRequiredService<ICombatAttackActionService>().Should().NotBeSameAs(second.GetRequiredService<ICombatAttackActionService>());
    }

    [Test]
    public void The_action_and_ready_parts_tell_the_paired_ranged_traits_then_the_ordinary_traits_of_a_target_change()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        // The order the two attack traits services were called in before they shared the port.
        var traits = new IAttackTargetTraits[]
        {
            provider.GetRequiredService<IPairedRangedTraitsService>(), provider.GetRequiredService<IOrdinaryAttackTraitsService>()
        };
        provider.GetServices<IAttackTargetTraits>().Should().Equal(traits);
        ((IAttackTargetTraits[])Held(provider.GetRequiredService<ICombatAttackActionService>(), "_targetTraits")!).Should().Equal(traits);
        ((IAttackTargetTraits[])Held(provider.GetRequiredService<ICombatAttackReadyService>(), "_targetTraits")!).Should().Equal(traits);
        typeof(IPairedRangedTraitsService).GetInterfaces().Should().Contain(typeof(IAttackTargetTraits));
        typeof(IOrdinaryAttackTraitsService).GetInterfaces().Should().Contain(typeof(IAttackTargetTraits));
    }

    [Test]
    public void The_sink_forwards_the_engine_call_to_the_action_part_and_does_nothing_else()
    {
        var source = File.ReadAllText(Path.Combine(FindServerFolder(), "NativeSinks", "OnAIActionAttackObjectSink.cs"));
        var method = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();

        method.Identifier.Text.Should().Be("AttackObject");
        method.ExpressionBody!.Expression.ToString().Should().Be("_action.AttackObject(creature, node)");
    }

    [Test]
    public void A_missing_target_object_is_not_an_active_attack_target()
    {
        var isActive = typeof(CombatAttackActionService).GetMethod("IsActiveAttackTarget", BindingFlags.Static | BindingFlags.NonPublic)!;

        isActive.Invoke(null, new object?[] { null, null, 0x7F000001u }).Should().Be(false);
    }

    [TestCase("CombatAttackMovementService", "_leash = leash;", "_attackTiming = attackTiming;")]
    [TestCase("CombatAttackActionService", "_targetTraits = targetTraits.ToArray();", "_queries = queries;", "_attackTiming = attackTiming;", "_weaponAttackEligibility = weaponAttackEligibility;", "_offHandCycle = offHandCycle;", "_pairedRangedCycle = pairedRangedCycle;", "_movement = movement;", "_ready = ready;", "_impactState = impactState;", "_twinPistolEquipmentErrors = twinPistolEquipmentErrors;")]
    [TestCase("CombatAttackReadyService", "_movement = movement;", "_twinPistolEquipment = twinPistolEquipment;", "_targetTraits = targetTraits.ToArray();", "_skill = skill;", "_skillWeapon = skillWeapon;", "_swing = swing;", "_round = round;", "_swingAnimation = swingAnimation;", "_attackWeapon = attackWeapon;", "_equipmentPredicates = equipmentPredicates;", "_weaponAttackTiming = weaponAttackTiming;")]
    [TestCase("CombatAttackRoundService", "_movement = movement;", "_attackTiming = attackTiming;", "_swing = swing;")]
    [TestCase("CombatAttackSwingService", "_statusEffectCombatEvent = statusEffectCombatEvent;", "_attackTiming = attackTiming;", "_offHandCycle = offHandCycle;", "_swingAnimation = swingAnimation;", "_pairedRangedCycle = pairedRangedCycle;", "_weaponAttackTiming = weaponAttackTiming;")]
    public void A_part_constructor_only_keeps_what_it_is_given(string part, params string[] statements)
    {
        var source = File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", part + ".cs"));
        var constructor = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<ConstructorDeclarationSyntax>().Single();

        constructor.Body!.Statements.Select(statement => statement.ToString()).Should().Equal(statements);
    }

    [Test]
    public void A_swing_carries_what_its_cycle_resolves_with_and_compares_by_value()
    {
        var swing = new AttackSwing(SkillType.TwinPistol, SkillType.TwinPistol, SkillType.Invalid, false, false, true, 1500, 1800, 1700, 2, 3);
        var same = swing with { };

        swing.Should().Be(same);
        (swing with { EffectiveAttackDelay = 1000 }).Should().NotBe(swing);
        swing.EffectiveAttackDelay.Should().Be(1500);
        swing.UnbuffedAttackDelay.Should().Be(1800);
        swing.LimitedNoDelayRemainingAttacks.Should().Be(3);
        typeof(AttackSwing).IsPublic.Should().BeTrue("the swing part's interface exposes it");
    }

    private static object? Held(object holder, string field) =>
        holder.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(holder);

    private static string FindServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;

        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
