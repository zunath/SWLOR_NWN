using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanResidentPatrolOwnershipTests
{
    [TestCase("es_gc_captain")]
    [TestCase("es_gc_sentry")]
    [TestCase("es_gc_patrol1")]
    [TestCase("es_gc_patrol2")]
    [TestCase("es_gc_ivara")]
    [TestCase("es_gc_kesh")]
    [TestCase("es_gc_mera")]
    [TestCase("es_gc_venn")]
    [TestCase("es_mg_tali")]
    [TestCase("es_oq_cerin")]
    public void BlueprintDoesNotOptIntoTheOldQuarterStreetPatrol(string resref)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;

        var path = Path.Combine(root!.FullName, "Module", "utc", $"{resref}.utc.json");
        using var blueprint = JsonDocument.Parse(File.ReadAllText(path, Encoding.Latin1));
        var locals = blueprint.RootElement.GetProperty("VarTable").GetProperty("value").EnumerateArray()
            .Select(variable => variable.GetProperty("Name").GetProperty("value").GetString());

        locals.Should().NotContain("ESHAN_PATROL_ROUTE").And.NotContain("ESHAN_PATROL_PAUSE_SECONDS",
            "Citadel residents use their schedule controller, and Cerin stays in the shop");
    }
}
