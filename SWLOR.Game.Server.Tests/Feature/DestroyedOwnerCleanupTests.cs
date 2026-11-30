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
    // The expected calls are written without a receiver: the receiver of a call into the paired ranged cycle or the presentation
    // is what the hook split changes. A call listed twice must appear twice.
    [TestCase("Feature/OrdinaryAttackCombatLifecycle.cs", "ForgetDestroyed(OBJECT_SELF)")]
    [TestCase("Feature/UsePerkFeat.cs", "RemoveQueuedWeaponTraits(creature);", "RemoveQueuedWeaponAttack(creature);")]
    [TestCase("Feature/TwinPistolCombatLifecycle.cs", "ForgetDestroyed(actor);", "ForgetDestroyed(actor);", "Release(actor);")]
    public void OwnerKeyedStateIsDroppedWhenTheOwnerIsDestroyed(string file, params string[] expected)
    {
        var source = NativeCombatSource.Normalise(File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", file)))
            .Replace("\r\n", "\n");
        var start = source.IndexOf("[NWNEventHandler(ScriptName.OnObjectDestroyed)]", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"{file} needs an OnObjectDestroyed handler");
        var end = source.IndexOf("\n    }", start + 1, StringComparison.Ordinal);
        var handler = source.Substring(start, (end < 0 ? source.Length : end) - start);
        foreach (var call in expected.GroupBy(call => call))
            Regex.Matches(handler, Regex.Escape(call.Key)).Count.Should().BeGreaterThanOrEqualTo(call.Count(), call.Key);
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
