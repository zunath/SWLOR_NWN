using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.BeastMasteryService;

namespace SWLOR.Game.Server.Tests.Feature;

// Taming reads the beast type from the wild creature's BEAST_TYPE variable, but the tamed beast is drawn from its own
// definition. Moving a wild blueprint to a new model without the definition turns the creature into something else
// the moment it is tamed.
public class TamedBeastAppearanceTests
{
    [Test]
    public void TamedBeasts_LookLikeAWildCreatureTheyAreTamedFrom()
    {
        var wildAppearances = WildAppearances();
        wildAppearances.Keys.Should().BeSubsetOf(BeastDefinitionCatalog.All.Keys,
            "every wild BEAST_TYPE needs a tamed definition");

        var mismatched = wildAppearances
            .Where(wild => !wild.Value.Contains((int)BeastDefinitionCatalog.All[wild.Key].Appearance))
            .Select(wild => wild.Key);

        mismatched.Should().BeEmpty();
    }

    private static Dictionary<BeastType, HashSet<int>> WildAppearances()
    {
        var result = new Dictionary<BeastType, HashSet<int>>();
        var folder = Path.Combine(FindRepositoryRoot().FullName, "Module", "utc");

        foreach (var path in Directory.EnumerateFiles(folder, "*.utc.json"))
        {
            var text = File.ReadAllText(path);
            if (!text.Contains("\"BEAST_TYPE\"", StringComparison.Ordinal))
                continue;

            using var document = JsonDocument.Parse(text);
            var beastType = document.RootElement.GetProperty("VarTable").GetProperty("value").EnumerateArray()
                .Single(variable => variable.GetProperty("Name").GetProperty("value").GetString() == "BEAST_TYPE")
                .GetProperty("Value").GetProperty("value").GetInt32();
            var appearance = document.RootElement.GetProperty("Appearance_Type").GetProperty("value").GetInt32();

            if (!result.TryGetValue((BeastType)beastType, out var appearances))
                result[(BeastType)beastType] = appearances = new HashSet<int>();
            appearances.Add(appearance);
        }

        result.Should().NotBeEmpty("the wild blueprints must be inspected");
        return result;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
