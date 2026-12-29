using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.BeastMasteryService;

namespace SWLOR.Game.Server.Tests.Feature;

public class BeastSpacingTests
{
    [Test]
    public void HalfSizeQionSlug_GetsHalfTheWildSlugsSpacing()
    {
        var (creaturePersonalSpace, hitDistance, preferredAttackDistance) = BeastSpacing.Scale(4.2f, 5.2f, 5.2f, 0.5f);

        creaturePersonalSpace.Should().BeApproximately(2.1f, 0.0001f);
        hitDistance.Should().BeApproximately(2.6f, 0.0001f);
        preferredAttackDistance.Should().BeApproximately(2.6f, 0.0001f);
    }

    [Test]
    public void EnlargedBeast_GrowsItsSpacing()
    {
        var (creaturePersonalSpace, hitDistance, preferredAttackDistance) = BeastSpacing.Scale(0.2f, 0.6f, 1.6f, 2f);

        creaturePersonalSpace.Should().BeApproximately(0.4f, 0.0001f);
        hitDistance.Should().BeApproximately(1.2f, 0.0001f);
        preferredAttackDistance.Should().BeApproximately(3.2f, 0.0001f);
    }

    [Test]
    public void SpawnBeast_ScalesSpacingAfterSettingTheAppearance()
    {
        var beastMastery = File.ReadAllText(Path.Combine(
            FindRepositoryRoot().FullName, "SWLOR.Game.Server", "Service", "BeastMastery.cs"));

        var appearance = beastMastery.IndexOf("SetCreatureAppearanceType(beast, beastDetail.Appearance);", StringComparison.Ordinal);
        var spacing = beastMastery.IndexOf("BeastSpacing.Apply(beast, beastDetail.AppearanceScale);", StringComparison.Ordinal);

        appearance.Should().BeGreaterThan(0);
        spacing.Should().BeGreaterThan(appearance,
            "setting the appearance reloads the row's full-size spacing, so scaling must come after it");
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
