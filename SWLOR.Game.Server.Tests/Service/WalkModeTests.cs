using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

public class WalkModeTests
{
    private Type _movement = null!;
    private Type _world = null!;

    [OneTimeSetUp]
    public void CompileProductionMovementMethods()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        root.Should().NotBeNull();
        var stat = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root!.FullName,
            "SWLOR.Game.Server", "Service", "Stat.cs"))).GetRoot();
        var methodNames = new HashSet<string>
        {
            "IsWalkModeEnabled", "ClearWalkModeBeforeDMPossessionChange", "ToggleWalkMode", "RestoreWalkMode", "ApplyNativeForcedWalk",
            "ApplyCreatureMovementRate", "GetMovementSpeedMultiplier",
            "GetMovementSpeedAdjustment", "GetBaseMovementSpeedIncrease", "GetOwnMovementRate", "GetPilotShipSpeed", "ApplyMovementRateCap"
        };
        var methods = stat.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => methodNames.Contains(method.Identifier.Text)).ToArray();
        methods.Should().HaveCount(methodNames.Count);
        var fields = stat.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(field =>
            field.Declaration.Variables.Any(variable => variable.Identifier.Text.Contains("Walk", StringComparison.Ordinal) ||
                variable.Identifier.Text.Contains("MovementSpeed", StringComparison.Ordinal)));
        var source = $$"""
            using System;
            using System.Collections.Generic;
            using SWLOR.Game.Server.Service.StatService;
            using SWLOR.Game.Server.Core;
            using SWLOR.NWN.API.NWScript.Enum;
            using static World;
            public static class Movement
            {
                {{string.Join("\n", fields.Select(field => field.ToFullString()))}}
                {{string.Join("\n", methods.Select(method => method.ToFullString()))}}
            }
            public static class CreaturePlugin
            {
                public static float GetMovementRateFactor(uint creature) => NativeRate;
                public static void SetMovementRateFactor(uint creature, float value) =>
                    NativeRate = Math.Max(0.125f, Cap > 0f ? Math.Min(value, Cap) : value);
                public static float GetMovementRateFactorCap(uint creature) => Cap;
                public static void SetMovementRateFactorCap(uint creature, float value) { Cap = Math.Max(0f, value); CapSets++; }
                public static void SetMovementRate(uint creature, MovementRate rate) => BaseRateSets++;
            }
            public static class PlayerPlugin
            {
                // Clearing the override rebuilds the engine flag without the stealth effect.
                public static void SetAlwaysWalk(uint creature, bool value)
                {
                    AlwaysWalk = value;
                    if (!value)
                        EngineWalk = false;
                }
            }
            public static class EngineForcedWalk
            {
                public static void RestoreFromAppliedEffects(uint creature)
                {
                    if (Stealthed)
                        EngineWalk = true;
                }
            }
            public static class Droid { public static bool IsDroid(uint creature) => false; }
            public static class BeastMastery { public static bool IsPlayerBeast(uint creature) => false; }
            public static class World
            {
                public static bool IsDM, IsPossessed, AlwaysWalk, Stealthed, EngineWalk;
                public static bool ForcedWalk => AlwaysWalk || EngineWalk;
                public static void EnterStealth() { Stealthed = true; EngineWalk = true; }
                // The engine's own effect removal keeps forced walk while the override is set.
                public static void LeaveStealth() { Stealthed = false; EngineWalk = AlwaysWalk; }
                public static bool IsPlayer;
                public const uint OBJECT_SELF = 1;
                public static float NativeRate, Cap;
                public static int CapSets;
                public static int Adjustment, Disabled, NativeSlow, BaseRateSets, OutOfCombatAdjustment;
                public static bool InCombat;
                public static readonly Dictionary<string, int> Ints = new();
                public static readonly Dictionary<string, float> Floats = new();
                public static bool GetIsObjectValid(uint creature) => creature == 1;
                public static ObjectType GetObjectType(uint creature) => ObjectType.Creature;
                public static bool GetIsPC(uint creature) => IsPlayer && !IsPossessed;
                public static bool GetIsDM(uint creature) => IsDM;
                public static bool GetIsDMPossessed(uint creature) => IsPossessed;
                public static bool GetActionMode(uint creature, ActionMode mode) => mode == ActionMode.Stealth && Stealthed;
                public static int GetLocalInt(uint creature, string key) => Ints.GetValueOrDefault(key);
                public static void SetLocalInt(uint creature, string key, int value) => Ints[key] = value;
                public static void DeleteLocalInt(uint creature, string key) => Ints.Remove(key);
                public static float GetLocalFloat(uint creature, string key) => Floats.GetValueOrDefault(key);
                public static void SetLocalFloat(uint creature, string key, float value) => Floats[key] = value;
                public static void DeleteLocalFloat(uint creature, string key) => Floats.Remove(key);
                public static int GetStatAdjustment(uint creature, StatType type) =>
                    type == StatType.MovementSpeedDisabled ? Disabled
                    : type == StatType.OutOfCombatMovementSpeedPercentAdjustment ? OutOfCombatAdjustment
                    : Adjustment;
                public static bool GetIsInCombat(uint creature) => InCombat;
                public static int GetFirstEffect(uint creature) => NativeSlow > 0 ? 1 : 0;
                public static int GetNextEffect(uint creature) => 0;
                public static bool GetIsEffectValid(int effect) => effect != 0;
                public static EffectTypeScript GetEffectType(int effect) => EffectTypeScript.MovementSpeedDecrease;
                public static int GetEffectInteger(int effect, int index) => NativeSlow;
                public static void Reset()
                {
                    IsDM = IsPossessed = AlwaysWalk = Stealthed = EngineWalk = false;
                    IsPlayer = true;
                    NativeRate = 1.25f;
                    Cap = 0f;
                    CapSets = 0;
                    Adjustment = Disabled = NativeSlow = BaseRateSets = OutOfCombatAdjustment = 0;
                    InCombat = false;
                    Ints.Clear(); Floats.Clear();
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(StatType).Assembly.Location, typeof(ObjectType).Assembly.Location })
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("WalkModeHarness", [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        _movement = assembly.GetType("Movement")!;
        _world = assembly.GetType("World")!;
    }

    [SetUp]
    public void Reset() => _world.GetMethod("Reset")!.Invoke(null, null);

    [TestCase(false, 0.65f)]
    [TestCase(false, 1f)]
    [TestCase(false, 1.4f)]
    [TestCase(false, 2f)]
    [TestCase(true, 0.65f)]
    [TestCase(true, 1f)]
    [TestCase(true, 1.4f)]
    [TestCase(true, 2f)]
    public void StaffTogglesRestoreTheirNativeFactor(bool possessed, float previousRate)
    {
        Set("IsDM", !possessed);
        Set("IsPossessed", possessed);
        Set("NativeRate", previousRate);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            Toggle().Should().BeTrue();
            Get<bool>("AlwaysWalk").Should().BeTrue();
            Get<float>("NativeRate").Should().BeApproximately(Math.Min(1f, previousRate), 0.001f);
            Invoke("ApplyCreatureMovementRate");
            Toggle().Should().BeFalse();
            Get<bool>("AlwaysWalk").Should().BeFalse();
            Get<float>("NativeRate").Should().BeApproximately(previousRate, 0.001f);
            Get<Dictionary<string, float>>("Floats").Should().BeEmpty();
        }
        Get<int>("BaseRateSets").Should().Be(0);
    }

    [Test]
    public void StaffRestorationAccountsForModifierChangesWhileWalking()
    {
        Set("IsDM", true);
        Set("NativeRate", 1.4f);
        Set("Adjustment", 20);
        Toggle();
        Set("Adjustment", -20);
        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().BeApproximately(0.8f, 0.001f);
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(1f, 0.001f);
    }

    [TestCase(false, 50)]
    [TestCase(false, 80)]
    [TestCase(false, -125)]
    [TestCase(true, 50)]
    [TestCase(true, 80)]
    [TestCase(true, -125)]
    public void StaffSnapshotsPreserveTheBaselineBehindMovementCaps(bool possessed, int adjustment)
    {
        Set("IsDM", !possessed);
        Set("IsPossessed", possessed);
        Set("Adjustment", adjustment);
        Invoke("ApplyCreatureMovementRate");
        var previousRate = Get<float>("NativeRate");
        Toggle();
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(previousRate, 0.001f,
            "an unchanged modifier retains the same capped or native-minimum rate");
        Toggle();
        Set("Adjustment", 0);
        Invoke("ApplyCreatureMovementRate");
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(1.3f, 0.001f,
            "expiration restores the unclamped staff baseline");
    }

    [TestCase(2f, 20)]
    [TestCase(1.4f, 50)]
    public void NativeStaffOverridesRetainTheirModifierChanges(float previousRate, int adjustment)
    {
        Set("IsDM", true);
        Set("NativeRate", previousRate);
        Toggle();
        Set("Adjustment", adjustment);
        Invoke("ApplyCreatureMovementRate");
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(previousRate + adjustment * 0.01f, 0.001f);
    }

    [Test]
    public void PossessionChangeClearsOutgoingCreatureWalkStateBeforeRelease()
    {
        Set("IsPlayer", false);
        Set("IsPossessed", true);
        Set("NativeRate", 1.3f);
        for (var cycle = 0; cycle < 2; cycle++)
        {
            Toggle();
            Invoke("ClearWalkModeBeforeDMPossessionChange");
            Get<bool>("AlwaysWalk").Should().BeFalse();
            ((bool)Invoke("IsWalkModeEnabled")).Should().BeFalse();
            Set("IsPossessed", false);
            Invoke("ApplyCreatureMovementRate");
            Get<float>("NativeRate").Should().BeApproximately(1.3f, 0.001f);
            Get<Dictionary<string, float>>("Floats").Should().BeEmpty();
            Set("IsPossessed", true);
            ((bool)Invoke("IsWalkModeEnabled")).Should().BeFalse();
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReleasedNpcCannotRetainTheWalkCapIfThePossessionEventWasMissed(bool disabled)
    {
        Set("IsPlayer", false);
        Set("IsPossessed", true);
        Set("NativeRate", 1.3f);
        Toggle();
        Set("Disabled", disabled ? 1 : 0);
        Set("IsPossessed", false);
        ((bool)Invoke("IsWalkModeEnabled")).Should().BeFalse();
        ((float)Invoke("GetMovementSpeedMultiplier")).Should().BeApproximately(disabled ? 0f : 1.3f, 0.001f);
        Invoke("ApplyCreatureMovementRate");
        Get<Dictionary<string, int>>("Ints").Should().NotContainKey("WALK_TOGGLE");
        Set("Disabled", 0);
        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().BeApproximately(1.3f, 0.001f);
        Get<Dictionary<string, float>>("Floats").Should().BeEmpty();
        Set("IsPossessed", true);
        ((bool)Invoke("IsWalkModeEnabled")).Should().BeFalse();
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void StaffRestorationSurvivesDisabledMovementAndFurtherToggles(bool toggleWhileDisabled, bool useSlow)
    {
        Set("IsDM", true);
        Set("NativeRate", 1.4f);
        Toggle();
        Set(useSlow ? "Adjustment" : "Disabled", useSlow ? -200 : 1);
        Toggle();
        Get<float>("NativeRate").Should().Be(0.125f);
        Get<Dictionary<string, float>>("Floats").Should().NotBeEmpty();
        if (toggleWhileDisabled)
        {
            Toggle();
            Toggle();
        }
        Set("Disabled", 0);
        Set("Adjustment", 0);
        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().BeApproximately(1.4f, 0.001f);
        Get<Dictionary<string, float>>("Floats").Should().BeEmpty();
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void StaffEnteringWalkWhileAlreadyDisabledNeverSnapshotsTheDisabledFactor(bool recoverWhileWalking, bool useSlow)
    {
        Set("IsDM", true);
        Set("NativeRate", 1.4f);
        Set(useSlow ? "Adjustment" : "Disabled", useSlow ? -200 : 1);
        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().Be(0.125f);
        Toggle();
        Toggle();
        Toggle();
        if (!recoverWhileWalking)
            Toggle();
        Set("Disabled", 0);
        Set("Adjustment", 0);
        Invoke("ApplyCreatureMovementRate");
        if (recoverWhileWalking)
        {
            Get<float>("NativeRate").Should().Be(1f);
            Toggle();
        }
        Get<float>("NativeRate").Should().BeApproximately(1.3f, 0.001f,
            "the pre-existing staff refresh baseline applies when no valid prior factor could be captured");
        Get<Dictionary<string, float>>("Floats").Should().BeEmpty();
    }

    [Test]
    public void LegacyStaffWalkStateWithoutSnapshotRetainsItsNativeFactor()
    {
        Set("IsDM", true);
        Set("NativeRate", 1.4f);
        Get<Dictionary<string, int>>("Ints")["WALK_TOGGLE"] = 1;
        Toggle().Should().BeFalse();
        Get<float>("NativeRate").Should().Be(1.4f);
    }

    [Test]
    public void RelogWithRetainedWalkStateWalksUntilToggledOnce()
    {
        // A relog keeps the player's locals but starts a new creature with forced walk off.
        Get<Dictionary<string, int>>("Ints")["WALK_TOGGLE"] = 1;
        Invoke("RestoreWalkMode");
        Get<bool>("AlwaysWalk").Should().BeTrue();
        Get<float>("NativeRate").Should().Be(1f);
        Toggle().Should().BeFalse("one toggle turns the restored walk off");
        Get<bool>("AlwaysWalk").Should().BeFalse();
        Get<float>("NativeRate").Should().BeApproximately(1.25f, 0.001f);
    }

    [Test]
    public void LoginWithoutWalkStateKeepsNormalMovement()
    {
        Set("NativeRate", 1f);
        Set("AlwaysWalk", true);
        Invoke("RestoreWalkMode");
        Get<bool>("AlwaysWalk").Should().BeFalse();
        Get<float>("NativeRate").Should().BeApproximately(1.25f, 0.001f);
        Toggle().Should().BeTrue("one toggle turns walk on");
        Get<bool>("AlwaysWalk").Should().BeTrue();
    }

    [TestCase(1)]
    [TestCase(2)]
    public void TurningWalkOffWhileStealthedKeepsTheStealthWalk(int cycles)
    {
        Toggle().Should().BeTrue();
        InvokeWorld("EnterStealth");
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            Toggle().Should().BeFalse();
            Get<bool>("ForcedWalk").Should().BeTrue("clearing the override must not clear the engine's stealth walk");
            Get<bool>("AlwaysWalk").Should().BeFalse();
            Get<float>("NativeRate").Should().BeApproximately(1.25f, 0.001f, "the stealth walk keeps its normal factor");
            Toggle().Should().BeTrue();
            Get<bool>("ForcedWalk").Should().BeTrue();
            Get<float>("NativeRate").Should().Be(1f);
        }

        Toggle().Should().BeFalse();
        InvokeWorld("LeaveStealth");
        Get<bool>("ForcedWalk").Should().BeFalse("leaving stealth restores the player's choice to run");
        Get<float>("NativeRate").Should().BeApproximately(1.25f, 0.001f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LeavingStealthKeepsTheWalkToggle(bool walking)
    {
        if (walking)
            Toggle();
        InvokeWorld("EnterStealth");
        Invoke("RestoreWalkMode");
        Get<bool>("ForcedWalk").Should().BeTrue();

        InvokeWorld("LeaveStealth");
        Get<bool>("ForcedWalk").Should().Be(walking);
        ((bool)Invoke("IsWalkModeEnabled")).Should().Be(walking);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ReleasingAStealthedPossessedCreatureLeavesNoWalkOverride(bool walkingAtRelease)
    {
        Set("IsPlayer", false);
        Set("IsPossessed", true);
        Toggle().Should().BeTrue();
        InvokeWorld("EnterStealth");
        if (!walkingAtRelease)
            Toggle().Should().BeFalse();
        Invoke("ClearWalkModeBeforeDMPossessionChange");
        Get<bool>("AlwaysWalk").Should().BeFalse("NWNX cannot clear the override once nobody controls the creature");
        Get<bool>("ForcedWalk").Should().BeTrue("the released creature is still stealthed");

        Set("IsPossessed", false);
        InvokeWorld("LeaveStealth");
        Get<bool>("ForcedWalk").Should().BeFalse();
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(20)]
    [TestCase(25)]
    [TestCase(50)]
    public void WalkAppliesStatSlowsFromTheNormalBaseline(int slow)
    {
        Set("Adjustment", -slow);
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(1f - slow * 0.01f, 0.001f);
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(1.25f - slow * 0.01f, 0.001f);
    }

    [Test]
    public void WalkAlsoAppliesNativeEffectSlowsFromTheNormalBaseline()
    {
        Set("NativeSlow", 20);
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(0.8f, 0.001f);
        Toggle();
        Get<float>("NativeRate").Should().BeApproximately(1.05f, 0.001f);
    }

    [TestCase(10)]
    [TestCase(15)]
    public void OutOfCombatSpeedAppliesOnlyWhileTheCreatureIsNotInCombat(int percent)
    {
        Set("OutOfCombatAdjustment", percent);

        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().BeApproximately(1.25f + percent * 0.01f, 0.001f);

        Set("InCombat", true);
        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().BeApproximately(1.25f, 0.001f);

        Set("InCombat", false);
        Invoke("ApplyCreatureMovementRate");
        Get<float>("NativeRate").Should().BeApproximately(1.25f + percent * 0.01f, 0.001f);
    }

    /// <summary>
    /// A pilot's movement speed (Ace Stance's +10%) scales the ship at every hull speed, and the speed the ship HUD
    /// shows is the one the movement code applies: the hull speed times the pilot's rate, or in walk mode the walking
    /// speed (half the running speed at a factor of 1.0) whatever the hull's speed.
    /// </summary>
    [TestCase(1.3f)]
    [TestCase(1.0f)]
    [TestCase(0.8f)]
    [TestCase(0.6f)]
    public void APilotsMovementSpeedScalesTheShipAndTheHudSpeed(float shipSpeed)
    {
        Get<Dictionary<string, float>>("Floats")["SPACE_SHIP_SPEED"] = shipSpeed;
        ((float)Invoke("GetMovementSpeedMultiplier")).Should().BeApproximately(1.25f * shipSpeed, 0.001f);
        HudSpeed(shipSpeed).Should().BeApproximately(shipSpeed, 0.001);

        Set("Adjustment", 10);
        ((float)Invoke("GetMovementSpeedMultiplier")).Should().BeApproximately(1.35f * shipSpeed, 0.001f);
        HudSpeed(shipSpeed).Should().BeApproximately(1.35 / 1.25 * shipSpeed, 0.001);

        Get<Dictionary<string, int>>("Ints")["WALK_TOGGLE"] = 1;
        ((float)Invoke("GetMovementSpeedMultiplier")).Should().BeApproximately(1f, 0.001f);
        HudSpeed(shipSpeed).Should().BeApproximately(0.5 / 1.25, 0.001);
        Get<Dictionary<string, int>>("Ints").Remove("WALK_TOGGLE");

        Set("Disabled", 1);
        HudSpeed(shipSpeed).Should().Be(0);
    }

    /// <summary>
    /// Staff walk mode records the native factor and restores it: a DM in space gets their ship speed back (not clamped
    /// to the 1.5 on-foot limit) when walk ends, walking drops the raised cap, and leaving space while walking leaves
    /// no raised cap behind.
    /// </summary>
    [TestCase(false, 1.5f)]
    [TestCase(false, 2.2f)]
    [TestCase(true, 1.5f)]
    public void StaffWalkingInSpaceRestoresTheShipSpeedAndLeavesNoCapAfterSpace(bool possessed, float shipSpeed)
    {
        Set("IsDM", !possessed);
        Set("IsPossessed", possessed);
        var floats = Get<Dictionary<string, float>>("Floats");
        floats["SPACE_SHIP_SPEED"] = shipSpeed;
        Invoke("ApplyCreatureMovementRate");
        var flying = Get<float>("NativeRate");
        flying.Should().BeGreaterThan(1f).And.BeLessThanOrEqualTo(2.5f);
        Get<float>("Cap").Should().Be(2.5f);

        Toggle().Should().BeTrue();
        Get<float>("Cap").Should().Be(0f);
        Get<float>("NativeRate").Should().BeLessThanOrEqualTo(1f);
        Toggle().Should().BeFalse();
        Get<float>("Cap").Should().Be(2.5f);
        Get<float>("NativeRate").Should().BeApproximately(flying, 0.001f);

        Toggle().Should().BeTrue();
        floats.Remove("SPACE_SHIP_SPEED");
        Invoke("ApplyCreatureMovementRate");
        Toggle().Should().BeFalse();
        Get<float>("Cap").Should().Be(0f);
        Get<float>("NativeRate").Should().BeLessThanOrEqualTo(1.5f);
    }

    private double HudSpeed(double shipSpeed) =>
        (double)_movement.GetMethod("GetPilotShipSpeed")!.Invoke(null, [1u, shipSpeed])!;

    /// <summary>
    /// The engine holds a creature's movement factor at 1.5, so a pilot's cap rises to the 2.5 ship speed ceiling in
    /// space (a fast hull in Ace Stance flies above 1.5, a stack past the ceiling flies at it) and comes off when they
    /// leave; a creature on the ground never touches it.
    /// </summary>
    [TestCase(2.2f)]
    [TestCase(1.5f)]
    [TestCase(1.3f)]
    [TestCase(0.6f)]
    public void APilotsMovementCapRisesToTheCeilingAndComesOffOnLeavingSpace(float shipSpeed)
    {
        Set("Adjustment", 10);
        Invoke("ApplyCreatureMovementRate");
        Get<int>("CapSets").Should().Be(0);

        var floats = Get<Dictionary<string, float>>("Floats");
        floats["SPACE_SHIP_SPEED"] = shipSpeed;
        Invoke("ApplyCreatureMovementRate");
        Get<float>("Cap").Should().BeApproximately(2.5f, 0.001f);
        Get<float>("NativeRate").Should().BeApproximately(Math.Min(1.35f * shipSpeed, 2.5f), 0.001f);
        HudSpeed(shipSpeed).Should().BeApproximately(Get<float>("NativeRate") / 1.25, 0.001);

        floats.Remove("SPACE_SHIP_SPEED");
        Invoke("ApplyCreatureMovementRate");
        Get<float>("Cap").Should().Be(0f);
        Get<float>("NativeRate").Should().BeApproximately(1.35f, 0.001f);
    }

    private bool Toggle() => (bool)Invoke("ToggleWalkMode")!;
    private object Invoke(string method)
    {
        var target = _movement.GetMethod(method)!;
        return target.Invoke(null, target.GetParameters().Length == 0 ? [] : [1u]);
    }
    private void InvokeWorld(string method) => _world.GetMethod(method)!.Invoke(null, []);
    private void Set(string field, object value) => _world.GetField(field)!.SetValue(null, value);
    private T Get<T>(string field) =>
        (T)(_world.GetField(field)?.GetValue(null) ?? _world.GetProperty(field)!.GetValue(null))!;
}
