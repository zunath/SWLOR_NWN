using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

public class ActiveAttackTargetAbilityTests
{
    [Test]
    public void ActiveAttackTargetAbilities_ResolveCurrentAttackTargetBeforeValidation()
    {
        // The use entry is TryUseAbility through HoldForHostileAbilityDelay, the order the file holds them in.
        var tryUseBody = UsePerkFeatSource.Members("TryUseAbility", "HoldForHostileAbilityDelay").Replace("\r\n", "\n");
        var resolverBody = UsePerkFeatSource.Member("ResolveAbilityTarget").Replace("\r\n", "\n");

        var resolveIndex = tryUseBody.IndexOf("ResolveAbilityTarget(", StringComparison.Ordinal);
        var canUseIndex = tryUseBody.IndexOf("CanUseAbility", StringComparison.Ordinal);

        resolveIndex.Should().BeGreaterThanOrEqualTo(0);
        canUseIndex.Should().BeGreaterThanOrEqualTo(0);
        resolveIndex.Should().BeLessThan(canUseIndex);
        resolverBody.Should().Contain("ability.UsesActiveAttackTarget");
        resolverBody.Should().Contain("GetAttackTarget(activator)");
        resolverBody.Should().Contain("return (OBJECT_INVALID, targetLocation);");
        resolverBody.Should().Contain("return (attackTarget, GetLocation(attackTarget));");
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return directory;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }
}
