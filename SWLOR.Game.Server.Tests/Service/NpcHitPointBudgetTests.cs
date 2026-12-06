#nullable enable

using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the real NPC HP code (spawn, gear changes, legacy repair and the engine alignment) against a modeled creature:
/// native maximum = base HP (at least 1) + Vitality modifier per level, so the floor is 1 + modifier x levels.
/// The production warnings "Unable to align NPC HP budget" came from gear HP kept as a running total on the skin.
/// </summary>
public class NpcHitPointBudgetTests
{
    // vnpcjedicons3: 15 levels, Constitution 34 (+12), UTC HitPoints 320, so 500 HP and a 181 HP floor.
    private const int Levels = 15;
    private const int VitalityModifier = 12;
    private const int BlueprintBaseHP = 320;
    private const int BlueprintMaxHP = BlueprintBaseHP + VitalityModifier * Levels;
    private const int Floor = 1 + VitalityModifier * Levels;
    private const int Chest = (int)InventorySlot.Chest;
    private const int Ring = (int)InventorySlot.LeftRing;

    private Type _harness = null!;

    [OneTimeSetUp]
    public void CompileProductionCodeWithModeledCreature()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        root.Should().NotBeNull();
        // The stat methods come from the stat instance classes (read through StatHarnessSource, which spells each injected
        // service as the static stand-in the harness declares); the equipment methods from the two equipment files.
        var statMethods = new[]
        {
            "LoadNPCStats", "GetNPCBaseMaxHP", "RefreshNPCMaxHitPoints", "RestoreLegacyNPCHPBudget",
            "GetNPCSkinHPBudget", "GetEquippedHPBonus", "SetNPCMaxHitPoints", "IsNPCHitPointHolder"
        };
        var methods = StatHarnessSource.Methods(node => statMethods.Contains(node.Identifier.ValueText) &&
                                                        !(node.Identifier.ValueText == "LoadNPCStats" && node.ParameterList.Parameters.Count == 0))
            .Concat(Methods(root!.FullName, Path.Combine("Feature", "EquipmentStats.cs"),
                "RefreshMaxHPAfterEquipmentChange", "HasHPBonus", "MarkDisplacedHPBonus"))
            .Concat(Methods(root.FullName, Path.Combine("Feature", "EquipmentStatActions", "EquipmentVitalStatActions.cs"),
                "ApplyHPBonus"));
        var source = $$"""
            using System;
            using System.Collections.Generic;
            using SWLOR.Game.Server.Core;
            using SWLOR.Game.Server.Domain.Foundation;
            using SWLOR.NWN.API.NWScript.Enum;
            using SWLOR.NWN.API.NWScript.Enum.Item;
            using Stat = NpcHarness;
            using CreatureStat = NpcHarness;

            public static class NpcHarness
            {
                private const int NumberOfInventorySlots = 18;
                private const int MaximumNPCHitPoints = 30000;
                private const int MaximumNPCHitPointAlignmentPasses = 4;
                public const string NPCBaseMaxHitPointsVariable = "NPC_BASE_MAX_HP";
                private const string DisplacedHPBonusVariable = "EQUIPMENT_DISPLACED_HP_BONUS";
                private const uint OBJECT_SELF = 1;
                private const uint Skin = 100;
                public readonly record struct ItemProperty(uint Item, int Index);
                public sealed class Player { }
                private sealed record Property(ItemPropertyType Type, int SubType, int Amount);

                private static readonly uint[] Slots = new uint[NumberOfInventorySlots];
                private static readonly Dictionary<uint, List<Property>> Properties = new();
                private static readonly Dictionary<uint, int> Iteration = new();
                private static readonly Dictionary<string, int> Locals = new();
                public static readonly List<string> Warnings = new();
                private static int NativeBase;
                private static int CurrentHP;
                private static bool IsPossessed;
                private static bool IsDroidCreature;

                public static class Log
                {
                    public static void Write(LogGroup group, string details, bool printToConsole = false)
                    {
                        if (group == LogGroup.Error) Warnings.Add(details);
                    }
                }
                public static class ObjectPlugin
                {
                    public static int GetCurrentHitPoints(uint creature) => CurrentHP;
                    public static void SetCurrentHitPoints(uint creature, int hp) => CurrentHP = hp;
                    public static void SetMaxHitPoints(uint creature, int hp) => NativeBase = hp;
                }
                private static void ScheduleTemporaryHitPointLimitCheck(uint creature) { }
                private static bool IsDroid(uint creature) => IsDroidCreature;
                public static class NPCHitPointBlueprints
                {
                    public static int SkinBudget;
                    public static int CreatureHitDice = {{Levels}};
                    public static int GetSkinHPBudget(string skinResref) => SkinBudget;
                    public static bool TryGetBaseHitPoints(string creatureResref, string skinResref, int hitDice, out int baseHitPoints)
                    {
                        baseHitPoints = {{BlueprintBaseHP}};
                        return hitDice == CreatureHitDice;
                    }
                }
                public static class EventsPlugin
                {
                    public static uint Item;
                    public static string GetEventData(string key) => key == "ITEM" ? Item.ToString() : "";
                }
                public static class DB
                {
                    public static T Get<T>(string id) => default!;
                    public static void Set(Player player) => throw new InvalidOperationException("NPC HP touched a player record.");
                }
                public sealed class PlayerStatusRefreshEvent
                {
                    public enum StatType { HP }
                    public PlayerStatusRefreshEvent(StatType type) { }
                }
                public static class Gui { public static void PublishRefreshEvent(uint player, PlayerStatusRefreshEvent payload) { } }
                public static bool RefreshPlayerMaxHP(uint player) => throw new InvalidOperationException("NPC took the player path.");
                public static void AdjustPlayerMaxHP(Player player, uint creature, int amount) => throw new InvalidOperationException("NPC took the player path.");

                private static uint StringToObject(string id) => uint.Parse(id);
                private static string GetObjectUUID(uint creature) => "npc";
                private static bool GetIsPC(uint creature) => IsPossessed;
                private static bool GetIsDM(uint creature) => false;
                private static bool GetIsDMPossessed(uint creature) => IsPossessed;
                private static bool GetPlotFlag(uint creature) => false;
                private static bool GetImmortal(uint creature) => false;
                private static string GetResRef(uint obj) => obj == Skin ? "vnpcssorc3" : "vnpcjedicons3";
                private static int GetHitDice(uint creature) => {{Levels}};
                private static int GetMaxFP(uint creature) => 0;
                private static int GetMaxStamina(uint creature) => 0;
                private static bool GetIsObjectValid(uint obj) => obj != 0;
                private static uint GetItemInSlot(InventorySlot slot, uint creature) => Slots[(int)slot];
                private static BaseItem GetBaseItemType(uint item) => BaseItem.Armor;
                private static int GetMaxHitPoints(uint creature) => Math.Max(1, NativeBase) + {{VitalityModifier}} * {{Levels}};
                private static void SetCurrentHitPoints(uint creature, int hp) => CurrentHP = hp;
                private static int GetLocalInt(uint obj, string name) => Locals.TryGetValue(name, out var value) ? value : 0;
                private static void SetLocalInt(uint obj, string name, int value) => Locals[name] = value;
                private static void DeleteLocalInt(uint obj, string name) => Locals.Remove(name);
                private static bool GetLocalBool(uint obj, string name) => GetLocalInt(obj, name) != 0;
                private static void SetLocalBool(uint obj, string name, bool value) => SetLocalInt(obj, name, value ? 1 : 0);
                private static void DeleteLocalBool(uint obj, string name) => Locals.Remove(name);
                private static ItemProperty GetFirstItemProperty(uint item) => new(item, 0);
                private static ItemProperty GetNextItemProperty(uint item) => new(item, Iteration[item] + 1);
                private static bool GetIsItemPropertyValid(ItemProperty ip)
                {
                    Iteration[ip.Item] = ip.Index;
                    return Properties.TryGetValue(ip.Item, out var list) && ip.Index < list.Count;
                }
                private static ItemPropertyType GetItemPropertyType(ItemProperty ip) => Properties[ip.Item][ip.Index].Type;
                private static int GetItemPropertySubType(ItemProperty ip) => Properties[ip.Item][ip.Index].SubType;
                private static int GetItemPropertyCostTableValue(ItemProperty ip) => Properties[ip.Item][ip.Index].Amount;
                private static void RemoveItemProperty(uint item, ItemProperty ip)
                {
                    Properties[item].RemoveAt(ip.Index);
                    Iteration[item] = ip.Index - 1;
                }

                {{string.Join(Environment.NewLine, methods)}}

                public static void Spawn(int skinBudget, int nativeBase)
                {
                    Array.Clear(Slots);
                    Properties.Clear();
                    Iteration.Clear();
                    Locals.Clear();
                    Warnings.Clear();
                    IsPossessed = IsDroidCreature = false;
                    NPCHitPointBlueprints.SkinBudget = skinBudget;
                    NPCHitPointBlueprints.CreatureHitDice = {{Levels}};
                    Slots[(int)InventorySlot.CreatureArmor] = Skin;
                    Properties[Skin] = new();
                    if (skinBudget > 0) Properties[Skin].Add(new(ItemPropertyType.NPCHP, 0, skinBudget));
                    NativeBase = nativeBase;
                    CurrentHP = GetMaxHitPoints(OBJECT_SELF);
                }
                public static void AddScriptBudget(int amount) => Properties[Skin].Add(new(ItemPropertyType.NPCHP, 65535, amount));
                public static void SetDroid(bool droid) => IsDroidCreature = droid;
                public static void SetBlueprintHitDice(int levels) => NPCHitPointBlueprints.CreatureHitDice = levels;
                public static void Wear(int slot, int hp, int bonuses)
                {
                    var item = (uint)slot + 2;
                    Properties[item] = new();
                    for (var index = 0; index < bonuses; index++) Properties[item].Add(new(ItemPropertyType.HPBonus, 0, hp));
                    Slots[slot] = item;
                }
                public static void LoadStats() => LoadNPCStats(OBJECT_SELF);
                private static uint _nextItem = 1000;
                public static void Equip(int slot, int hp, int bonuses, bool possessed)
                {
                    IsPossessed = possessed;
                    var item = _nextItem++;
                    Properties[item] = new();
                    for (var index = 0; index < bonuses; index++) Properties[item].Add(new(ItemPropertyType.HPBonus, 0, hp));
                    // As EquipmentStats.ApplyStats: note a displaced HP item, add every property before the change,
                    // then the native equip, which replaces whatever the slot held without an unequip event.
                    MarkDisplacedHPBonus(OBJECT_SELF, Slots[slot]);
                    for (var index = 0; index < bonuses; index++) ApplyHPBonus(OBJECT_SELF, item, new ItemProperty(item, index), true);
                    Slots[slot] = item;
                    EventsPlugin.Item = item;
                    RefreshMaxHPAfterEquipmentChange();
                }
                public static void Unequip(int slot, bool possessed)
                {
                    IsPossessed = possessed;
                    var item = Slots[slot];
                    for (var index = 0; index < Properties[item].Count; index++) ApplyHPBonus(OBJECT_SELF, item, new ItemProperty(item, index), false);
                    Slots[slot] = 0;
                    EventsPlugin.Item = item;
                    RefreshMaxHPAfterEquipmentChange();
                }
                public static int MaxHP() => GetMaxHitPoints(OBJECT_SELF);
                public static int CurrentHitPoints() => CurrentHP;
                public static int SkinBudgetNow() => GetNPCSkinHPBudget(Skin);
                public static int ScriptBudgets() => Properties[Skin].FindAll(p => p.Type == ItemPropertyType.NPCHP && p.SubType != 0).Count;
                public static int BaseLocal() => GetLocalInt(OBJECT_SELF, NPCBaseMaxHitPointsVariable);
                public static int WarningCount() => Warnings.Count;
                public static string FirstWarning() => Warnings.Count > 0 ? Warnings[0] : "";
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Append(typeof(CreatureStatService).Assembly.Location)
            .Append(typeof(InventorySlot).Assembly.Location).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("NpcHitPointBudgetHarness",
            [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        _harness = Assembly.Load(stream.ToArray()).GetType("NpcHarness")!;
    }

    [Test]
    public void GearEquippedWhilePossessed_ThenRemovedAfterRelease_RestoresTheBudget()
    {
        // Production 2026-12-01: "gizka. Expected 88, received 151". The 388 HP gizka took a 300 HP item while a DM
        // possessed it (nothing was added), then lost it after release (300 was taken off): 388 - 300 = 88.
        Call("Spawn", 388, 1);
        Call("LoadStats");
        MaxHP().Should().Be(388);

        Call("Equip", Chest, 300, 1, true);
        MaxHP().Should().Be(688, "gear a DM puts on a possessed creature counts while it is worn");
        Call("Unequip", Chest, false);

        MaxHP().Should().Be(388);
        Call("SkinBudgetNow").Should().Be(388, "gear never rewrites the skin's budget");
        Call("WarningCount").Should().Be(0, (string)Call("FirstWarning")!);
    }

    [Test]
    public void GearEquippedAfterRelease_ThenRemovedWhilePossessed_RestoresTheBudget()
    {
        Call("Spawn", 388, 1);
        Call("LoadStats");
        Call("Equip", Chest, 300, 1, false);
        Call("Unequip", Chest, true);

        MaxHP().Should().Be(388, "nothing stays counted after the gear comes off");
        Call("WarningCount").Should().Be(0);
    }

    [Test]
    public void BlueprintHPNpc_RepeatedGearChanges_DoNotDrift()
    {
        // No NPCHP on vnpcssorc3: the HP comes from the blueprint (500).
        Call("Spawn", 0, BlueprintBaseHP);
        Call("LoadStats");
        MaxHP().Should().Be(BlueprintMaxHP);

        for (var round = 0; round < 3; round++)
        {
            Call("Equip", Chest, 50, 1, round == 1);
            MaxHP().Should().Be(BlueprintMaxHP + 50);
            Call("Unequip", Chest, round == 2);
            MaxHP().Should().Be(BlueprintMaxHP);
        }

        Call("ScriptBudgets").Should().Be(0, "gear HP is never written to the skin");
        Call("WarningCount").Should().Be(0);
    }

    [Test]
    public void DmHPItemWithManyBonuses_CountsEveryBonusOnceAndRemovesThemAll()
    {
        // Production 2026-11-22: thune "Expected 500, 400, 300, 200, 100" while a 50 x 100 HP DM item came off a
        // budget the item had pushed past the 1000 an NPCHP property can hold.
        Call("Spawn", 0, BlueprintBaseHP);
        Call("LoadStats");
        Call("Equip", Ring, 100, 50, false);
        MaxHP().Should().Be(BlueprintMaxHP + 5000);

        Call("Unequip", Ring, false);

        MaxHP().Should().Be(BlueprintMaxHP);
        Call("WarningCount").Should().Be(0);
    }

    [Test]
    public void SavedCreatureWithLegacyGearTotal_SpawnsWithBlueprintHPPlusWornGear()
    {
        // Production daily: "vnpcjedicons3. Expected 50, received 181". A DM-saved Jedi Chef wears a 50 HP tunic;
        // the old gear code wrote 50 as its skin budget and the 181 HP floor as its native base.
        Call("Spawn", 0, 1);
        Call("AddScriptBudget", 50);
        Call("Wear", Chest, 50, 1);
        MaxHP().Should().Be(Floor);

        Call("LoadStats");

        MaxHP().Should().Be(BlueprintMaxHP + 50);
        CurrentHP().Should().Be(BlueprintMaxHP + 50);
        Call("ScriptBudgets").Should().Be(0);
        Call("WarningCount").Should().Be(0, (string)Call("FirstWarning")!);

        // Removing the tunic later leaves the blueprint maximum.
        Call("Unequip", Chest, false);
        MaxHP().Should().Be(BlueprintMaxHP);
    }

    [Test]
    public void SavedCreatureWithLegacyTotalAndNoGear_SpawnsAtFullBlueprintHP()
    {
        // The gear came off while possessed, so only the old total and the rewritten base HP remain.
        Call("Spawn", 0, 1);
        Call("AddScriptBudget", 50);

        Call("LoadStats");

        MaxHP().Should().Be(BlueprintMaxHP);
        CurrentHP().Should().Be(BlueprintMaxHP);
        Call("WarningCount").Should().Be(0);
    }

    [TestCase(5)]
    [TestCase(0)]
    public void SavedCreatureWithLegacyGearTotal_KeepsItsSkinBlueprintBudget(int bonuses)
    {
        // The old gear code replaced the skin's 1906 budget with a capped 1000 total; the gear may since be gone.
        Call("Spawn", 0, 1);
        Call("AddScriptBudget", 1000);
        if (bonuses > 0) Call("Wear", Ring, 100, bonuses);
        SetSkinBlueprintBudget(1906);

        Call("LoadStats");

        MaxHP().Should().Be(1906 + 100 * bonuses);
        CurrentHP().Should().Be(1906 + 100 * bonuses);
        Call("BaseLocal").Should().Be(1906, "budgets above 1000 cannot be written back to the skin");
        Call("WarningCount").Should().Be(0);
    }

    [Test]
    public void SavedCreatureWithChangedLevels_DoesNotCountItsGearTwice()
    {
        // A DM changed its levels, so the blueprint's base HP no longer applies. The old code left a 550 total and a
        // 550 native maximum: a 500 HP base plus a 50 HP belt.
        Call("Spawn", 0, BlueprintBaseHP + 50);
        Call("AddScriptBudget", BlueprintMaxHP + 50);
        Call("Wear", Chest, 50, 1);
        Call("SetBlueprintHitDice", 40);

        Call("LoadStats");

        MaxHP().Should().Be(BlueprintMaxHP + 50);
        Call("BaseLocal").Should().Be(BlueprintMaxHP);
        Call("Unequip", Chest, false);
        MaxHP().Should().Be(BlueprintMaxHP);
        Call("WarningCount").Should().Be(0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PlainItemReplacingHPGear_RemovesTheReplacedHP(bool possessed)
    {
        // The swap raises no unequip event for the replaced belt, and the incoming one has no HP bonus.
        Call("Spawn", 0, BlueprintBaseHP);
        Call("LoadStats");
        Call("Equip", Chest, 50, 1, possessed);
        MaxHP().Should().Be(BlueprintMaxHP + 50);

        Call("Equip", Chest, 0, 0, possessed);

        MaxHP().Should().Be(BlueprintMaxHP);
        Call("WarningCount").Should().Be(0);
    }

    [Test]
    public void LootStatRevision_RebuildsAWornDroidsMaximumHP()
    {
        // The revision adds an HP difference through ApplyStatAmount, which adds nothing for NPCs, and raises no
        // equip event, so it must rebuild the wearer's maximum itself.
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        var applyRevision = Methods(root.FullName, Path.Combine("Feature", "MigrationDefinition", "LootStatRevisionMigration.cs"),
            "ApplyRevision").Single();

        applyRevision.Should().Contain("hitPointsChanged |= change.Type == ItemPropertyType.HPBonus;");
        applyRevision.Should().Contain("if (hitPointsChanged && CreatureStat.IsNPCHitPointHolder(wearer))");
        applyRevision.Should().Contain("CreatureStat.RefreshNPCMaxHitPoints(wearer);");
    }

    [Test]
    public void CopyOfANpcWearingHPGear_KeepsTheBaseRecordedBeforeTheGear()
    {
        // A copy (CopyObject, or a DM-saved creature) carries the locals, the gear, and the native HP the gear raised.
        Call("Spawn", 0, BlueprintBaseHP);
        Call("LoadStats");
        Call("Equip", Chest, 50, 1, false);

        Call("LoadStats");

        MaxHP().Should().Be(BlueprintMaxHP + 50, "the gear is not counted twice");
        Call("BaseLocal").Should().Be(BlueprintMaxHP);
    }

    [Test]
    public void DroidSkinBudget_IsNotTreatedAsALegacyTotal()
    {
        // A droid's spawn writes its budget by script.
        Call("Spawn", 0, 1);
        Call("SetDroid", true);
        Call("AddScriptBudget", 400);
        Call("Wear", Chest, 50, 1);

        Call("LoadStats");

        MaxHP().Should().Be(450);
        Call("ScriptBudgets").Should().Be(1);
    }

    private void SetSkinBlueprintBudget(int budget) =>
        _harness.GetNestedType("NPCHitPointBlueprints")!.GetField("SkinBudget")!.SetValue(null, budget);
    private int MaxHP() => (int)Call("MaxHP")!;
    private int CurrentHP() => (int)Call("CurrentHitPoints")!;
    private object? Call(string method, params object[] arguments) =>
        _harness.GetMethod(method)!.Invoke(null, arguments);

    private static IEnumerable<string> Methods(string root, string file, params string[] names) =>
        CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", file))).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(node => names.Contains(node.Identifier.ValueText) &&
                           !(node.Identifier.ValueText == "LoadNPCStats" && node.ParameterList.Parameters.Count == 0))
            .Select(node => node.ToString());
}
