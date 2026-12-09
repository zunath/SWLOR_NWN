using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.NativeSinks;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The three damage roll parts (the roll, its target damage and the Force conversion stance) the native weapon damage roll
/// moved into. The roll runs on native combat rounds and is shown by the in-engine tests (combat pipeline, single weapon, bare
/// handed attack skill, droid weapon, twin pistol); these cover what a unit run reaches: the container's parts and their
/// services, what the damage roll sink, the paired ranged shot, the attack roll and its settlement hold, what stays in
/// <c>Native/GetDamageRoll.cs</c>, the constants and the order of the roll's calls.
/// </summary>
[TestFixture]
public class CombatWeaponDamageRollServiceTests
{
    private static readonly (Type Interface, Type Part, Type[] Services)[] Parts =
    [
        (typeof(ICombatWeaponDamageRollService), typeof(CombatWeaponDamageRollService), [
            typeof(IWeaponAttackEligibilityService), typeof(ISkillWeaponService), typeof(ICombatForceConversionStanceService),
            typeof(ICombatRatingService), typeof(ICombatPointService), typeof(ICombatWeaponDamageTargetService),
            typeof(ICombatWeaponDamageStatsService), typeof(ICombatWeaponHitEffectsService), typeof(ICombatAttackWeaponService),
            typeof(IWeaponDamageService)]),
        (typeof(ICombatWeaponDamageTargetService), typeof(CombatWeaponDamageTargetService), [
            typeof(ICombatAutoAttackEffectsService), typeof(IStatService), typeof(IStatusEffectCombatEventService),
            typeof(ICombatDamageReflectionService), typeof(ICombatDamageRollService), typeof(ICombatCreatureWeaponDamageService),
            typeof(ICombatAttackWeaponService), typeof(ICombatQueuedWeaponAbilityService)]),
        (typeof(ICombatForceConversionStanceService), typeof(CombatForceConversionStanceService), [typeof(IStatService), typeof(ICombatQueuedWeaponAbilityService)])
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
        services.Length.Should().BeLessThanOrEqualTo(10, "no part takes more than ten services");
        part.IsPublic.Should().BeTrue();
    }

    [Test]
    public void The_interfaces_offer_the_members_the_map_lists()
    {
        typeof(ICombatWeaponDamageRollService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo("ResolveWeaponDamage");
        typeof(ICombatWeaponDamageTargetService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo("ProcessDamage");
        typeof(ICombatForceConversionStanceService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo(
            "PrepareForceConversionStanceAttack", "SettleForceConversionStanceAttack", "ApplyForceConversionStance");

        var resolve = typeof(ICombatWeaponDamageRollService).GetMethod("ResolveWeaponDamage")!;
        resolve.GetParameters().Select(parameter => parameter.Name).Should().Equal(
            "thisPtr", "pTarget", "bOffHand", "bCritical", "bSneakAttack", "bDeathAttack", "bForceMax",
            "convertedDamageScheduler", "weaponImpactScheduler", "damageTakenResolverCapture");
        resolve.GetParameters().Skip(4).Should().OnlyContain(parameter => parameter.IsOptional);
        resolve.GetParameters().Take(4).Should().OnlyContain(parameter => !parameter.IsOptional);
    }

    [Test]
    public void The_non_creature_adjustment_is_a_public_static_member_of_the_target_part_and_the_helpers_stay_private()
    {
        var adjustment = typeof(CombatWeaponDamageTargetService).GetMethod("ApplyNonCreatureOrdinaryAttackDamage",
            BindingFlags.Static | BindingFlags.Public);
        adjustment.Should().NotBeNull();
        adjustment!.GetParameters().Select(parameter => parameter.ParameterType).Should().Equal(typeof(int), typeof(int), typeof(int));

        typeof(CombatWeaponDamageTargetService).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => method.IsPrivate).Select(method => method.Name)
            .Should().BeEquivalentTo("AddDamageToAttackData", "CalculateTargetSpecificDamage");
        typeof(CombatWeaponDamageRollService).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => method.IsPrivate).Select(method => method.Name)
            .Should().BeEquivalentTo("LogAttackInfo", "GetFallbackAttackWeapon", "GetCreatureNaturalWeapon", "LogDamageCalculation", "IsLandedAttackOnDamageableTarget");
    }

    [Test]
    public void The_attribute_and_local_variable_constants_keep_their_values()
    {
        Constant(typeof(CombatWeaponDamageRollService), "AttributeNegativeThreshold").Should().Be(128);
        Constant(typeof(CombatWeaponDamageRollService), "AttributeNegativeOffset").Should().Be(256);
        Constant(typeof(CombatForceConversionStanceService), "ForceConversionAttackIndex").Should().Be("FORCE_CONVERSION_ATTACK_INDEX");
        Constant(typeof(CombatForceConversionStanceService), "ForceConversionAttackTarget").Should().Be("FORCE_CONVERSION_ATTACK_TARGET");
    }

    [Test]
    public void The_damage_roll_sink_takes_the_roll_part_the_container_builds_and_only_forwards_its_seven_parameters()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);

        var sink = provider.GetRequiredService<IGetDamageRollSink>();
        var held = typeof(GetDamageRollSink).GetField("_weaponDamageRoll", BindingFlags.Instance | BindingFlags.NonPublic)!;

        held.GetValue(sink).Should().BeSameAs(provider.GetRequiredService<ICombatWeaponDamageRollService>());
        typeof(GetDamageRollSink).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(ICombatWeaponDamageRollService));
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(FindServerFolder(), "NativeSinks", "GetDamageRollSink.cs")));
        tree.GetRoot().DescendantNodes().OfType<ConstructorDeclarationSyntax>().Single().Body!.Statements
            .Should().ContainSingle().Which.ToString().Should().Be("_weaponDamageRoll = weaponDamageRoll;");
        tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single().ExpressionBody!.Expression.ToString()
            .Should().Be("_weaponDamageRoll.ResolveWeaponDamage(thisPtr, pTarget, bOffHand, bCritical, bSneakAttack, bDeathAttack, bForceMax)");
    }

    [Test]
    public void The_paired_ranged_shot_takes_the_roll_part_and_rolls_the_damage_through_it()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);

        var held = typeof(CombatPairedRangedShotService).GetField("_weaponDamageRoll", BindingFlags.Instance | BindingFlags.NonPublic)!;
        held.GetValue(provider.GetRequiredService<ICombatPairedRangedShotService>())
            .Should().BeSameAs(provider.GetRequiredService<ICombatWeaponDamageRollService>());
        File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", "CombatPairedRangedShotService.cs"))
            .Should().Contain("_weaponDamageRoll.ResolveWeaponDamage((void*)creature.m_pStats.Pointer")
            .And.NotContain("GetDamageRoll.ResolveWeaponDamage");
    }

    [Test]
    public void The_attack_roll_and_its_settlement_hold_the_conversion_part_and_call_it_where_they_called_the_hook_file()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);
        var conversion = provider.GetRequiredService<ICombatForceConversionStanceService>();

        typeof(CombatAttackRollService).GetField("_forceConversion", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(provider.GetRequiredService<ICombatAttackRollService>()).Should().BeSameAs(conversion);
        typeof(CombatAttackSettlementService).GetField("_forceConversion", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(provider.GetRequiredService<ICombatAttackSettlementService>()).Should().BeSameAs(conversion);

        var roll = File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", "CombatAttackRollService.cs"));
        roll.Should().Contain("_forceConversion.PrepareForceConversionStanceAttack(attacker, targetObject, weaponSkillType);")
            .And.NotContain("GetDamageRoll.");
        var settlement = File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", "CombatAttackSettlementService.cs"));
        settlement.Should().Contain("_forceConversion.SettleForceConversionStanceAttack(")
            .And.NotContain("GetDamageRoll.");
    }

    [Test]
    public void The_hook_file_keeps_only_its_install()
    {
        typeof(GetDamageRoll).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Should().BeEmpty();
        typeof(GetDamageRoll).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(method => method.Name).Should().BeEquivalentTo(new[] { "RegisterHook" }, "the install is the singleton's (D16)");
        typeof(GetDamageRoll).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Should().BeEmpty("the attribute and local variable constants moved with their code");
    }

    [Test]
    public void The_damage_roll_keeps_the_order_of_its_calls()
    {
        var roll = Parse("CombatWeaponDamageRollService.cs").DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "ResolveWeaponDamage");
        var calls = roll.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString()).ToArray();

        calls.Should().ContainInOrder(
            "GetFallbackAttackWeapon",
            "_weaponAttackEligibility.IsAllowed",
            "LogAttackInfo",
            "_weaponDamageStats.ExtractWeaponDamageProfile",
            "_skillWeapon.GetWeaponSkill",
            "_forceConversion.ApplyForceConversionStance",
            "_rating.GetStatValueNative",
            "LogDamageCalculation",
            "_weaponDamageStats.ApplyCombatModeBonus",
            "_weaponDamageStats.ApplyMightModifierDamageBonus",
            "_rating.GetAttackNative",
            "IsLandedAttackOnDamageableTarget",
            "_point.CaptureNativeWeaponAttackPoint",
            "_damageTarget.ProcessDamage",
            "_weaponHitEffects.CompleteShot",
            "_weaponHitEffects.ApplyLandedHitEffects");
        roll.ToString().Should().NotContain("GameServices");
    }

    [Test]
    public void The_target_damage_keeps_the_order_of_its_calls_and_reaches_its_services_through_fields()
    {
        var tree = Parse("CombatWeaponDamageTargetService.cs");
        var process = tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "ProcessDamage");
        process.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString()).Should().ContainInOrder(
            "_queuedWeaponAbility.HasQueuedWeaponAbility",
            "_autoAttackEffects.ConsumeSuppressedAutoAttackDamageBonuses",
            "CalculateTargetSpecificDamage",
            "_attackWeapon.GetRoll",
            "ApplyNonCreatureOrdinaryAttackDamage",
            "_stat.GetStatAdjustment",
            "_statusEffectCombatEvent.NotifyPreDamageStatusEffects",
            "_damageReflection.ApplyDamageReflectionEffects",
            "AddDamageToAttackData");
        tree.DescendantTokens().Select(token => token.ValueText).Should().NotContain("GameServices");

        var target = tree.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "CalculateTargetSpecificDamage");
        target.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString()).Should().Equal(
            "CNWSObject.FromPointer", "_creatureWeaponDamage.CalculateCreatureDamage", "CNWSPlaceable.FromPointer",
            "_damageRoll.CalculateDamage", "CNWSDoor.FromPointer", "_damageRoll.CalculateDamage");
    }

    [Test]
    public void The_conversion_decides_before_the_roll_settles_after_it_and_reads_the_decision_when_damage_is_queried()
    {
        var methods = Parse("CombatForceConversionStanceService.cs").DescendantNodes().OfType<MethodDeclarationSyntax>().ToArray();
        methods.Select(method => method.Identifier.ValueText).Should().Equal(
            "PrepareForceConversionStanceAttack", "SettleForceConversionStanceAttack", "ApplyForceConversionStance");
        methods.Should().OnlyContain(method => method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)));
        methods.Should().OnlyContain(method => !method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.StaticKeyword)));

        var apply = methods.Single(method => method.Identifier.ValueText == "ApplyForceConversionStance");
        apply.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString())
            .Should().NotContain(name => name.StartsWith("SetLocal") || name.StartsWith("DeleteLocal") || name.StartsWith("_stat."),
                "a damage query only reads the decision the attack roll made");
        methods.Single(method => method.Identifier.ValueText == "SettleForceConversionStanceAttack")
            .DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString())
            .Should().Contain("_stat.ReduceFP").And.NotContain("SetLocalInt");
    }

    private static object? Constant(Type type, string name) =>
        type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetRawConstantValue();

    private static SyntaxNode Parse(string part) => CSharpSyntaxTree.ParseText(
        File.ReadAllText(Path.Combine(FindServerFolder(), "Domain", "Combat", part))).GetRoot();

    private static string FindServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;
        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
