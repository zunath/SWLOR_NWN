using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Dismissed droids and despawned NPCs are destroyed without death or exit events, and their object IDs can be
/// reused. Owner-keyed combat state therefore needs an OnObjectDestroyed path that never touches the destroyed object.
/// </summary>
public class DestroyedOwnerCleanupTests
{
    // Each expected call is a pattern matched on its own, receiver included. Where the native hooks split renames a receiver, the
    // pattern names the old and the new one: the paired ranged cycle part takes the paired ranged cycle's calls and the presentation
    // part the presentation's.
    [TestCase("Feature/OrdinaryAttackCombatLifecycle.cs", @"OrdinaryAttackTraits\.ForgetDestroyed\(OBJECT_SELF\)")]
    [TestCase("Feature/UsePerkFeat.cs", @"RemoveQueuedWeaponTraits\(creature\);", @"RemoveQueuedWeaponAttack\(creature\);")]
    [TestCase("Feature/TwinPistolCombatLifecycle.cs", @"PairedRangedTraits\.ForgetDestroyed\(actor\);", @"TwinPistolAbility\.ForgetDestroyed\(actor\);",
        @"(?:PairedRangedAttackCycle|CombatPairedRangedCycle)\.ForgetDestroyed\(actor\);",
        @"(?:PairedRangedPresentation|CombatPairedRangedPresentation)\.Release\(actor\);")]
    public void OwnerKeyedStateIsDroppedWhenTheOwnerIsDestroyed(string file, params string[] expected)
    {
        // The ability handler is read by member (receivers dropped, wherever the split puts it); the others by file.
        var source = file == "Feature/UsePerkFeat.cs"
            ? UsePerkFeatSource.Member("ForgetDestroyedQueuedWeaponAbility").Replace("\r\n", "\n")
            : File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", file)).Replace("\r\n", "\n");
        var start = source.IndexOf("[NWNEventHandler(ScriptName.OnObjectDestroyed)]", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"{file} needs an OnObjectDestroyed handler");
        var end = source.IndexOf("\n    }", start + 1, StringComparison.Ordinal);
        var handler = source.Substring(start, (end < 0 ? source.Length : end) - start);
        foreach (var call in expected)
            Regex.IsMatch(handler, @"(?<!\w)" + call).Should().BeTrue($"the handler must call {call}");
    }

    [Test]
    public void DestroyedOwnerCleanupOnlyRemovesState()
    {
        var root = FindRepositoryRoot().FullName;
        File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", "Domain", "Combat", "OrdinaryAttackTraitsService.cs"))
            .Should().Contain("public void ForgetDestroyed(uint actor) => _states.Remove(actor);");
        NativeCombatSource.Read("PairedRangedAttackCycle.cs")
            .Should().Contain("if (PendingHands.Remove(actor)) ForgetDestroyedNativeAttackSwing(actor);");
        var statusEffect = StatusEffectSource.Read()
            .Replace("\r\n", "\n");
        var start = statusEffect.IndexOf("public void ForgetDestroyedNativeAttackSwing(", StringComparison.Ordinal);
        var body = statusEffect.Substring(start, statusEffect.IndexOf("\n        }", start, StringComparison.Ordinal) - start);
        body.Should().Contain("_nativeAttackSwingDepth.Remove(attacker);");
        body.Should().Contain("_deferredNativeAttackStatusEffects.Remove(attacker);");
        body.Should().NotContain("Invoke").And.NotContain("();", "deferred effects for a destroyed attacker are discarded");
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
