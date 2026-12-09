using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.NativeSinks;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The eight attack roll parts (the roll, the creature roll, the accuracy, the defense, the critical, the critical rate, the
/// settlement and the feedback) the native attack roll moved into. The roll itself runs on native combat rounds and is shown by
/// the in-engine tests (combat pipeline, boss minimum hit chance, Twin Pistol accuracy); these cover what a unit run reaches:
/// the container's parts and their services, what the attack roll sink and the paired ranged shot hold, what stays in
/// <c>Native/ResolveAttackRoll.cs</c>, and the order of the cut hit and miss branch.
/// </summary>
[TestFixture]
public class CombatAttackRollServiceTests
{
    private static readonly (Type Interface, Type Part, Type[] Services)[] Parts =
    [
        (typeof(ICombatAttackRollService), typeof(CombatAttackRollService), [
            typeof(IWeaponAttackEligibilityService), typeof(ISkillWeaponService), typeof(ICombatQueriesService),
            typeof(IMeleeTechniqueService), typeof(IPairedRangedTraitsService), typeof(IStatusEffectCombatEventService),
            typeof(ICombatCreatureAttackRollService), typeof(ICombatForceConversionStanceService),
            typeof(ICombatAttackWeaponService), typeof(ICombatQueuedWeaponAbilityService)]),
        (typeof(ICombatCreatureAttackRollService), typeof(CombatCreatureAttackRollService), [
            typeof(ICombatAttackAccuracyService), typeof(ICombatAttackDefenseService), typeof(ICombatAttackSettlementService),
            typeof(ICombatAttackFeedbackService), typeof(ICombatQueriesService), typeof(ICombatRateModifiersService),
            typeof(ICombatAbilityHitService), typeof(ICombatDamageReflectionService), typeof(ICombatAttackWeaponService)]),
        (typeof(ICombatAttackAccuracyService), typeof(CombatAttackAccuracyService), [
            typeof(ICombatQueriesService), typeof(ICombatRatingService), typeof(IStatService), typeof(IMeleeTechniqueService),
            typeof(ICombatDamageModifiersService), typeof(IItemService), typeof(ICombatAttackWeaponService), typeof(IAbilityImpactState)]),
        (typeof(ICombatAttackDefenseService), typeof(CombatAttackDefenseService), [
            typeof(ICombatRatingService), typeof(ICombatRateModifiersService), typeof(ICombatDamageTakenService),
            typeof(ICombatDeflectionReactionService), typeof(ICombatAttackFeedbackService), typeof(ICombatSuppressionService),
            typeof(ICombatAbilityHitAdjustmentService), typeof(ICombatQueuedAbilityBonusService), typeof(ICombatQueuedWeaponAbilityService)]),
        (typeof(ICombatAttackCriticalService), typeof(CombatAttackCriticalService), [
            typeof(ICombatAbilityBonusService), typeof(ICombatAttackTimingService), typeof(ICombatQueuedAbilityBonusService),
            typeof(ICombatRateModifiersService), typeof(ICombatDamageModifiersService), typeof(ITemporaryStatModifierService),
            typeof(IPlayerNameService), typeof(ICombatAttackCriticalRateService), typeof(ICombatQueuedWeaponAbilityService)]),
        (typeof(ICombatAttackCriticalRateService), typeof(CombatAttackCriticalRateService), [
            typeof(IStatService), typeof(ICombatDamageModifiersService), typeof(ICombatAbilityHitAdjustmentService),
            typeof(ISkillWeaponService), typeof(IDBService)]),
        (typeof(ICombatAttackSettlementService), typeof(CombatAttackSettlementService), [
            typeof(ICombatDamageTakenEffectsService), typeof(ICombatRecorderService), typeof(ICombatQueuedAbilityBonusService),
            typeof(IPairedRangedTraitsService), typeof(IStatusEffectCombatEventService), typeof(ICombatAttackCriticalService),
            typeof(ICombatActivityService), typeof(ICombatForceConversionStanceService), typeof(ICombatAttackWeaponService),
            typeof(ICombatQueuedWeaponAbilityService), typeof(IEnumerable<IEmbattledPressureListener>)]),
        (typeof(ICombatAttackFeedbackService), typeof(CombatAttackFeedbackService), [
            typeof(ICombatFeedbackService), typeof(IPlayerNameService), typeof(ICombatQueuedWeaponAbilityService)])
    ];

    private static IEnumerable<TestCaseData> EachPart() =>
        Parts.Select(part => new TestCaseData(part.Interface, part.Part, part.Services).SetArgDisplayNames(part.Part.Name));

    [TestCaseSource(nameof(EachPart))]
    public void A_part_is_a_singleton_of_each_container_and_takes_the_services_the_map_lists(Type contract, Type part, Type[] services)
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var first = ContainerHost.Create(collection);
        using var second = ContainerHost.Create(collection);

        first.GetRequiredService(contract).Should().BeOfType(part).And.BeSameAs(first.GetRequiredService(contract));
        first.GetRequiredService(contract).Should().NotBeSameAs(second.GetRequiredService(contract), "each build has parts of its own");
        part.GetConstructors().Should().ContainSingle().Which.GetParameters().Select(parameter => parameter.ParameterType)
            .Should().Equal(services);
        services.Count(service => !service.IsGenericType || service.GetGenericTypeDefinition() != typeof(IEnumerable<>))
            .Should().BeLessThanOrEqualTo(10, "no part takes more than ten services (a listener set is not a service)");
        part.IsPublic.Should().BeTrue();
    }

    [Test]
    public void The_critical_rate_members_are_public_and_the_settlement_part_offers_the_cut_branch()
    {
        typeof(ICombatAttackCriticalRateService).GetMethods().Select(method => method.Name)
            .Should().BeEquivalentTo("CalculateCriticalRateModifier", "GetCriticalSkillRank");
        typeof(ICombatAttackSettlementService).GetMethods().Select(method => method.Name)
            .Should().BeEquivalentTo("SettleAttackRoll", "ApplyRollResult");
        typeof(ICombatAttackDefenseService).GetMethods().Select(method => method.Name)
            .Should().BeEquivalentTo("GetDefenderEvasion", "GetHitChanceModifier", "CheckDeflection");
        typeof(ICombatAttackAccuracyService).GetMethods().Select(method => method.Name)
            .Should().BeEquivalentTo("GetAttackerAccuracy", "GetAccuracyModifiers");
        typeof(ICombatAttackFeedbackService).GetMethods().Select(method => method.Name)
            .Should().BeEquivalentTo("SendAttackFeedback", "BuildDeflectionFeedback");
        typeof(ICombatAttackCriticalService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo("ResolveHitResult");
    }

    [Test]
    public void The_attack_roll_sink_takes_the_roll_part_the_container_builds_and_only_forwards_to_it()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);

        var sink = provider.GetRequiredService<IResolveAttackRollSink>();
        var held = typeof(ResolveAttackRollSink).GetField("_attackRoll", BindingFlags.Instance | BindingFlags.NonPublic)!;

        held.GetValue(sink).Should().BeSameAs(provider.GetRequiredService<ICombatAttackRollService>());
        typeof(ResolveAttackRollSink).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(ICombatAttackRollService));
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(FindServerFolder(), "NativeSinks", "ResolveAttackRollSink.cs")));
        tree.GetRoot().DescendantNodes().OfType<ConstructorDeclarationSyntax>().Single().Body!.Statements
            .Should().ContainSingle().Which.ToString().Should().Be("_attackRoll = attackRoll;");
        tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single().ExpressionBody!.Expression.ToString()
            .Should().Be("_attackRoll.ResolveWeaponRoll(thisPtr, pTarget)");
    }

    [Test]
    public void The_paired_ranged_shot_takes_the_roll_part_and_rolls_through_it()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);

        var held = typeof(CombatPairedRangedShotService).GetField("_attackRoll", BindingFlags.Instance | BindingFlags.NonPublic)!;
        held.GetValue(provider.GetRequiredService<ICombatPairedRangedShotService>())
            .Should().BeSameAs(provider.GetRequiredService<ICombatAttackRollService>());
        File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", "CombatPairedRangedShotService.cs"))
            .Should().Contain("_attackRoll.ResolveWeaponRoll((void*)creature.Pointer, (void*)target.Pointer);")
            .And.NotContain("ResolveAttackRoll.ResolveWeaponRoll");
    }

    [Test]
    public void The_hook_file_keeps_its_install_the_result_constants_and_the_landed_test_and_the_five_roll_files_are_gone()
    {
        var folder = Path.Combine(FindServerFolder(), "Native");
        foreach (var gone in new[] { "AttackRollAccuracy", "AttackRollCritical", "AttackRollDefense", "AttackRollFeedback", "AttackRollSettlement" })
            File.Exists(Path.Combine(folder, gone + ".cs")).Should().BeFalse(gone + ".cs moved into the Combat parts");

        typeof(ResolveAttackRoll).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(method => method.Name).Should().BeEquivalentTo("IsSuccessfulAttackResult");
        typeof(ResolveAttackRoll).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(method => method.Name).Should().BeEquivalentTo(new[] { "RegisterHook" }, "the install is the singleton's (D16)");
        foreach (var constant in new[] { "AttackResultAutomaticHit", "AttackResultRegularHit", "AttackResultDeflect", "AttackResultCriticalHit",
                     "AttackResultMiss", "DefaultMissedBy", "DefaultToHitMod", "DefaultToHitRoll" })
            typeof(ResolveAttackRoll).GetField(constant, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
                .IsAssembly.Should().BeTrue(constant + " is read by the parts through using static and stays internal");
    }

    [TestCase(7, true)]
    [TestCase(1, true)]
    [TestCase(3, true)]
    [TestCase(2, false)]
    [TestCase(4, false)]
    [TestCase(0, false)]
    public void Only_the_automatic_regular_and_critical_hit_results_are_landed(int result, bool landed)
    {
        typeof(ResolveAttackRoll).GetMethod("IsSuccessfulAttackResult", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(null, [result]).Should().Be(landed);
        Value("AttackResultAutomaticHit").Should().Be(7);
        Value("AttackResultRegularHit").Should().Be(1);
        Value("AttackResultDeflect").Should().Be(2);
        Value("AttackResultCriticalHit").Should().Be(3);
        Value("AttackResultMiss").Should().Be(4);
        Value("DefaultMissedBy").Should().Be(1);
        Value("DefaultToHitMod").Should().Be(1);
        Value("DefaultToHitRoll").Should().Be(1);
    }

    private static object? Value(string constant) =>
        typeof(ResolveAttackRoll).GetField(constant, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetRawConstantValue();

    [Test]
    public void The_cut_hit_and_miss_branch_keeps_its_order_and_is_called_where_it_was_cut()
    {
        var settlement = Parse("CombatAttackSettlementService.cs").DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "ApplyRollResult");
        settlement.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText).Should().Equal(
            "attacker", "defender", "attackerStats", "pAttackData", "weapon", "weaponSkillType", "autoAttackCycleCriticalRate",
            "isHit", "accuracyEvasionMiss", "deflected");
        var branch = settlement.Body!.Statements.Should().ContainSingle().Which.Should().BeOfType<IfStatementSyntax>().Subject;
        branch.Condition.ToString().Should().Be("isHit");
        Calls(branch.Statement).Should().Equal("_critical.ResolveHitResult", "_activity.TrackAttackActivity");
        Calls(branch.Else!.Statement).Should().Equal("_damageTakenEffects.TrackAvoidedAttack", "GetIsReactionTypeHostile",
            "_pairedRangedTraits.RecordAccuracyEvasionMiss", "_activity.TrackAttackActivity", "Log.Write", "Log.Write");

        var roll = Parse("CombatCreatureAttackRollService.cs").DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        var order = roll.Body!.Statements.OfType<ExpressionStatementSyntax>()
            .Select(statement => statement.Expression).OfType<InvocationExpressionSyntax>()
            .Select(call => call.Expression.ToString()).Where(name => name.StartsWith("_settlement.") || name.StartsWith("_feedback.") || name.StartsWith("_defense.")).ToArray();
        order.Should().Equal("_settlement.ApplyRollResult", "_settlement.SettleAttackRoll", "_feedback.SendAttackFeedback");
        roll.Body.Statements.OfType<LocalDeclarationStatementSyntax>().Select(statement => statement.Declaration.Variables.Single().Identifier.ValueText)
            .Should().ContainInOrder("deflectionSource", "deflected");
        roll.ToString().Should().NotContain("// Hit").And.NotContain("// Miss");
    }

    private static SyntaxNode Parse(string part) => CSharpSyntaxTree.ParseText(
        File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", part))).GetRoot();

    private static string[] Calls(StatementSyntax statement) => statement.DescendantNodes().OfType<InvocationExpressionSyntax>()
        .Select(call => call.Expression.ToString())
        .Where(name => name.StartsWith("_") || name == "GetIsReactionTypeHostile" || name == "Log.Write").ToArray();

    private static string FindServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;
        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
