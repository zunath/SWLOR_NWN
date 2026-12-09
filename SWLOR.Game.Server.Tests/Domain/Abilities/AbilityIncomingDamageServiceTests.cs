using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The late damage stages both ability damage formulas share, and the unscaled damage formula: the order of the stages, what
/// each formula hands them, and that the one shared method is the block each formula used to hold.
/// </summary>
[TestFixture]
public class AbilityIncomingDamageServiceTests : AbilityServiceTestBase
{
    // The block the player formula and the NPC formula each held after their damage-dealt stage, word for word the same in
    // both, before the two became one method.
    private const string FormerLateStageBlock = """
        calculatedDamage = _magnitude.ApplyCombatReadinessToActivatedAbilityMagnitude(activator, calculatedDamage);
        if (_impactState.GetWeaponImpactProfile(activator) is { VolleyCount: > 1 } partition)
            calculatedDamage = WeaponImpactDamagePartition.Partition(calculatedDamage, partition.VolleyIndex, partition.VolleyCount);
        // Saber Ward / Aegis Eternal: re-type a share of an incoming physical hit into a real Force
        // instance (mitigated by Force resistance, shown as Force) before physical resistance.
        ApplyIncomingPhysicalToForceConversion(activator, target, damageType, ref calculatedDamage, targetStatusDamageAdjustment);
        // Conversion must split first so each portion receives only its own typed Leadership channel.
        calculatedDamage = ApplyTypedLeadershipDamageTakenModifier(target, calculatedDamage, damageType);
        calculatedDamage = _resistance.ApplyResistanceToDamage(target, damageType, calculatedDamage);
        calculatedDamage = ApplyDamageTakenModifiers(
            target,
            calculatedDamage,
            activator,
            damageType,
            targetStatusDamagePercentAdjustment: targetStatusDamageAdjustment,
            typedLeadershipReductionAlreadyApplied: true);
        """;

    private static readonly string[] LateStages = { "ForceConversion", "TypedLeadership", "Resistance", "TakenModifiers" };

    [Test]
    public void The_late_stages_apply_readiness_then_conversion_typed_leadership_resistance_and_damage_taken()
    {
        Bench.CombatReadiness = 50;
        Bench.IncomingDamageTakenPercent = 50;
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        Bench.Log.Clear();

        var damage = IncomingDamage.ApplyIncomingDamageStages(Caster, Target, CombatDamageType.Physical, 10, -15);

        damage.Should().Be(7, "Combat Readiness raises 10 to 15 and the bench's damage taken halves it");
        LogOf(LateStages).Should().Equal(
            "ForceConversion:15",
            "TypedLeadership:15",
            $"Resistance:{Target}:{CombatDamageType.Physical}:15",
            "TakenModifiers:15:True");
    }

    [Test]
    public void Without_a_tracked_impact_the_late_stages_add_no_combat_readiness()
    {
        Bench.CombatReadiness = 50;

        IncomingDamage.ApplyIncomingDamageStages(Caster, Target, CombatDamageType.Force, 10, 0).Should().Be(10);
        LogOf(LateStages).Should().Equal(
            "ForceConversion:10",
            "TypedLeadership:10",
            $"Resistance:{Target}:{CombatDamageType.Force}:10",
            "TakenModifiers:10:True");
    }

    [Test]
    public void The_late_stage_method_is_the_block_both_formulas_held_word_for_word()
    {
        // The file as written: the combined ability source drops the receiver of a call on a part, and the block kept its receivers.
        var path = AbilitySource.Paths().Single(file => file.EndsWith("AbilityIncomingDamageService.cs", StringComparison.Ordinal));
        var method = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(node => node.Identifier.ValueText == "ApplyIncomingDamageStages");
        var statements = method.Body!.Statements;
        statements.Last().ToString().Should().Be("return calculatedDamage;");

        // The part's own fields keep the names the formulas used (_magnitude, _resistance), so the tokens match as written; the
        // weapon impact profile is read from the impact store the part holds (_impactState), where its table moved.
        var moved = statements.Take(statements.Count - 1).SelectMany(statement => statement.DescendantTokens()).Select(token => token.Text);
        var former = SyntaxFactory.ParseStatement("{" + FormerLateStageBlock + "}").DescendantTokens()
            .Select(token => token.Text).Skip(1).SkipLast(1);
        moved.Should().Equal(former);
    }

    [Test]
    public void The_player_formula_hands_the_late_stages_its_damage_once_and_returns_what_they_give()
    {
        Bench.WeaponDamage = 7;
        Bench.IncomingDamageTakenPercent = 50;
        var ability = Hostile();
        ability.MeleeTechnique = null!;
        Lifecycle.BeginAbilityImpact(Caster, ability);
        Bench.Log.Clear();

        var dealt = Service.ApplyCombatImpact(Caster, Target, Bench.Nowhere(), SkillType.Force, 10, 0, null!, false);

        AssertTheFormulaRanTheLateStagesOnce(dealt);
    }

    [Test]
    public void The_npc_formula_hands_the_late_stages_its_damage_once_and_returns_what_they_give()
    {
        Bench.NpcStats = new NPCStats { Level = 40, Attack = 8 };
        Bench.NpcStats.Skills[SkillType.Force] = 20;
        Bench.IncomingDamageTakenPercent = 50;
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        Bench.Log.Clear();

        var dealt = Service.ApplyCombatImpact(Caster, Target, Bench.Nowhere(), SkillType.Force, 10, 0, null!, false,
            useNPCStatScaling: true);

        AssertTheFormulaRanTheLateStagesOnce(dealt);
    }

    [Test]
    public void The_unscaled_formula_adds_the_captured_bonus_to_the_base_and_runs_the_same_late_stages()
    {
        Bench.NextAbilityDamageBonus = 4;
        Bench.CombatReadiness = 50;
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        Lifecycle.PrepareCombatImpactDamageBonuses(Caster, 10);
        Bench.Log.Clear();

        var damage = IncomingDamage.CalculateUnscaledCombatImpactDamage(Caster, Target, SkillType.Force, 10, CombatDamageType.Physical, 20, 5);

        damage.Should().Be(21, "base 10 and the captured 4, raised by half for Combat Readiness");
        Bench.Log.Should().Equal(
            "DealtModifiers:14:20:5",
            "ForceConversion:21",
            "TypedLeadership:21",
            $"Resistance:{Target}:{CombatDamageType.Physical}:21",
            "TakenModifiers:21:True");
    }

    [Test]
    public void The_unscaled_formula_deals_nothing_without_base_or_captured_damage()
    {
        Lifecycle.BeginAbilityImpact(Caster, Hostile());
        Bench.Log.Clear();

        IncomingDamage.CalculateUnscaledCombatImpactDamage(Caster, Target, SkillType.Force, 0, CombatDamageType.Physical).Should().Be(0);
        IncomingDamage.CalculateUnscaledCombatImpactDamage(Other, Target, SkillType.Force, 0, CombatDamageType.Physical).Should().Be(0,
            "a creature with no tracked impact has no captured bonus");
        Bench.Log.Should().BeEmpty();
    }

    // The formula's late stages ran once, on the damage its dealt-modifier stage gave, and gave what the shared method gives for
    // that damage.
    private void AssertTheFormulaRanTheLateStagesOnce(int dealt)
    {
        var formulaStages = LogOf(LateStages);
        LogOf("TakenModifiers").Should().ContainSingle();
        var dealtModifiers = LogOf("DealtModifiers").Should().ContainSingle().Subject;
        var handed = int.Parse(dealtModifiers.Split(':')[1]);
        Bench.Log.Clear();

        IncomingDamage.ApplyIncomingDamageStages(Caster, Target, CombatDamageType.Physical, handed, 0).Should().Be(dealt);
        LogOf(LateStages).Should().Equal(formulaStages);
    }
}
