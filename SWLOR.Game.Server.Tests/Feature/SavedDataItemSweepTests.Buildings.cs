using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public partial class SavedDataItemSweepTests
{
    [Test]
    public void BuildingIcons_BlueprintsMatchDistinctNativeDdsResources()
    {
        var root = FindRepositoryRoot();
        foreach (var (resref, model) in BuildingIconMigration.Models)
        {
            using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Module", "uti", resref + ".uti.json")));
            foreach (var field in new[] { "ModelPart1", "xModelPart1" })
                blueprint.RootElement.GetProperty(field).GetProperty("value").GetInt32().Should().Be(model, resref);
        }
        var hashes = new HashSet<string>();
        foreach (var model in BuildingIconMigration.Models.Values.Distinct())
        {
            var path = Path.Combine(root, "SWLOR_Haks", "sw_item", $"iit_midmisc_{model:000}");
            var dds = File.ReadAllBytes(path + ".dds");
            dds.Should().HaveCount(128 + 4096);
            System.Text.Encoding.ASCII.GetString(dds, 84, 4).Should().Be("DXT5");
            (BitConverter.ToInt32(dds, 12), BitConverter.ToInt32(dds, 16)).Should().Be((64, 64));
            BitConverter.ToInt32(dds, 28).Should().Be(1);
            hashes.Add(Convert.ToHexString(SHA256.HashData(dds))).Should().BeTrue();
            var stub = File.ReadAllBytes(path + ".tga");
            stub.Should().HaveCount(18 + 8 * 8 * 4);
            stub[17].Should().Be(8);
        }
        hashes.Should().HaveCount(9);
    }
}
