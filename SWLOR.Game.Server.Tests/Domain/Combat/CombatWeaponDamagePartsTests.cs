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
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The four weapon damage parts (the weapon stats, the creature damage, its mitigation and the hit effects) the native weapon
/// damage roll's remaining statics moved into. The roll runs on native combat rounds and is shown by the in-engine tests
/// (combat pipeline, single weapon, bare handed attack skill, droid weapon, twin pistol, power glove); these cover what a unit
/// run reaches: the container's parts and their services, the members, the stats part's behavior without a weapon, the three
/// runs cut out of the creature roll (each as a method of its own, in the order the roll ran it), and what no longer exists in
/// <c>Native/</c>.
/// </summary>
[TestFixture]
public class CombatWeaponDamagePartsTests
{
    private static readonly (Type Interface, Type Part, Type[] Services)[] Parts =
    [
        (typeof(ICombatWeaponDamageStatsService), typeof(CombatWeaponDamageStatsService), [
            typeof(ICombatQueriesService), typeof(ICombatRatingService), typeof(IStatService), typeof(IItemService),
            typeof(ICombatAbilityBonusService), typeof(ICombatHitEffectsService), typeof(IMeleeTechniqueService)]),
        (typeof(ICombatCreatureWeaponDamageService), typeof(CombatCreatureWeaponDamageService), [
            typeof(ICombatWeaponDamageMitigationService), typeof(ICombatWeaponDamageStatsService), typeof(IMeleeTechniqueService),
            typeof(ICombatDamageModifiersService), typeof(ICombatFeedbackService), typeof(ICombatQueuedAbilityBonusService),
            typeof(ICombatAutoAttackEffectsService)]),
        (typeof(ICombatWeaponDamageMitigationService), typeof(CombatWeaponDamageMitigationService), [
            typeof(ICombatGuardedHitService), typeof(ICombatDamageTakenEffectsService), typeof(ICombatDamageTakenService),
            typeof(ICombatAbilityBonusService), typeof(ICombatDamageReflectionService), typeof(IResistanceService),
            typeof(ICombatRatingService), typeof(ICombatDamageModifiersService), typeof(IPowerGloveEquipmentService)]),
        (typeof(ICombatWeaponHitEffectsService), typeof(CombatWeaponHitEffectsService), [
            typeof(IPairedRangedTraitsService), typeof(IOrdinaryAttackTraitsService), typeof(ITwinPistolMasteryService),
            typeof(ICombatPointService), typeof(ICombatResourcesService), typeof(ICombatFeedbackService),
            typeof(ICombatCriticalHitEffectsService), typeof(ICombatRecorderService), typeof(ICombatHitEffectsService)])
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

    [TestCaseSource(nameof(EachPart))]
    public void A_part_has_a_GameServices_property_that_resolves_it(Type contract, Type part, Type[] services)
    {
        var name = part.Name.Substring(0, part.Name.Length - "Service".Length);
        var property = typeof(GameServices).GetProperty(name, BindingFlags.Public | BindingFlags.Static);

        property.Should().NotBeNull();
        property!.PropertyType.Should().Be(contract);
        File.ReadAllText(Path.Combine(FindServerFolder(), "Composition", "ServiceRegistrations.cs"))
            .Should().Contain($"services.AddSingleton<{contract.Name}, {part.Name}>();");
    }

    [Test]
    public void The_interfaces_offer_the_members_the_map_lists()
    {
        MethodNames(typeof(ICombatWeaponDamageStatsService)).Should().BeEquivalentTo(
            "ExtractWeaponDamageProfile", "GetWeaponDamageAbilityType", "GetWeaponDeltaCap", "ApplyCombatModeBonus",
            "ApplyMightModifierDamageBonus", "CalculateAttackDamage");
        MethodNames(typeof(ICombatCreatureWeaponDamageService)).Should().BeEquivalentTo("CalculateCreatureDamage");
        MethodNames(typeof(ICombatWeaponDamageMitigationService)).Should().BeEquivalentTo(
            "CaptureDamageTakenResolution", "ApplyCreatureDamageTaken", "ResolveCreatureDefense", "ApplyCreatureDamageTail");
        MethodNames(typeof(ICombatWeaponHitEffectsService)).Should().BeEquivalentTo("CompleteShot", "ApplyLandedHitEffects");
    }

    [Test]
    public void The_cut_methods_take_the_parameters_the_map_names_and_hand_back_what_the_roll_still_needs()
    {
        var defense = typeof(ICombatWeaponDamageMitigationService).GetMethod("ResolveCreatureDefense")!;
        defense.GetParameters().Select(parameter => parameter.Name).Should().Equal(
            "attacker", "target", "damageType", "bOffHand", "skillType", "resolvedDefenderStat", "resolvedDamagePower");
        defense.GetParameters().Skip(5).Should().OnlyContain(parameter => parameter.IsOut);
        defense.ReturnType.Should().Be(typeof(int));

        var attackDamage = typeof(ICombatWeaponDamageStatsService).GetMethod("CalculateAttackDamage")!;
        attackDamage.GetParameters().Select(parameter => parameter.Name).Should().Equal(
            "attacker", "target", "damageProfile", "skillType", "isLandedAttack", "consumedGuardedHitBonuses");
        attackDamage.GetParameters().Last().IsOut.Should().BeTrue();
        attackDamage.GetParameters().Last().ParameterType.GetElementType().Should().Be(typeof((int DMGBonus, int EnmityBonus)));

        var tail = typeof(ICombatWeaponDamageMitigationService).GetMethod("ApplyCreatureDamageTail")!;
        tail.GetParameters().Select(parameter => parameter.Name).Should().Equal(
            "attacker", "target", "damageType", "damage", "targetStatusDamageAdjustment", "convertedDamageScheduler",
            "damageTakenResolverCapture", "damageFlags", "damagePower", "attackType", "isLandedAttack", "guardedHitBonuses");
        tail.GetParameters().Should().OnlyContain(parameter => !parameter.IsOut && !parameter.ParameterType.IsByRef,
            "the damage is a value parameter the tail reassigns, as the local was");
        tail.ReturnType.Should().Be(typeof(int));
    }

    [Test]
    public void Without_a_weapon_the_stats_part_gives_the_unarmed_fallback_and_changes_nothing()
    {
        var stats = new CombatWeaponDamageStatsService(null!, null!, null!, null!, null!, null!, null!);

        var profile = stats.ExtractWeaponDamageProfile(null!);
        profile.DamageType.Should().Be(CombatDamageType.Physical);
        profile.Damage.Should().Be(1);
        profile.HasItemDamage.Should().BeFalse("the one-point fallback is not a weapon DMG property");

        stats.GetWeaponDamageAbilityType(1, null!).Should().Be(AbilityType.Might);
        stats.GetWeaponDeltaCap(null!).Should().Be(0);

        var own = new WeaponDamageProfile(CombatDamageType.Fire, 12);
        stats.ApplyCombatModeBonus(null!, own).Should().Be(own);
        stats.ApplyMightModifierDamageBonus(null!, null!, own).Should().Be(own);
    }

    [Test]
    public void The_weapon_damage_profile_is_a_public_struct_of_the_combat_domain_and_defaults_to_item_damage()
    {
        typeof(WeaponDamageProfile).Namespace.Should().Be("SWLOR.Game.Server.Domain.Combat");
        typeof(WeaponDamageProfile).IsPublic.Should().BeTrue();
        typeof(WeaponDamageProfile).IsValueType.Should().BeTrue();

        var profile = new WeaponDamageProfile(CombatDamageType.Ice, 7);
        (profile.DamageType, profile.Damage, profile.HasItemDamage).Should().Be((CombatDamageType.Ice, 7, true));
    }

    [Test]
    public void The_constants_keep_their_values()
    {
        Constant(typeof(CombatWeaponDamageStatsService), "PowerAttackDamageBonus").Should().Be(3);
        Constant(typeof(CombatWeaponDamageStatsService), "ImprovedPowerAttackDamageBonus").Should().Be(6);
        Constant(typeof(CombatWeaponDamageStatsService), "DefaultPhysicalDamage").Should().Be(1);
        Constant(typeof(CombatWeaponDamageStatsService), "PowerAttackMode").Should().Be(2);
        Constant(typeof(CombatWeaponDamageStatsService), "ImprovedPowerAttackMode").Should().Be(3);
        Constant(typeof(CombatWeaponDamageMitigationService), "ElectricalDroidMultiplier").Should().Be(2);
    }

    [Test]
    public void The_helpers_stay_private_and_the_resolved_damage_power_is_not_offered()
    {
        Private(typeof(CombatWeaponDamageStatsService)).Should().BeEquivalentTo(
            "ResolveWeaponDamageType", "GetWeaponRequiredSkillRank", "GetWeaponDeltaCapFromRequiredSkillRank");
        Private(typeof(CombatWeaponDamageMitigationService)).Should().BeEquivalentTo("ResolveDamagePower");
        Private(typeof(CombatWeaponHitEffectsService)).Should().BeEquivalentTo("PublishDamageDealtEvent");
    }

    [Test]
    public void The_attack_damage_cut_keeps_the_order_of_its_calls_and_consumes_only_for_a_landed_attack()
    {
        var method = Method("CombatWeaponDamageStatsService.cs", "CalculateAttackDamage");

        Calls(method).Should().Equal(
            "_abilityBonus.ConsumeNextAttackGuardedHitAutoAttackBonuses",
            "_abilityBonus.ConsumeStatusAppliedNextAttackDamageBonus",
            "_hitEffects.ConsumeAutoAttackCycleDamageBonus",
            "_meleeTechnique.TakeOrdinaryPower",
            "_queries.GetRangedAttackDamageFlatAdjustment");
        method.DescendantNodes().OfType<ConditionalExpressionSyntax>().Select(node => node.Condition.ToString())
            .Should().Equal("isLandedAttack", "isLandedAttack", "isLandedAttack");
        method.Body!.Statements.Last().ToString().Should().Be("return attackDamage;");
    }

    [Test]
    public void The_defense_cut_keeps_the_order_of_its_calls_and_resolves_the_damage_power_after_the_defender_stat()
    {
        var method = Method("CombatWeaponDamageMitigationService.cs", "ResolveCreatureDefense");

        Calls(method).Should().Equal(
            "damageType.GetDefenseAbilityType",
            "_rating.GetStatValueNative",
            "ResolveDamagePower",
            "_rating.GetDefenseNative",
            "_damageModifiers.ApplyStatusSourceDefenseModifiers",
            "_damageTaken.ApplyIncomingPhysicalToForceDefenseConversion",
            "_damageModifiers.ApplyStatusSourceDefenseModifiers",
            "_rating.GetDefenseNative",
            "CombatDamageType.Force.GetDefenseAbilityType",
            "_damageModifiers.ApplyRangedAttackDefenseIgnore");
        method.Body!.Statements.TakeLast(3).Select(statement => statement.ToString()).Should().Equal(
            "resolvedDefenderStat = defenderStat;", "resolvedDamagePower = damagePower;", "return defense;");
    }

    [Test]
    public void The_tail_cut_keeps_the_order_of_its_calls_and_both_returns()
    {
        var method = Method("CombatWeaponDamageMitigationService.cs", "ApplyCreatureDamageTail");

        Calls(method).Should().Equal(
            "_damageReflection.ApplyIncomingPhysicalToForceConversion",
            "_damageTaken.ApplyTypedLeadershipDamageTakenModifier",
            "_resistance.ApplyResistanceToDamageNative",
            "damageType.TryGetElementalResistanceType",
            "damageTakenResolverCapture",
            "CaptureDamageTakenResolution",
            "ApplyCreatureDamageTaken");
        method.DescendantNodes().OfType<ReturnStatementSyntax>().Should().HaveCount(2);
        method.ToString().Should().Contain("damage *= ElectricalDroidMultiplier;").And.Contain("guardedHitBonuses.EnmityBonus");
    }

    [Test]
    public void The_creature_roll_calls_the_three_cuts_where_the_runs_stood_and_reaches_its_services_through_fields()
    {
        var tree = Parse("CombatCreatureWeaponDamageService.cs");
        var method = tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        method.Identifier.ValueText.Should().Be("CalculateCreatureDamage");

        Calls(method).Should().ContainInOrder(
            "CNWSCreature.FromPointer",
            "_mitigation.ResolveCreatureDefense",
            "_stats.CalculateAttackDamage",
            "Log.Write",
            "_damageModifiers.ApplyTargetStatusAttackModifiers",
            "_damageModifiers.CalculateDamageWithCriticalMitigation",
            "_feedback.SendIncomingCriticalHitDowngradeFeedback",
            "_queuedAbilityBonus.ConsumeOpeningAutoAttackCriticalDamageAdjustment",
            "_damageModifiers.ApplyCriticalDamageModifier",
            "_autoAttackEffects.ApplyAutoAttackDamageModifiers",
            "RangedWeaponAttackContext.GetRoll",
            "_damageModifiers.ApplyDamageDealtModifiers",
            "_meleeTechnique.ApplyOrdinaryDamageModifiers",
            "_mitigation.ApplyCreatureDamageTail");
        method.Body!.Statements.Last().ToString().Should().StartWith("return _mitigation.ApplyCreatureDamageTail(");
        tree.DescendantTokens().Select(token => token.ValueText).Should().NotContain("GameServices");
    }

    [Test]
    public void The_hit_effects_keep_the_order_of_their_calls()
    {
        var tree = Parse("CombatWeaponHitEffectsService.cs");
        var apply = tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "ApplyLandedHitEffects");

        Calls(apply).Should().ContainInOrder(
            "_point.RecordWeaponAttackPoint",
            "_resources.BeginDamageDerivedHealing",
            "_feedback.SendTemporaryHitPointDamageFeedback",
            "_criticalHitEffects.ApplyCriticalHitEffects",
            "_recorder.ExpectWeaponDamage",
            "PublishDamageDealtEvent");
        Calls(tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "CompleteShot"))
            .Should().ContainInOrder(
                "RangedWeaponAttackContext.IsSimulated", "_pairedRangedTraits.RecordOrdinaryHit",
                "_ordinaryAttackTraits.RecordHit", "_twinPistolMastery.RecordOrdinaryHit");
        Calls(tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "PublishDamageDealtEvent"))
            .Should().ContainInOrder("_hitEffects.ApplyDamageDealtEffects", "EventsPlugin.PushEventData", "EventsPlugin.SignalEvent");
        tree.DescendantTokens().Select(token => token.ValueText).Should().NotContain("GameServices");
    }

    [Test]
    public void No_part_reaches_GameServices()
    {
        foreach (var part in Parts)
        {
            Parse(part.Part.Name + ".cs").DescendantTokens().Select(token => token.ValueText)
                .Should().NotContain("GameServices", part.Part.Name);
        }
    }

    [Test]
    public void The_roll_and_target_parts_hold_the_parts_the_container_builds()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var provider = ContainerHost.Create(collection);

        Held(provider.GetRequiredService<ICombatWeaponDamageRollService>(), "_weaponDamageStats")
            .Should().BeSameAs(provider.GetRequiredService<ICombatWeaponDamageStatsService>());
        Held(provider.GetRequiredService<ICombatWeaponDamageRollService>(), "_weaponHitEffects")
            .Should().BeSameAs(provider.GetRequiredService<ICombatWeaponHitEffectsService>());
        Held(provider.GetRequiredService<ICombatWeaponDamageTargetService>(), "_creatureWeaponDamage")
            .Should().BeSameAs(provider.GetRequiredService<ICombatCreatureWeaponDamageService>());
        Held(provider.GetRequiredService<ICombatCreatureWeaponDamageService>(), "_mitigation")
            .Should().BeSameAs(provider.GetRequiredService<ICombatWeaponDamageMitigationService>());
        Held(provider.GetRequiredService<ICombatCreatureWeaponDamageService>(), "_stats")
            .Should().BeSameAs(provider.GetRequiredService<ICombatWeaponDamageStatsService>());
    }

    [Test]
    public void The_four_damage_roll_files_and_the_profile_are_gone_from_Native()
    {
        var native = Path.Combine(FindServerFolder(), "Native");

        foreach (var file in new[] { "DamageRollWeapon.cs", "DamageRollCreature.cs", "DamageRollMitigation.cs", "DamageRollHitEffects.cs", "WeaponDamageProfile.cs" })
            File.Exists(Path.Combine(native, file)).Should().BeFalse(file);
        File.Exists(Path.Combine(FindServerFolder(), "Domain", "Combat", "WeaponDamageProfile.cs")).Should().BeTrue();
    }

    private static object? Held(object part, string field) =>
        part.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(part);

    private static IEnumerable<string> MethodNames(Type type) => type.GetMethods().Select(method => method.Name);

    private static IEnumerable<string> Private(Type type) =>
        type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => method.IsPrivate).Select(method => method.Name);

    private static object? Constant(Type type, string name) =>
        type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetRawConstantValue();

    private static MethodDeclarationSyntax Method(string part, string name) =>
        Parse(part).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == name);

    private static string[] Calls(SyntaxNode node) =>
        node.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString()).ToArray();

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
