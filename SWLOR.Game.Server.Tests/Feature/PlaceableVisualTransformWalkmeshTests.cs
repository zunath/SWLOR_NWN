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
/// This audit measures transform drift: it moves the walkmesh itself by the visual transform as a proxy
/// for the drawn shape, then finds every placement whose collision at body height reaches more than half a
/// metre past that proxy in the same body-height band. Body height is taken above both the placement's Z and the
/// drawn base (Z plus TranslateZ), since the floor is not known here. Each such placement must be listed in
/// the reviewed fixture, with its geometry and the reason it does not block a path players use; a new or
/// changed one fails until it is fixed (turn it with Bearing) or reviewed. A tilted placement (RotateY or
/// RotateZ) with collision at body height is always listed, because its collision stays upright.
/// </summary>
public class PlaceableVisualTransformWalkmeshTests
{
    private const float Tolerance = .5f;
    private const float Sample = .1f;
    private const float Epsilon = .0001f;
    private static readonly float[] BodyHeights = { .5f, 1f, 1.5f };
    private static readonly string[] TransformNames =
        { "RotateX", "RotateY", "RotateZ", "ScaleX", "ScaleY", "ScaleZ", "TranslateX", "TranslateY", "TranslateZ" };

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

                var position = new Vector3(Number(placeable, "X"), Number(placeable, "Y"), Number(placeable, "Z"));
                var bearing = Number(placeable, "Bearing");
                var (protrusion, finding) = Measure(triangles, position, bearing, transform);
                if (!Exceeds(protrusion))
                    continue;

                // The key holds the inspected geometry, so a moved, re-modelled or re-transformed placement
                // needs a fresh review. Identical stacked copies share one key and one review.
                var key = Key(area, Text(placeable, "TemplateResRef"), position, bearing, model, Describe(transform));
                flagged.Add(key);
                if (!reviewed.Contains(key))
                    unreviewed.Add($"{key}  ({finding})");
            }
        }

        // A fix landing in another branch makes its row stale; list stale rows without failing so that
        // branches can merge in either order.
        foreach (var stale in reviewed.Where(r => !flagged.Contains(r)))
            TestContext.Out.WriteLine($"No longer needs review (remove from the fixture): {stale}");
        unreviewed.Should().BeEmpty(
            "a placeable whose model ships a walkmesh must be turned with Bearing, and a scaled, tilted or moved one must be checked not to block a path " +
            "(door or transition approach, corridor, NPC, station) and added to Fixtures/PlaceableWalkmesh/VisualTransformReviewed.csv " +
            "(the walkmesh moved by the visual transform stands in for the drawn shape):" +
            Environment.NewLine + string.Join(Environment.NewLine, unreviewed));
    }

    // A one metre wide, two metre tall wall in the plane y = 0.
    private static readonly List<Vector3[]> Wall = new()
    {
        new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 2) },
        new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 2), new Vector3(0, 0, 2) },
    };

    [TestCase("TranslateY", .5f, false, TestName = "Drift of exactly half a metre is allowed")]
    [TestCase("TranslateY", .6f, true, TestName = "Drift just over half a metre is flagged")]
    [TestCase("RotateY", .5f, true, TestName = "Any tilt of a walkmesh at body height is flagged")]
    [TestCase("RotateY", .00005f, true, TestName = "A tilt too small to see is still a tilt")]
    [TestCase("RotateX", 360f, false, TestName = "A full turn is no turn")]
    public void Measure_FlagsDriftPastTheTolerance(string name, float value, bool flaggedExpected)
    {
        var (protrusion, _) = Measure(Wall, new Vector3(10, 10, 0), .7f, new Dictionary<string, float> { [name] = value });

        Exceeds(protrusion).Should().Be(flaggedExpected);
    }

    [Test]
    public void Key_ChangesWithAnyChangeToThePlacement()
    {
        var transform = new Dictionary<string, float> { ["ScaleX"] = 1.97993f };
        var key = Key("area", "resref", new Vector3(86.79557f, 27.4f, 10f), .29f, "Model", Describe(transform));

        Key("area", "resref", new Vector3(86.79557f, 27.4f, 10.004f), .29f, "Model", Describe(transform)).Should().NotBe(key);
        transform["RotateZ"] = .0005f;
        Key("area", "resref", new Vector3(86.79557f, 27.4f, 10f), .29f, "Model", Describe(transform)).Should().NotBe(key);
        key.Should().Be("area,resref,86.79557,27.4,10,0.29,model,ScaleX=1.97993");
    }

    [Test]
    public void Measure_TranslatesRelativeToTheFacing()
    {
        // A wall from local x 1 to 2, drawn at half scale and moved back out along its own length, stays
        // within 0.25 m of its collision. Turned 90 degrees, a world-axis move would put it 0.75 m off.
        var offsetWall = Wall.Select(t => t.Select(v => v + Vector3.UnitX).ToArray()).ToList();
        var transform = new Dictionary<string, float> { ["ScaleX"] = .5f, ["TranslateX"] = .75f };

        Measure(offsetWall, Vector3.Zero, MathF.PI / 2, transform).Protrusion.Should().BeApproximately(.25f, .01f);
    }

    [Test]
    public void Measure_ComparesGroundFootprintsInTheBodyHeightBand()
    {
        // Collision crosses only the 1 m slice; scaled by half, the drawn copy crosses only the 0.5 m slice,
        // over the same ground. Players see something where they collide, so it is not drift.
        var sliver = new List<Vector3[]> { new[] { new Vector3(0, 0, .875f), new Vector3(1, 0, .875f), new Vector3(0, 0, 1.125f) } };

        Measure(sliver, Vector3.Zero, 0, new Dictionary<string, float> { ["ScaleZ"] = .5f }).Protrusion.Should().Be(0);
    }

    [Test]
    public void Measure_FlagsATiltedPlacementWhoseCollisionEndsBelowTheLowestSample()
    {
        var kerb = Wall.Select(t => t.Select(v => v with { Z = v.Z * .15f }).ToArray()).ToList();

        Measure(kerb, Vector3.Zero, 0, new Dictionary<string, float> { ["RotateZ"] = 90 }).Finding.Should().Be("tilted");
    }

    [Test]
    public void Measure_FlagsCollisionWhereNothingIsDrawnInTheBodyHeightBand()
    {
        var sliver = new List<Vector3[]> { new[] { new Vector3(0, 0, .875f), new Vector3(1, 0, .875f), new Vector3(0, 0, 1.125f) } };

        Measure(sliver, Vector3.Zero, 0, new Dictionary<string, float> { ["ScaleZ"] = .2f }).Finding.Should().Be("nothing drawn at body height");
    }

    [Test]
    public void Measure_IncludesFacesLevelWithABodyHeight()
    {
        var tableTop = new List<Vector3[]> { new[] { new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(0, 1, 1) } };

        Measure(tableTop, Vector3.Zero, 0, new Dictionary<string, float> { ["TranslateX"] = 2 }).Protrusion.Should().BeApproximately(2, .01f);
    }

    [TestCase(-10f, 10f, TestName = "A placement sunk and lifted back visually is checked at its own height too")]
    [TestCase(0f, 5f, TestName = "A placement lifted visually is checked where its collision stays")]
    public void Measure_ChecksBodyHeightAboveThePlacementAndTheDrawnBase(float z, float translateZ)
    {
        var lifted = new Dictionary<string, float> { ["TranslateZ"] = translateZ };

        Measure(Wall, new Vector3(0, 0, z), 0, lifted).Finding.Should().Be("nothing drawn at body height");
    }

    // True when any triangle, placed, has a part between the two heights.
    private static bool Reaches(List<Vector3[]> triangles, Matrix4x4 placement, float bottom, float top) =>
        triangles.Any(t =>
        {
            var heights = t.Select(v => Vector3.Transform(v, placement).Z).ToArray();
            return heights.Max() >= bottom && heights.Min() <= top;
        });

    // Returns how far the collision reaches past the drawn proxy in the body-height band. Infinity means the
    // proxy is tilted or draws nothing in a band where there is collision.
    private static (float Protrusion, string Finding) Measure(
        List<Vector3[]> triangles, Vector3 position, float bearing, Dictionary<string, float> transform)
    {
        var placement = Matrix4x4.CreateRotationZ(bearing) * Matrix4x4.CreateTranslation(position);
        // RotateX turns the drawn model about the vertical axis, like Bearing; translations follow the facing.
        var drawnPlacement = Matrix4x4.CreateScale(Get(transform, "ScaleX", 1), Get(transform, "ScaleY", 1), Get(transform, "ScaleZ", 1))
            * Matrix4x4.CreateRotationZ(Get(transform, "RotateX", 0) * MathF.PI / 180)
            * Matrix4x4.CreateTranslation(Get(transform, "TranslateX", 0), Get(transform, "TranslateY", 0), Get(transform, "TranslateZ", 0))
            * placement;
        var tilted = Angle(Get(transform, "RotateY", 0)) != 0 || Angle(Get(transform, "RotateZ", 0)) != 0;

        var references = new List<float> { position.Z };
        if (Get(transform, "TranslateZ", 0) != 0)
            references.Add(position.Z + Get(transform, "TranslateZ", 0));

        var worst = 0f;
        var finding = "";
        // Compare ground footprints: collision anywhere in the body-height band against anything drawn in
        // the same band. Collision over ground where something is drawn, even lower, is not invisible.
        foreach (var reference in references)
        {
            // A tilted drawing is flagged whenever collision stands anywhere from the ground to the top of the
            // band, even below the lowest sampled height, because the drawing no longer shows where it is.
            if (tilted && Reaches(triangles, placement, reference, reference + BodyHeights.Max()))
                return (float.PositiveInfinity, "tilted");
            var collision = BodyHeights.SelectMany(h => Slice(triangles, placement, reference + h)).ToList();
            if (collision.Count == 0)
                continue;
            var drawn = BodyHeights.SelectMany(h => Slice(triangles, drawnPlacement, reference + h)).ToList();
            if (drawn.Count == 0)
                return (float.PositiveInfinity, "nothing drawn at body height");

            var grid = new Dictionary<(int, int), List<(Vector2, Vector2)>>();
            foreach (var segment in drawn)
            {
                var (i0, j0) = Cell(Vector2.Min(segment.Item1, segment.Item2));
                var (i1, j1) = Cell(Vector2.Max(segment.Item1, segment.Item2));
                for (var i = i0; i <= i1; i++)
                for (var j = j0; j <= j1; j++)
                {
                    if (!grid.TryGetValue((i, j), out var cell))
                        grid[(i, j)] = cell = new List<(Vector2, Vector2)>();
                    cell.Add(segment);
                }
            }
            foreach (var (a, b) in collision)
            {
                var steps = (int)MathF.Ceiling(Vector2.Distance(a, b) / Sample) + 1;
                for (var s = 0; s < steps; s++)
                {
                    var distance = Nearest(grid, Vector2.Lerp(a, b, steps == 1 ? 0 : s / (float)(steps - 1)));
                    if (distance > worst)
                    {
                        worst = distance;
                        finding = distance.ToString("0.0", CultureInfo.InvariantCulture) + " m past the drawn shape";
                    }
                }
            }
        }
        return (worst, finding);
    }

    // Allow float rounding at the boundary: exactly half a metre passes.
    private static bool Exceeds(float protrusion) => protrusion > Tolerance + .001f;

    private static float Nearest(Dictionary<(int, int), List<(Vector2, Vector2)>> grid, Vector2 point)
    {
        var (ci, cj) = Cell(point);
        var nearest = float.PositiveInfinity;
        for (var ring = 0; ring <= 60; ring++)
        {
            for (var i = ci - ring; i <= ci + ring; i++)
            for (var j = cj - ring; j <= cj + ring; j++)
            {
                if (Math.Max(Math.Abs(i - ci), Math.Abs(j - cj)) != ring || !grid.TryGetValue((i, j), out var segments))
                    continue;
                foreach (var (a, b) in segments)
                    nearest = MathF.Min(nearest, DistanceToSegment(point, a, b));
            }
            // Anything not yet seen lies in a cell at least `ring` cells away.
            if (nearest <= ring * Tolerance)
                return nearest;
        }
        return nearest;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var length = ab.LengthSquared();
        var t = length < Epsilon * Epsilon ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / length, 0, 1);
        return Vector2.Distance(p, a + ab * t);
    }

    private static (int, int) Cell(Vector2 p) => ((int)MathF.Floor(p.X / Tolerance), (int)MathF.Floor(p.Y / Tolerance));

    // The cross-section of the triangles at one height, as 2D segments. A face lying in the plane
    // contributes its edges.
    private static List<(Vector2, Vector2)> Slice(List<Vector3[]> triangles, Matrix4x4 placement, float height)
    {
        var segments = new List<(Vector2, Vector2)>();
        foreach (var local in triangles)
        {
            var t = local.Select(v => Vector3.Transform(v, placement)).ToArray();
            var d = t.Select(v => v.Z - height).ToArray();
            if (d.All(x => MathF.Abs(x) < Epsilon))
            {
                for (var e = 0; e < 3; e++)
                    segments.Add((Flat(t[e]), Flat(t[(e + 1) % 3])));
                continue;
            }

            var points = new List<Vector2>();
            for (var e = 0; e < 3; e++)
            {
                var (a, b) = (e, (e + 1) % 3);
                if (MathF.Abs(d[a]) < Epsilon)
                    points.Add(Flat(t[a]));
                else if (MathF.Abs(d[b]) >= Epsilon && d[a] < 0 != d[b] < 0)
                    points.Add(Flat(Vector3.Lerp(t[a], t[b], d[a] / (d[a] - d[b]))));
            }
            if (points.Count == 1)
                segments.Add((points[0], points[0]));
            else if (points.Count >= 2)
                segments.Add((points[0], points[1]));
        }
        return segments;
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Y);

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
            foreach (var name in TransformNames)
                if (entry.TryGetProperty(name, out var value))
                    values[name] = value.GetProperty("value").GetProperty("ValueTo").GetProperty("value").GetSingle();
        }
        return values;
    }

    // Every value that differs from no change at all is listed, written exactly (shortest round trip), so any
    // change to a placement gives it a new key.
    private static string Describe(Dictionary<string, float> transform) => string.Join(" ", TransformNames
        .Where(transform.ContainsKey)
        .Where(n => transform[n] != (n.StartsWith("Scale") ? 1 : 0))
        .Select(n => $"{n}={Exact(transform[n])}"));

    private static HashSet<string> ReadReviewed(string root)
    {
        var fixture = Path.Combine(root, "SWLOR.Game.Server.Tests", "Fixtures", "PlaceableWalkmesh", "VisualTransformReviewed.csv");
        var entries = File.ReadLines(fixture).Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Split(',')).ToList();
        entries.Should().OnlyContain(f => f.Length == 9 && !string.IsNullOrWhiteSpace(f[8]), "every reviewed placement states why it does not block players");
        return entries.Select(f => string.Join(",", f.Take(8))).ToHashSet();
    }

    private static string Key(string area, string resref, Vector3 position, float bearing, string model, string transform) =>
        $"{area},{resref},{Exact(position.X)},{Exact(position.Y)},{Exact(position.Z)},{Exact(bearing)},{model.ToLowerInvariant()},{transform}";

    private static string Exact(float value) => value.ToString(CultureInfo.InvariantCulture);

    private static float Angle(float degrees)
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
