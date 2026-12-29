using System.IO;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.BeastMasteryService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class ChirodactylAppearanceTests
{
    // Players compare the incubated juvenile with the Dathomir boss; both must use the boss's giant bat model.
    [Test]
    public void JuvenileChirodactyl_UsesTheBossAppearanceRow()
    {
        using var boss = ReadUtc("vdathchirodac");
        var bossAppearance = boss.RootElement.GetProperty("Appearance_Type").GetProperty("value").GetInt32();
        bossAppearance.Should().Be((int)AppearanceType.SWLORChirodactylBoss);

        var juvenile = BeastDefinitionCatalog.All[BeastType.JuvenileChirodactyl];
        ((int)juvenile.Appearance).Should().Be(bossAppearance);
        juvenile.AppearanceScale.Should().BeInRange(0.1f, 0.99f, "the juvenile stays smaller than the boss");
    }

    private static JsonDocument ReadUtc(string resref)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Module")))
            root = root.Parent;
        if (root == null)
            throw new DirectoryNotFoundException("Repository root not found.");

        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "utc", resref + ".utc.json")));
    }
}
