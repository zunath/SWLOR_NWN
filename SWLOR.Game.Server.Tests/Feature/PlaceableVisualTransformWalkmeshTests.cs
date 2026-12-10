using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.NWN.Formats.TwoDA;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// A visual transform (VisTransformList) changes only what is drawn. The engine places a placeable's
/// walkmesh (PWK) by its position, Bearing and model alone, so a walkmesh model that is turned, scaled,
/// tilted or moved through its visual transform collides where nothing is drawn. The Junix's Joint
/// entrance arches were turned that way and closed off the street door.
///
/// This audit finds every placement whose collision at body height reaches more than half a metre past
/// its drawn shape. Each one must be listed in the reviewed fixture with the reason it does not block a
/// path players use; a new one fails until it is fixed (turn it with Bearing) or reviewed. Tilted
/// placements (RotateY/RotateZ) are always listed: their collision stays upright.
/// </summary>
public class PlaceableVisualTransformWalkmeshTests
{
    private const float Tolerance = .5f;
    private static readonly float[] BodyHeights = { .5f, 1f, 1.5f };

    [Test]
    public void PlaceableWalkmeshes_MatchWhatIsDrawnOrAreReviewed()
    {
        var root = FindRoot();
        var meshes = Directory.EnumerateFiles(Path.Combine(root, "SWLOR_Haks"), "*.pwk", SearchOption.AllDirectories)
            .GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key!, g => g.First(), StringComparer.OrdinalIgnoreCase);
        meshes.Should().NotBeEmpty("the HAK sources must be checked out");
        var appearances = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da"));
        var surfaces = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "surfacemat.2da"));
        var reviewed = ReadReviewed(root);
        var collisionCache = new Dictionary<string, List<Vector3[]>>(StringComparer.OrdinalIgnoreCase);

        var unreviewed = new List<string>();
        var flagged = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Module", "git"), "*.git.json").Order())
        {
            var area = Path.GetFileName(file)[..^".git.json".Length];
            using var git = JsonDocument.Parse(File.ReadAllText(file, Encoding.Latin1));
            if (!git.RootElement.TryGetProperty("Placeable List", out var list))
                continue;

            foreach (var placeable in list.GetProperty("value").EnumerateArray())
            {
                var transform = ReadVisualTransform(placeable);
                if (transform == null)
                    continue;
                var model = appearances.GetValue((int)Number(placeable, "Appearance"), "ModelName");
                if (model == null || !meshes.TryGetValue(model, out var mesh))
                    continue;
                if (!collisionCache.TryGetValue(model, out var triangles))
                    collisionCache[model] = triangles = ReadBlockingTriangles(mesh, surfaces);

                var protrusion = Protrusion(placeable, transform, triangles);
                if (protrusion <= Tolerance)
                    continue;

                var key = Key(area, Text(placeable, "TemplateResRef"), Number(placeable, "X"), Number(placeable, "Y"));
                flagged.Add(key);
                if (!reviewed.Contains(key))
                    unreviewed.Add($"{key},{model},{Describe(transform)},{(float.IsPositiveInfinity(protrusion) ? "tilted" : protrusion.ToString("0.0", CultureInfo.InvariantCulture) + " m")}");
            }
        }

        // A fix landing in another branch makes its row stale; list stale rows without failing so that
        // branches can merge in either order.
        foreach (var stale in reviewed.Where(r => !flagged.Contains(r)))
            TestContext.Out.WriteLine($"No longer needs review (remove from the fixture): {stale}");
        unreviewed.Should().BeEmpty(
            "a placeable whose model ships a walkmesh must be turned with Bearing, and a scaled, tilted or moved one must be checked not to block a path " +
            "(door or transition approach, corridor, NPC, station) and added to Fixtures/PlaceableWalkmesh/VisualTransformReviewed.csv:" +
            Environment.NewLine + string.Join(Environment.NewLine, unreviewed));
    }

    // Collision is sliced at body height above the drawn base (Z plus TranslateZ, so a placement sunk
    // below the floor and lifted back up visually collides underground). Returns how far the collision
    // reaches past the drawn shape, or infinity when the drawn shape is tilted.
    private static float Protrusion(JsonElement placeable, Dictionary<string, float> transform, List<Vector3[]> triangles)
    {
        var bearing = Number(placeable, "Bearing");
        var position = new Vector3(Number(placeable, "X"), Number(placeable, "Y"), Number(placeable, "Z"));
        var baseHeight = position.Z + Get(transform, "TranslateZ", 0);
        var placement = Matrix4x4.CreateRotationZ(bearing) * Matrix4x4.CreateTranslation(position);
        var collision = Slice(triangles, placement, baseHeight);
        if (collision.Count == 0)
            return 0;
        if (Tilt(Get(transform, "RotateY", 0)) > 1 || Tilt(Get(transform, "RotateZ", 0)) > 1)
            return float.PositiveInfinity;

        // RotateX turns the drawn model about the vertical axis, like Bearing. The translation is tried in
        // both the object's and the world's frame; the smaller mismatch counts.
        var shape = Matrix4x4.CreateScale(Get(transform, "ScaleX", 1), Get(transform, "ScaleY", 1), Get(transform, "ScaleZ", 1))
            * Matrix4x4.CreateRotationZ(Get(transform, "RotateX", 0) * MathF.PI / 180);
        var translation = new Vector3(Get(transform, "TranslateX", 0), Get(transform, "TranslateY", 0), Get(transform, "TranslateZ", 0));
        var best = float.PositiveInfinity;
        foreach (var drawnPlacement in new[]
                 {
                     shape * Matrix4x4.CreateTranslation(translation) * placement,
                     shape * placement * Matrix4x4.CreateTranslation(translation),
                 })
        {
            var drawn = Slice(triangles, drawnPlacement, baseHeight);
            if (drawn.Count == 0)
                continue;
            var grid = drawn.GroupBy(p => Cell(p)).ToDictionary(g => g.Key, g => g.ToArray());
            var worst = 0f;
            foreach (var point in collision)
            {
                worst = MathF.Max(worst, Nearest(grid, point));
                if (worst >= best)
                    break;
            }
            best = MathF.Min(best, worst);
        }
        return best;
    }

    private static float Nearest(Dictionary<(int, int), Vector2[]> grid, Vector2 point)
    {
        var (ci, cj) = Cell(point);
        var nearest = float.PositiveInfinity;
        for (var ring = 0; ring <= 40; ring++)
        {
            for (var i = ci - ring; i <= ci + ring; i++)
            for (var j = cj - ring; j <= cj + ring; j++)
            {
                if (Math.Max(Math.Abs(i - ci), Math.Abs(j - cj)) != ring || !grid.TryGetValue((i, j), out var points))
                    continue;
                foreach (var p in points)
                    nearest = MathF.Min(nearest, Vector2.Distance(p, point));
            }
            // A point found in this ring can be beaten by one at most one cell further out.
            if (nearest <= ring * Tolerance)
                return nearest;
        }
        return nearest;
    }

    private static (int, int) Cell(Vector2 p) => ((int)MathF.Floor(p.X / Tolerance), (int)MathF.Floor(p.Y / Tolerance));

    private static List<Vector2> Slice(List<Vector3[]> triangles, Matrix4x4 placement, float baseHeight)
    {
        var points = new List<Vector2>();
        foreach (var local in triangles)
        {
            var t = local.Select(v => Vector3.Transform(v, placement)).ToArray();
            foreach (var height in BodyHeights.Select(h => baseHeight + h))
            {
                var crossings = new List<Vector3>();
                for (var e = 0; e < 3; e++)
                {
                    var a = t[e]; var b = t[(e + 1) % 3];
                    if (a.Z - height < 0 != b.Z - height < 0)
                        crossings.Add(Vector3.Lerp(a, b, (height - a.Z) / (b.Z - a.Z)));
                }
                if (crossings.Count != 2)
                    continue;
                var steps = (int)(Vector2.Distance(new(crossings[0].X, crossings[0].Y), new(crossings[1].X, crossings[1].Y)) / .1f) + 2;
                for (var s = 0; s < steps; s++)
                {
                    var p = Vector3.Lerp(crossings[0], crossings[1], s / (float)(steps - 1));
                    points.Add(new Vector2(p.X, p.Y));
                }
            }
        }
        return points;
    }

    // Faces with a walkable surface are floors the placeable adds, not collision.
    private static List<Vector3[]> ReadBlockingTriangles(string file, TwoDAFile surfaces)
    {
        var result = new List<Vector3[]>();
        foreach (Match node in Regex.Matches(File.ReadAllText(file, Encoding.Latin1), @"(?is)node\s+(?:trimesh|aabb)\s+\S+\s+(.*?)endnode"))
        {
            var lines = node.Groups[1].Value.Split('\n').Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(l => l.Length > 0).ToArray();
            var vi = Array.FindIndex(lines, l => l[0].Equals("verts", StringComparison.OrdinalIgnoreCase));
            var fi = Array.FindIndex(lines, l => l[0].Equals("faces", StringComparison.OrdinalIgnoreCase));
            if (vi < 0 || fi < 0)
                continue;
            var position = lines.FirstOrDefault(l => l[0] == "position")?.Skip(1).Select(Parse).ToArray() ?? new float[3];
            var orientation = lines.FirstOrDefault(l => l[0] == "orientation")?.Skip(1).Select(Parse).ToArray() ?? new float[4];
            var axis = new Vector3(orientation[0], orientation[1], orientation[2]);
            var rotation = MathF.Abs(orientation[3]) < .00001f || axis == Vector3.Zero
                ? Quaternion.Identity
                : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), orientation[3]);
            var transform = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position[0], position[1], position[2]);
            var vertices = lines.Skip(vi + 1).Take(int.Parse(lines[vi][1]))
                .Select(l => Vector3.Transform(new Vector3(Parse(l[0]), Parse(l[1]), Parse(l[2])), transform)).ToArray();
            foreach (var face in lines.Skip(fi + 1).Take(int.Parse(lines[fi][1])))
            {
                var material = face.Length > 7 ? int.Parse(face[7]) : 0;
                if (surfaces.GetValue(material, "Walk") != "1")
                    result.Add(face.Take(3).Select(i => vertices[int.Parse(i)]).ToArray());
            }
        }
        return result;
    }

    private static Dictionary<string, float>? ReadVisualTransform(JsonElement placeable)
    {
        if (!placeable.TryGetProperty("VisTransformList", out var transforms))
            return null;
        if (transforms.ValueKind == JsonValueKind.Object)
            transforms = transforms.GetProperty("value");

        var values = new Dictionary<string, float>();
        foreach (var entry in transforms.EnumerateArray())
        {
            if (entry.TryGetProperty("Scope", out var scope) && scope.GetProperty("value").GetInt32() != 0)
                continue;
            foreach (var name in new[] { "RotateX", "RotateY", "RotateZ", "ScaleX", "ScaleY", "ScaleZ", "TranslateX", "TranslateY", "TranslateZ" })
                if (entry.TryGetProperty(name, out var value))
                    values[name] = value.GetProperty("value").GetProperty("ValueTo").GetProperty("value").GetSingle();
        }
        return values;
    }

    private static string Describe(Dictionary<string, float> transform) => string.Join(" ", transform
        .Where(t => t.Key.StartsWith("Scale") ? MathF.Abs(t.Value - 1) > .001f : MathF.Abs(t.Value) > .001f)
        .Select(t => $"{t.Key}={t.Value.ToString("0.###", CultureInfo.InvariantCulture)}"));

    private static HashSet<string> ReadReviewed(string root)
    {
        var fixture = Path.Combine(root, "SWLOR.Game.Server.Tests", "Fixtures", "PlaceableWalkmesh", "VisualTransformReviewed.csv");
        var entries = File.ReadLines(fixture).Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Split(',')).ToList();
        entries.Should().OnlyContain(f => f.Length == 7 && f[6].Length > 0, "every reviewed placement states why it does not block players");
        return entries.Select(f => Key(f[0], f[1], Parse(f[2]), Parse(f[3]))).ToHashSet();
    }

    private static string Key(string area, string resref, float x, float y) =>
        string.Create(CultureInfo.InvariantCulture, $"{area},{resref},{x:0.00},{y:0.00}");

    private static float Tilt(float degrees)
    {
        var a = Math.Abs(degrees % 360);
        return Math.Min(a, 360 - a);
    }

    private static float Get(Dictionary<string, float> transform, string name, float fallback) =>
        transform.TryGetValue(name, out var value) ? value : fallback;

    private static string Text(JsonElement o, string name) => o.GetProperty(name).GetProperty("value").GetString()!;
    private static float Number(JsonElement o, string name) => o.GetProperty(name).GetProperty("value").GetSingle();
    private static float Parse(string value) => float.Parse(value, CultureInfo.InvariantCulture);

    private static string FindRoot()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        return root?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
