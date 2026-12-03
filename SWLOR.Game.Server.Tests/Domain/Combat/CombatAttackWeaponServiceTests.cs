using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The weapon a native attack roll strikes with, moved from <c>Native/RangedWeaponAttackContext</c>,
/// <c>Native/WeaponAttackCycle.GetAttackWeapon</c> and <c>DamageRollMitigation.ResolveDamagePower</c> into
/// <see cref="CombatAttackWeaponService"/>. The hand's weapon and the damage power read the engine's combat round and are shown by
/// the in-engine tests (Power Glove pair, dual wield, Twin Pistol); these cover what a unit run reaches: the part and its
/// singleton, the profile scopes, the roll ids, <c>Clear</c>, the carried counter's reload marker, the order of the calls in the
/// two engine-bound members, the parts that hold the part, and what no longer exists in <c>Native/</c>.
/// </summary>
[TestFixture]
public class CombatAttackWeaponServiceTests
{
    private static CombatAttackWeaponService Build() => new(ScriptedService.Create<IPowerGloveEquipmentService>(new List<string>()));

    private static WeaponShotProfile Gun(uint id, int damage = 22) =>
        new(id, SkillType.TwinPistol, damage, CombatDamageType.Physical, 120, 120, AbilityType.Perception, "captured");

    [Test]
    public void The_part_is_a_singleton_of_each_container_and_takes_the_Power_Glove_service()
    {
        var collection = new ServiceCollection();
        CompositionRoot.RegisterServerServices(collection);
        using var first = ContainerHost.Create(collection);
        using var second = ContainerHost.Create(collection);

        first.GetRequiredService<ICombatAttackWeaponService>().Should().BeOfType<CombatAttackWeaponService>().And
            .BeSameAs(first.GetRequiredService<ICombatAttackWeaponService>());
        first.GetRequiredService<ICombatAttackWeaponService>().Should()
            .NotBeSameAs(second.GetRequiredService<ICombatAttackWeaponService>(), "each build has profiles, rolls and a counter of its own");
        typeof(CombatAttackWeaponService).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(IPowerGloveEquipmentService));
        typeof(CombatAttackWeaponService).IsPublic.Should().BeTrue();
    }

    [Test]
    public void The_interface_offers_the_members_the_map_lists()
    {
        typeof(ICombatAttackWeaponService).GetMethods().Select(method => method.Name).Should().BeEquivalentTo(
            "SelectProfile", "GetProfile", "IsSimulated", "GetWeapon", "BeginRoll", "GetRoll", "Clear", "GetAttackWeapon",
            "ResolveDamagePower");
        typeof(ICombatAttackWeaponService).GetMethod("BeginRoll")!.ReturnType.Should().Be(typeof(WeaponRollShot));
        typeof(WeaponRollShot).IsPublic.Should().BeTrue("a public interface may not take an internal type");
        typeof(WeaponRollShot).Namespace.Should().Be("SWLOR.Game.Server.Domain.Combat");
    }

    [Test]
    public void A_selected_profile_is_the_actor_s_until_its_scope_ends_and_nested_scopes_restore_the_one_before()
    {
        var weapons = Build();
        var main = Gun(11);
        var companion = Gun(12, 14);

        weapons.IsSimulated(1).Should().BeFalse();
        weapons.GetProfile(1).Should().BeNull();
        using (weapons.SelectProfile(1, main))
        {
            weapons.IsSimulated(1).Should().BeTrue();
            weapons.GetProfile(1).Should().BeSameAs(main);
            weapons.IsSimulated(2).Should().BeFalse("a profile belongs to one actor");
            using (weapons.SelectProfile(1, companion))
                weapons.GetProfile(1).Should().BeSameAs(companion);
            weapons.GetProfile(1).Should().BeSameAs(main);
        }

        weapons.IsSimulated(1).Should().BeFalse();
        weapons.GetProfile(1).Should().BeNull();
    }

    [Test]
    public void Without_a_selected_profile_the_native_weapon_is_the_weapon()
    {
        Build().GetWeapon(1, null!).Should().BeNull();
    }

    [Test]
    public void Roll_ids_increase_across_actors_and_a_new_roll_replaces_the_actor_s_current_one()
    {
        var weapons = Build();

        var first = weapons.BeginRoll(7, 11, 100, 0);
        var other = weapons.BeginRoll(8, 11, 100, 0);
        var second = weapons.BeginRoll(7, 12, 100, 0);

        first.Id.Should().Be(1);
        other.Id.Should().Be(2);
        second.Id.Should().Be(3);
        weapons.GetRoll(7, 100, 0).Should().BeSameAs(second);
        weapons.GetRoll(8, 100, 0).Should().BeSameAs(other);
        (second.Weapon, second.Target, second.AttackIndex).Should().Be((12u, 100u, 0));
        (second.Ordinary, second.Completed, second.Damage).Should().Be((false, false, 0));
    }

    [Test]
    public void A_roll_is_found_only_for_its_actor_target_and_attack_index()
    {
        var weapons = Build();
        weapons.BeginRoll(7, 11, 100, 2);

        weapons.GetRoll(7, 100, 2).Should().NotBeNull();
        weapons.GetRoll(7, 101, 2).Should().BeNull();
        weapons.GetRoll(7, 100, 1).Should().BeNull();
        weapons.GetRoll(8, 100, 2).Should().BeNull();
    }

    [Test]
    public void Clear_forgets_the_actor_s_profile_and_roll_and_leaves_the_others()
    {
        var weapons = Build();
        weapons.SelectProfile(7, Gun(11));
        weapons.SelectProfile(8, Gun(12));
        weapons.BeginRoll(7, 11, 100, 0);
        weapons.BeginRoll(8, 12, 100, 0);

        weapons.Clear(7);

        weapons.IsSimulated(7).Should().BeFalse();
        weapons.GetRoll(7, 100, 0).Should().BeNull();
        weapons.IsSimulated(8).Should().BeTrue();
        weapons.GetRoll(8, 100, 0).Should().NotBeNull();
    }

    [Test]
    public void A_scope_disposed_after_a_clear_leaves_the_actor_without_a_profile()
    {
        var weapons = Build();
        var scope = weapons.SelectProfile(7, Gun(11));

        weapons.Clear(7);
        scope.Dispose();

        weapons.IsSimulated(7).Should().BeFalse();
    }

    [Test]
    public void Each_part_counts_its_own_rolls_from_one()
    {
        var first = Build();
        var second = Build();

        first.BeginRoll(1, 11, 100, 0);
        first.BeginRoll(1, 11, 100, 0);

        second.BeginRoll(1, 11, 100, 0).Id.Should().Be(1, "a new build's counter starts again unless a reload carries it");
    }

    [Test]
    public void The_roll_counter_is_the_one_carried_field_under_its_old_key_and_the_tables_are_runtime_state()
    {
        var fields = typeof(CombatAttackWeaponService).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Where(field => field.GetCustomAttribute<ReloadStateAttribute>() != null).ToArray();

        fields.Should().ContainSingle().Which.Name.Should().Be("_nextRoll");
        var counter = fields.Single();
        counter.GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Carried);
        counter.FieldType.Should().Be(typeof(long));
        counter.GetCustomAttributes<ReloadCarriedFromAttribute>(false).Should().ContainSingle().Which
            .Should().Match<ReloadCarriedFromAttribute>(from =>
                from.FormerOwner == "SWLOR.Game.Server.Native.RangedWeaponAttackContext" && from.FormerField == "_nextRoll");
        typeof(CombatAttackWeaponService).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(field => !field.IsLiteral).Should().BeEmpty("the part keeps no static state");
    }

    [Test]
    public void The_roll_id_is_set_first_in_the_initializer_of_BeginRoll_and_is_init_only()
    {
        var tree = Parse("CombatAttackWeaponService.cs");
        var begin = Method(tree, "BeginRoll");
        var initializer = begin.DescendantNodes().OfType<InitializerExpressionSyntax>().Single();

        initializer.Expressions.First().ToString().Should().Be("Id = Interlocked.Increment(ref _nextRoll)");
        initializer.Expressions.Should().HaveCount(4);
        typeof(WeaponRollShot).GetProperty("Id")!.SetMethod!.ReturnParameter.GetRequiredCustomModifiers()
            .Should().Contain(typeof(System.Runtime.CompilerServices.IsExternalInit));
        Parse("WeaponRollShot.cs").DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Should().BeEmpty("the type no longer takes an id itself");
    }

    [Test]
    public void The_attack_weapon_of_a_hand_swaps_in_the_owned_glove_only_for_a_Power_Glove_pair_s_off_hand()
    {
        var tree = Parse("CombatAttackWeaponService.cs");
        var method = Method(tree, "GetAttackWeapon");

        Calls(method).Should().Equal(
            "round.GetCurrentAttackWeapon", "round.GetWeaponAttackType", "_powerGloveEquipment.IsActivePair",
            "creature.m_pInventory.GetItemInSlot");
        method.Body!.Statements.OfType<IfStatementSyntax>().Single().Condition.ToString()
            .Should().Be("hand != OffHandAttackType || !_powerGloveEquipment.IsActivePair(creature.m_idSelf)");
        Constant("OffHandAttackType").Should().Be(2);
    }

    [Test]
    public void The_damage_power_uses_the_owned_glove_s_main_hand_scope_for_a_pair_s_off_hand_and_restores_the_attack_hand()
    {
        var tree = Parse("CombatAttackWeaponService.cs");
        var method = Method(tree, "ResolveDamagePower");

        Calls(method).Should().Equal(
            "attacker.m_pcCombatRound.GetAttack", "_powerGloveEquipment.IsActivePair", "attacker.CalculateDamagePower",
            "IsSimulated", "attacker.CalculateDamagePower", "attacker.CalculateDamagePower");
        method.DescendantNodes().OfType<TryStatementSyntax>().Select(statement => statement.Finally!.Block.ToString())
            .Should().AllBeEquivalentTo("{ attack.m_nWeaponAttackType = attackTypeBeforePower; }");
        method.DescendantNodes().OfType<AssignmentExpressionSyntax>().Select(assignment => assignment.ToString()).Should().Equal(
            "attack.m_nWeaponAttackType = 1", "attack.m_nWeaponAttackType = attackTypeBeforePower",
            "attack.m_nWeaponAttackType = 2", "attack.m_nWeaponAttackType = attackTypeBeforePower");
    }

    [Test]
    public void No_member_reaches_GameServices_and_the_services_come_through_the_constructor()
    {
        Parse("CombatAttackWeaponService.cs").DescendantTokens().Select(token => token.ValueText).Should().NotContain("GameServices");
        Parse("ICombatAttackWeaponService.cs").DescendantTokens().Select(token => token.ValueText).Should().NotContain("GameServices");
    }

    [Test]
    public void The_parts_that_read_the_weapon_take_the_part_and_the_mitigation_part_no_longer_takes_the_Power_Glove_service()
    {
        var readers = new[]
        {
            typeof(CombatAttackAccuracyService), typeof(CombatAttackReadyService), typeof(CombatAttackRollService),
            typeof(CombatAttackSettlementService), typeof(CombatCreatureAttackRollService), typeof(CombatCreatureWeaponDamageService),
            typeof(CombatPairedRangedShotService), typeof(CombatWeaponDamageRollService), typeof(CombatWeaponDamageTargetService),
            typeof(CombatWeaponHitEffectsService), typeof(CombatWeaponDamageMitigationService)
        };

        foreach (var reader in readers)
            reader.GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType)
                .Should().Contain(typeof(ICombatAttackWeaponService), reader.Name);
        typeof(CombatWeaponDamageMitigationService).GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType)
            .Should().NotContain(typeof(IPowerGloveEquipmentService));
    }

    [Test]
    public void The_two_native_files_are_gone_and_no_game_file_names_the_old_types()
    {
        File.Exists(Path.Combine(ServerFolder(), "Native", "RangedWeaponAttackContext.cs")).Should().BeFalse();
        File.Exists(Path.Combine(ServerFolder(), "Native", "WeaponAttackCycle.cs")).Should().BeFalse();
        Directory.EnumerateFiles(ServerFolder(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => Regex.IsMatch(File.ReadAllText(path),
                @"(RangedWeaponAttackContext\.(SelectProfile|GetProfile|IsSimulated|GetWeapon|BeginRoll|GetRoll|Clear)|WeaponAttackCycle\.GetAttackWeapon)\("))
            .Should().BeEmpty();
    }

    private static int Constant(string name) =>
        (int)typeof(CombatAttackWeaponService).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!;

    private static string[] Calls(SyntaxNode node) =>
        node.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString()).ToArray();

    private static MethodDeclarationSyntax Method(SyntaxNode tree, string name) =>
        tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == name);

    private static SyntaxNode Parse(string file) => CSharpSyntaxTree.ParseText(
        File.ReadAllText(Path.Combine(ServerFolder(), "Domain", "Combat", file))).GetRoot();

    private static string ServerFolder()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "SWLOR.Game.Server", "NativeSinks")))
            folder = folder.Parent;
        return Path.Combine(folder!.FullName, "SWLOR.Game.Server");
    }
}
