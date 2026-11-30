using System.IO;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.Tests.Feature;

public class StaleEconomyFlagCleanupTests
{
    [TestCase("lth_perfect")]
    [TestCase("fiberp_perfect")]
    [TestCase("elec_perfect")]
    public void FlaggedPerfectSupplies_HaveTheStaleFlag(string resref)
    {
        StaleEconomyFlagCleanup.HasStaleFlag(resref, 1).Should().BeTrue();
        StaleEconomyFlagCleanup.HasStaleFlag(resref, 0).Should().BeFalse("a copy without the flag already stacks");
    }

    [TestCase("lth_high")]
    [TestCase("herb_x")]
    [TestCase("kyber_token")]
    public void OtherItems_KeepTheirFlag(string resref)
    {
        // Twin Pistol spares and Power Glove companions set the flag at runtime; only the listed blueprints lose it.
        StaleEconomyFlagCleanup.HasStaleFlag(resref, 1).Should().BeFalse();
    }

    /// <summary>
    /// New copies take their locals from the blueprint, so a blueprint that carried the flag again would bring the
    /// stacking split back: cleaned copies would no longer stack with new ones.
    /// </summary>
    [Test]
    public void CleanedBlueprints_DoNotCarryTheFlag()
    {
        var root = FindRepositoryRoot();
        foreach (var resref in StaleEconomyFlagCleanup.Resrefs)
        {
            var path = Path.Combine(root.FullName, "Module", "uti", resref + ".uti.json");
            File.Exists(path).Should().BeTrue($"{resref} is a real blueprint");

            using var uti = JsonDocument.Parse(File.ReadAllText(path));
            var hasFlag = false;
            if (uti.RootElement.TryGetProperty("VarTable", out var table))
            {
                foreach (var entry in table.GetProperty("value").EnumerateArray())
                    hasFlag |= entry.GetProperty("Name").GetProperty("value").GetString() == Item.NoEconomyVariable;
            }

            hasFlag.Should().BeFalse($"{resref} copies are cleaned of {Item.NoEconomyVariable}, so the blueprint must not add it");
        }
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        directory.Should().NotBeNull("the repository root should be discoverable from the test directory");
        return directory!;
    }
}
