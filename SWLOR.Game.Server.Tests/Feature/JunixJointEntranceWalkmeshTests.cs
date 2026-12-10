using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.NWN.Formats.TwoDA;

namespace SWLOR.Game.Server.Tests.Feature;

public class JunixJointEntranceWalkmeshTests
{
    // A visual transform turns only the drawn model. The engine places a placeable's
    // walkmesh by its Bearing alone, so a model with a PWK that is turned through its
    // visual transform blocks ground where nothing is drawn. The entrance arches were
    // turned that way and their walkmesh closed off the street door from inside.
    [Test]
    public void PlaceablesWithAWalkmesh_TurnThroughBearingNotTheirVisualTransform()
    {
        var root = FindRoot();
        var walkmeshModels = Directory.EnumerateFiles(Path.Combine(root, "SWLOR_Haks"), "*.pwk", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        walkmeshModels.Should().NotBeEmpty("the HAK sources must be checked out");
        var appearances = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da"));

        using var area = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "Module", "git", "tat_anc_junix.git.json"), Encoding.Latin1));
        var offenders = new List<string>();
        foreach (var placeable in Value(area.RootElement, "Placeable List").EnumerateArray())
        {
            if (!placeable.TryGetProperty("VisTransformList", out var transforms))
                continue;
            if (transforms.ValueKind == JsonValueKind.Object)
                transforms = transforms.GetProperty("value");

            var model = appearances.GetValue(Value(placeable, "Appearance").GetInt32(), "ModelName");
            if (model == null || !walkmeshModels.Contains(model))
                continue;

            foreach (var transform in transforms.EnumerateArray())
            {
                foreach (var axis in new[] { "RotateX", "RotateY", "RotateZ" })
                {
                    if (!transform.TryGetProperty(axis, out var rotation))
                        continue;
                    var degrees = rotation.GetProperty("value").GetProperty("ValueTo").GetProperty("value").GetDouble();
                    if (Math.Abs(degrees) > 0.01)
                        offenders.Add($"{Value(placeable, "TemplateResRef").GetString()} ({model}) at " +
                                      $"{Value(placeable, "X").GetDouble():0.00},{Value(placeable, "Y").GetDouble():0.00}: {axis} {degrees}");
                }
            }
        }

        offenders.Should().BeEmpty("a placeable whose model ships a walkmesh must be turned with Bearing so its collision matches what players see");
    }

    private static JsonElement Value(JsonElement element, string field) => element.GetProperty(field).GetProperty("value");

    private static string FindRoot()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        return root?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
