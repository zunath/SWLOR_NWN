using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.NWN.Formats.TwoDA;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// A visual transform (VisTransformList) turns only the drawn model. The engine places a placeable's walkmesh
/// (PWK) by its position, Bearing and model alone, so a walkmesh model turned about the vertical axis through
/// its visual transform (RotateX) collides where nothing is drawn. The Junix's Joint entrance arches were turned
/// that way and closed off the street door (#3751). Turning with Bearing instead looks the same and moves the
/// collision with the model, so every area is held to it. Tilts (RotateY, RotateZ) cannot move into Bearing and
/// are not checked here.
/// </summary>
public class PlaceableVisualTransformWalkmeshTests
{
    [Test]
    public void PlaceablesWithAWalkmesh_TurnAboutTheVerticalAxisWithBearing()
    {
        var root = FindRoot();
        var walkmeshModels = Directory.EnumerateFiles(Path.Combine(root, "SWLOR_Haks"), "*.pwk", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        walkmeshModels.Should().NotBeEmpty("the HAK sources must be checked out");
        var appearances = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da"));

        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Module", "git"), "*.git.json").Order())
        {
            using var git = JsonDocument.Parse(File.ReadAllText(file, Encoding.Latin1));
            if (!git.RootElement.TryGetProperty("Placeable List", out var list))
                continue;

            foreach (var placeable in Value(list).EnumerateArray())
            {
                var turn = ReadYaw(placeable);
                if (turn == null)
                    continue;
                var model = appearances.GetValue(Value(placeable, "Appearance").GetInt32(), "ModelName");
                if (model == null || !walkmeshModels.Contains(model))
                    continue;

                offenders.Add($"{Path.GetFileName(file)[..^".git.json".Length]}: {Value(placeable, "TemplateResRef").GetString()} ({model}) at " +
                              $"{Value(placeable, "X").GetDouble():0.00},{Value(placeable, "Y").GetDouble():0.00}: RotateX {turn}");
            }
        }

        offenders.Should().BeEmpty("a placeable whose model ships a walkmesh must be turned with Bearing so its collision matches what players see");
    }

    // The RotateX of an upright placement, when it turns the model at all; null otherwise.
    private static double? ReadYaw(JsonElement placeable)
    {
        if (!placeable.TryGetProperty("VisTransformList", out var transforms))
            return null;
        if (transforms.ValueKind == JsonValueKind.Object)
            transforms = Value(transforms);

        var rotation = new Dictionary<string, double>();
        foreach (var entry in transforms.EnumerateArray())
        {
            if (entry.TryGetProperty("Scope", out var scope) && Value(scope).GetInt32() != 0)
                continue;
            foreach (var axis in new[] { "RotateX", "RotateY", "RotateZ" })
                if (entry.TryGetProperty(axis, out var value))
                    rotation[axis] = Value(value).GetProperty("ValueTo").GetProperty("value").GetDouble();
        }

        bool Turns(string axis) => rotation.TryGetValue(axis, out var degrees) && Math.Abs(degrees % 360) is > 0.01 and < 359.99;
        return Turns("RotateX") && !Turns("RotateY") && !Turns("RotateZ") ? rotation["RotateX"] : null;
    }

    private static JsonElement Value(JsonElement element) => element.GetProperty("value");
    private static JsonElement Value(JsonElement element, string field) => Value(element.GetProperty(field));

    private static string FindRoot()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        return root?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
