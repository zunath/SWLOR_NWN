using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.VisualBasic.FileIO;
using NUnit.Framework;
using System.Reflection;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class StanceStatusEffectTests
{
    private const uint Player = 0x01000001;

    [SetUp]
    public void SetUp()
    {
        StatusEffect.CacheData();
        ResetStatusEffects();
        ClearMimicryTraitCaches();
    }

    [TearDown]
    public void TearDown()
    {
        ResetStatusEffects();
    }

    [Test]
    public void TankStanceStatRemovalPreservesOtherBonuses()
    {
        AddActiveEffect(Player, new DefensiveStanceStatusEffect());
        AddActiveEffect(Player, new PerfectAegisStatusEffect());
        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.DamageEnmityPercentAdjustment).Should().Be(100);
        Enmity.ClampEnmityPercentAdjustment(Stat.GetStatAdjustmentExcludingTemporaryModifiers(
            Player, StatType.EnmityPercentAdjustment)).Should().Be(50);
        var tracker = StatusEffect.GetCreatureStatusEffects(Player);
        tracker.Remove(tracker.GetAllEffects().Single(effect => effect is DefensiveStanceStatusEffect));
        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.DamageEnmityPercentAdjustment).Should().Be(0);
        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.EnmityPercentAdjustment).Should().Be(25);
    }

    [Test]
    public void StanceStatusEffects_UseExclusiveStanceSourceType()
    {
        var stanceTypes = typeof(BerserkerStanceStatusEffect).Assembly
            .GetTypes()
            .Where(type =>
                type.Namespace == typeof(BerserkerStanceStatusEffect).Namespace &&
                type.Name.EndsWith("StanceStatusEffect") &&
                !type.IsAbstract)
            .ToList();

        stanceTypes.Should().NotBeEmpty();

        foreach (var stanceType in stanceTypes)
        {
            var statusEffect = (IStatusEffect)Activator.CreateInstance(stanceType)!;
            statusEffect.SourceType.Should().Be(
                StatusEffectSourceType.Stance,
                $"{stanceType.Name} should deactivate other active stances when applied");
        }
    }

    [TestCase(typeof(BlazingSpikesStatusEffect), typeof(CycloneStanceStatusEffect))]
    [TestCase(typeof(CycloneStanceStatusEffect), typeof(BlazingSpikesStatusEffect))]
    public void BlazingSpikesAndCycloneStance_CoexistInEitherActivationOrder(Type firstType, Type secondType)
    {
        AddActiveEffect(Player, (IStatusEffect)Activator.CreateInstance(firstType)!);

        StatusEffect.RemoveOtherStanceStatuses(Player, secondType, removeNativeEffect: false);
        AddActiveEffect(Player, (IStatusEffect)Activator.CreateInstance(secondType)!);

        StatusEffect.GetCreatureStatusEffects(Player).GetAllEffects().Select(effect => effect.GetType())
            .Should().BeEquivalentTo(new[] { firstType, secondType });

        StatusEffect.RemoveStatusEffect(Player, typeof(BlazingSpikesStatusEffect), sendsWornOffMessage: false, removeNativeEffect: false);

        StatusEffect.GetCreatureStatusEffects(Player).GetAllEffects().Should().ContainSingle()
            .Which.Should().BeOfType<CycloneStanceStatusEffect>("deactivating Blazing Spikes must preserve the stance");
    }

    [Test]
    public void SwitchingStances_ReturnsTheStanceThatEnded()
    {
        AddActiveEffect(Player, new BlazingSpikesStatusEffect());
        AddActiveEffect(Player, new TestStanceAStatusEffect());

        var removed = StatusEffect.RemoveOtherStanceStatuses(Player, typeof(TestStanceBStatusEffect), removeNativeEffect: false);

        removed.Should().Equal(typeof(TestStanceAStatusEffect));
    }

    [Test]
    public void ActivatingAStanceWithNoOtherStanceActive_ReturnsNothing()
    {
        AddActiveEffect(Player, new BlazingSpikesStatusEffect());

        StatusEffect.RemoveOtherStanceStatuses(Player, typeof(TestStanceBStatusEffect), removeNativeEffect: false)
            .Should().BeEmpty();
        StatusEffect.RemoveOtherStanceStatuses(Player, typeof(BlazingSpikesStatusEffect), removeNativeEffect: false)
            .Should().BeEmpty("a non-stance effect never replaces a stance");
    }

    [Test]
    public void SwitchingStances_PreservesBlazingSpikes()
    {
        AddActiveEffect(Player, new BlazingSpikesStatusEffect());
        AddActiveEffect(Player, new TestStanceAStatusEffect());

        StatusEffect.RemoveOtherStanceStatuses(Player, typeof(TestStanceBStatusEffect), removeNativeEffect: false);
        AddActiveEffect(Player, new TestStanceBStatusEffect());

        StatusEffect.GetCreatureStatusEffects(Player).GetAllEffects().Select(effect => effect.GetType())
            .Should().BeEquivalentTo(new[] { typeof(BlazingSpikesStatusEffect), typeof(TestStanceBStatusEffect) });
    }

    [Test]
    public void WardenAura_PreservesTheStancesOriginForUnequipCleanup()
    {
        var root = FindRepositoryRoot();
        var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(
            root.FullName, "SWLOR.Game.Server", "Feature", "StatusEffectDefinition", "WardenWallStanceStatusEffect.cs"))).GetRoot();
        var aura = syntax.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Single(node => node.Type.ToString() == nameof(WardenWallStanceAuraStatusEffect));
        aura.Initializer.Should().NotBeNull();
        aura.Initializer!.Expressions.OfType<AssignmentExpressionSyntax>().Should()
            .ContainSingle(node => node.Left.ToString() == "OriginatingAbility" && node.Right.ToString() == "OriginatingAbility",
                "the periodic aura must remain owned by its stance when no ability impact is active");
    }

    [Test]
    public void WardenAura_AnnouncesOnlyTheFirstApplicationToEachAlly()
    {
        new WardenWallStanceAuraStatusEffect().SendsApplicationMessage.Should().BeTrue();
        new WardenWallStanceAuraStatusEffect { AnnouncesApplication = false }.SendsApplicationMessage.Should().BeFalse();

        var root = FindRepositoryRoot();
        var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(
            root.FullName, "SWLOR.Game.Server", "Feature", "StatusEffectDefinition", "WardenWallStanceStatusEffect.cs"))).GetRoot();
        var aura = syntax.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Single(node => node.Type.ToString() == nameof(WardenWallStanceAuraStatusEffect));
        aura.Initializer!.Expressions.OfType<AssignmentExpressionSyntax>().Should()
            .ContainSingle(node => node.Left.ToString() == nameof(WardenWallStanceAuraStatusEffect.AnnouncesApplication) &&
                                   node.Right.ToString() == "!StatusEffect.HasStatusEffect(ally, typeof(WardenWallStanceAuraStatusEffect), creature)",
                "the periodic refresh must not re-broadcast the aura to allies who already have it");
    }

    [Test]
    public void ProtectiveAuras_DoNotMultiplyTheWearersPersonalDefense()
    {
        var stance = new WardenWallStanceStatusEffect();
        stance.ApplyEffect(Player, Player, -1);
        AddActiveEffect(Player, stance);
        var firstAura = new WardenWallStanceAuraStatusEffect();
        var secondAura = new WardenWallStanceAuraStatusEffect();
        firstAura.StackingType.Should().Be(StatusEffectStackType.StackFromMultipleSources,
            "each Warden owns its protection independently while the stat takes the strongest bonus");
        AddActiveEffect(Player, firstAura);
        AddActiveEffect(Player, secondAura);
        firstAura.ReassignSource(Player + 1);
        secondAura.ReassignSource(Player + 2);

        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.PhysicalAndForceDefenseAuraPercentAdjustment)
            .Should().Be(10, "the personal wall and any number of allied walls are the same protective aura");

        var tracker = StatusEffect.GetCreatureStatusEffects(Player);
        tracker.Remove(stance);
        tracker.StatGroup.Stats[StatType.PhysicalAndForceDefenseAuraPercentAdjustment].Should().Be(10,
            "leaving the personal stance must retain an ally's active aura");
        tracker.Remove(firstAura);
        tracker.StatGroup.Stats[StatType.PhysicalAndForceDefenseAuraPercentAdjustment].Should().Be(10,
            "one Warden leaving must retain the other Warden's protection without waiting for another pulse");
        foreach (var effect in tracker.GetAllEffects().ToArray())
            tracker.Remove(effect);
        tracker.StatGroup.Stats[StatType.PhysicalAndForceDefenseAuraPercentAdjustment].Should().Be(0);
    }

    [Test]
    public void SpotterStance_AggregatesCombatStatAdjustments()
    {
        AddActiveEffect(Player, new SpotterStanceStatusEffect());

        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.AccuracyPercentAdjustment)
            .Should()
            .Be(15);
        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.RangedEvasionPercentAdjustment)
            .Should()
            .Be(15);
        Stat.GetStatAdjustmentExcludingTemporaryModifiers(Player, StatType.AttackDelayReductionPercent)
            .Should()
            .Be(-10);
    }

    [Test]
    public void BibleStanceToggleStatusEffects_UseExclusiveStanceSourceType()
    {
        var failures = new List<string>();

        foreach (var (description, statusEffectType) in GetBibleStanceStatusEffects())
        {
            var statusEffect = (IStatusEffect)Activator.CreateInstance(statusEffectType)!;
            if (statusEffect.SourceType != StatusEffectSourceType.Stance)
            {
                failures.Add(
                    $"{description}: {statusEffectType.Name} should use {StatusEffectSourceType.Stance} but uses {statusEffect.SourceType}.");
            }
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }

    [Test]
    public void BibleStanceLimitedToggles_RemovePreviousStanceBeforeApplying()
    {
        var failures = new List<string>();

        foreach (var (description, statusEffectType) in GetBibleStanceStatusEffects())
        {
            ResetStatusEffects();
            AddActiveEffect(Player, new TestStanceAStatusEffect());

            StatusEffect.RemoveOtherStanceStatuses(
                Player,
                statusEffectType,
                removeNativeEffect: false);

            var remainingEffects = StatusEffect.GetCreatureStatusEffects(Player).GetAllEffects();
            if (remainingEffects.Count != 0)
            {
                failures.Add(
                    $"{description}: activating {statusEffectType.Name} left {remainingEffects.Count} previous stance status effect(s) active.");
            }
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }

    [Test]
    public void ActivatingActiveStanceAgain_RemovesTheStance()
    {
        AddActiveEffect(Player, new TestStanceAStatusEffect());

        StatusEffect.RemoveStatusEffect(
            Player,
            typeof(TestStanceAStatusEffect),
            sendsWornOffMessage: false,
            removeNativeEffect: false);

        StatusEffect.GetCreatureStatusEffects(Player).GetAllEffects().Should().BeEmpty();
    }

    [Test]
    public void ActivatingDifferentStance_RemovesPreviousStanceBeforeApplyingNewOne()
    {
        AddActiveEffect(Player, new TestStanceAStatusEffect());

        StatusEffect.RemoveOtherStanceStatuses(
            Player,
            typeof(TestStanceBStatusEffect),
            removeNativeEffect: false);
        AddActiveEffect(Player, new TestStanceBStatusEffect());

        StatusEffect.GetCreatureStatusEffects(Player)
            .GetAllEffects()
            .Should()
            .ContainSingle()
            .Which
            .Should()
            .BeOfType<TestStanceBStatusEffect>();
    }

    // Attack % and Force Attack % are separate stats: Attack % never reaches Force attacks and
    // Force Attack % never reaches weapon attacks.
    [TestCase(typeof(DefensiveStanceStatusEffect), -20, -20)]
    [TestCase(typeof(BastionStanceStatusEffect), -20, -20)]
    [TestCase(typeof(ConduitStanceStatusEffect), -10, -10)]
    [TestCase(typeof(ImmovableStanceStatusEffect), -15, -15)]
    [TestCase(typeof(ImpenetrableGuardStatusEffect), -20, -20)]
    [TestCase(typeof(CalmingStanceStatusEffect), -40, -40)]
    [TestCase(typeof(BerserkerStanceStatusEffect), 25, 0)]
    [TestCase(typeof(IronWallStanceStatusEffect), -25, 0)]
    [TestCase(typeof(ImbuementStanceStatusEffect), 0, 10)]
    [TestCase(typeof(ForceSuppressionStatusEffect), -10, -25)]
    public void AttackAndForceAttackPercent_AreSeparateStats(
        Type statusEffectType,
        int expectedAttackPercent,
        int expectedForceAttackPercent)
    {
        AddActiveEffect(Player, (IStatusEffect)Activator.CreateInstance(statusEffectType)!);

        Stat.GetAttackPercentAdjustment(Player, SkillType.Vibroblade).Should().Be(expectedAttackPercent);
        Stat.GetAttackPercentAdjustment(Player, SkillType.Force).Should().Be(expectedForceAttackPercent);
    }

    private static void AddActiveEffect(uint creature, IStatusEffect statusEffect)
    {
        statusEffect.ApplyEffect(creature, creature, -1);
        var tracker = GetOrCreateCreatureEffects(creature);
        tracker.Add(statusEffect);
    }

    private static CreatureStatusEffect GetOrCreateCreatureEffects(uint creature)
    {
        var effects = CreatureEffects();
        if (!effects.TryGetValue(creature, out var tracker))
        {
            tracker = new CreatureStatusEffect();
            effects[creature] = tracker;
        }

        return tracker;
    }

    private static void ResetStatusEffects()
    {
        CreatureEffects().Remove(Player);
    }

    private static IReadOnlyList<BibleStanceStatusEffect> GetBibleStanceStatusEffects()
    {
        var root = FindRepositoryRoot();
        var rows = ReadBibleStanceRows(root / "SWLOR.Game.Server" / "Readmes" / "CombatUpgradeBiblePerkManifest.csv");
        var abilities = BuildAbilities();
        var result = new List<BibleStanceStatusEffect>();
        var failures = new List<string>();

        foreach (var row in rows)
        {
            // A Bible "Stance" row maps to the toggle ability that cleans its stance status on refund.
            // Mimicry stances deliberately share their display name with the NPC ability they mimic, so
            // match on the toggle (exactly one refund-cleaned status effect) rather than the name alone.
            // A space style stance shares its name with its ground source (Ordnance Stance), so the row's tab
            // also decides whether the ability is the space one.
            var isSpaceRow = row.Tab == "Piloting";
            var matches = abilities
                .Where(ability => ability.Name == row.PerkName &&
                                  ability.StatusEffectTypesRemovedOnPerkRefund.Count == 1 &&
                                  ability.CanBeUsedInSpace == isSpaceRow)
                .ToArray();

            if (matches.Length != 1)
            {
                failures.Add($"{row.Description}: expected one toggle ability named '{row.PerkName}' but found {matches.Length}.");
                continue;
            }

            var statusEffectTypes = matches[0].StatusEffectTypesRemovedOnPerkRefund;
            if (statusEffectTypes.Count != 1)
            {
                failures.Add($"{row.Description}: expected one refund-cleaned status effect but found {statusEffectTypes.Count}.");
                continue;
            }

            result.Add(new BibleStanceStatusEffect(row.Description, statusEffectTypes[0]));
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
        result.Should().NotBeEmpty();
        return result;
    }

    private static IReadOnlyList<AbilityDetail> BuildAbilities()
    {
        var result = new List<AbilityDetail>();
        var definitionTypes = typeof(IAbilityListDefinition).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAbilityListDefinition).IsAssignableFrom(type))
            .OrderBy(type => type.FullName)
            .ToArray();

        foreach (var definitionType in definitionTypes)
        {
            var definition = (IAbilityListDefinition)Activator.CreateInstance(definitionType)!;
            result.AddRange(definition.BuildAbilities().Values);
        }

        return result;
    }

    private static IReadOnlyList<BibleStanceRow> ReadBibleStanceRows(PathInfo path)
    {
        using var parser = new TextFieldParser(path.FullName);
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.ReadFields();

        var rows = new List<BibleStanceRow>();
        while (!parser.EndOfData)
        {
            var cells = parser.ReadFields();
            if (cells == null || cells.Length < 18)
                continue;

            if (!cells[7].Equals("Stance", StringComparison.OrdinalIgnoreCase) ||
                !IsImplementedStatus(cells[17]))
            {
                continue;
            }

            rows.Add(new BibleStanceRow(cells[0], cells[1], cells[2], cells[4]));
        }

        return rows;
    }

    private static bool IsImplementedStatus(string devStatus)
    {
        return devStatus.Equals("Implemented", StringComparison.OrdinalIgnoreCase) ||
               devStatus.Equals("Design Added", StringComparison.OrdinalIgnoreCase);
    }

    private static PathInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            var candidate = directory.FullName;
            if (File.Exists(Path.Combine(candidate, "SWLOR.Game.Server.sln")) &&
                File.Exists(Path.Combine(candidate, "SWLOR.Game.Server", "Readmes", "CombatUpgradeBiblePerkManifest.csv")))
            {
                return new PathInfo(candidate);
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }

    // Mimicry.CacheData(), run by earlier fixtures such as AbilityDescriptionTests, fills static trait caches that make
    // Stat lookups call NWScript's GetIsPC, which throws without the engine.
    private static void ClearMimicryTraitCaches()
    {
        foreach (var fieldName in new[] { "_traitStatsByStat", "_traitResistancesByResistance" })
        {
            var cache = typeof(Mimicry)
                .GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static)!
                .GetValue(null)!;
            cache.GetType().GetMethod("Clear")!.Invoke(cache, null);
        }
    }

    private static Dictionary<uint, CreatureStatusEffect> CreatureEffects()
    {
        return (Dictionary<uint, CreatureStatusEffect>)typeof(StatusEffect)
            .GetField("_creatureEffects", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
    }

    private sealed record PathInfo(string FullName)
    {
        public static PathInfo operator /(PathInfo path, string child)
        {
            return new PathInfo(Path.Combine(path.FullName, child));
        }
    }

    private sealed record BibleStanceRow(string Tab, string Row, string Style, string PerkName)
    {
        public string Description => $"{Tab}/{Style}/{Row} {PerkName}";
    }

    private sealed record BibleStanceStatusEffect(string Description, Type StatusEffectType);

    public sealed class TestStanceAStatusEffect : StatusEffectBase
    {
        public override string Name => "Test Stance A";
        public override EffectIconType Icon => EffectIconType.Invalid;
        public override StatusEffectSourceType SourceType => StatusEffectSourceType.Stance;
    }

    public sealed class TestStanceBStatusEffect : StatusEffectBase
    {
        public override string Name => "Test Stance B";
        public override EffectIconType Icon => EffectIconType.Invalid;
        public override StatusEffectSourceType SourceType => StatusEffectSourceType.Stance;
    }
}
