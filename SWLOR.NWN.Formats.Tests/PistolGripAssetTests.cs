using System.Numerics;
using System.Text.RegularExpressions;
using Nwn.Formats.NativeModels;
using NUnit.Framework;

namespace SWLOR.NWN.Formats.Tests;

public sealed class PistolGripAssetTests
{
    /// <summary>
    /// Barrel-axis length in centimetres of every selectable pistol as players know it. A grip refit moves a gun in
    /// the hand; it never resizes one.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, float> LengthInCentimetres = new Dictionary<int, float>
    {
        [101] = 40.3f, [102] = 42.0f, [103] = 34.0f, [104] = 43.6f, [105] = 46.1f, [106] = 40.3f,
        [107] = 36.1f, [108] = 48.7f, [109] = 42.1f, [110] = 28.9f, [111] = 36.6f, [112] = 54.8f,
        [114] = 38.3f, [116] = 28.6f, [117] = 35.0f, [118] = 50.6f, [119] = 33.6f, [120] = 38.5f,
        [121] = 27.6f, [122] = 39.7f, [123] = 30.1f, [124] = 30.3f, [125] = 55.2f, [301] = 30.5f,
        [302] = 57.9f, [303] = 36.5f, [305] = 38.8f, [307] = 44.9f, [308] = 47.5f, [309] = 31.9f,
        [310] = 29.8f, [311] = 38.8f, [320] = 34.8f, [322] = 41.9f, [324] = 30.3f, [325] = 38.4f,
        [404] = 38.0f, [701] = 39.0f,
    };

    /// <summary>
    /// Where the approved seat puts the middle of each pistol's bounds, in millimetres from the weapon hook (X across
    /// the gun, Y up, Z back). Reseating a gun is a deliberate change that needs new client captures.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, Vector3> SeatInMillimetres = new Dictionary<int, Vector3>
    {
        [101] = new(0f, 59.6f, -159.2f), [102] = new(25.2f, 50.7f, -152f), [103] = new(-3.2f, 68.1f, -132.2f),
        [104] = new(0.1f, 77.5f, -183.5f), [105] = new(0f, 69.9f, -185.2f), [106] = new(-2f, 80.5f, -147.4f),
        [107] = new(7.9f, 49.1f, -145.6f), [108] = new(3.3f, 74.2f, -193.3f), [109] = new(-0.1f, 97.1f, -155.1f),
        [110] = new(0f, 47.2f, -86.5f), [111] = new(0f, 80.7f, -139.3f), [112] = new(7f, 78.4f, -226.1f),
        [114] = new(-11.6f, 78.4f, -149.2f), [116] = new(0.5f, 58.2f, -100.4f), [117] = new(1.2f, 85.2f, -68.7f),
        [118] = new(0f, 83f, -192.2f), [119] = new(17.3f, 70.6f, -76.2f), [120] = new(18.7f, 89.8f, -139f),
        [121] = new(-0.3f, 59.7f, -99.7f), [122] = new(-0.8f, 66.2f, -144.8f), [123] = new(0f, 38.5f, -99.3f),
        [124] = new(0f, 60.6f, -113.6f), [125] = new(-4.8f, 72.6f, -203.8f), [301] = new(0f, 73.7f, -89.2f),
        [302] = new(10.2f, 86.6f, -197.3f), [303] = new(0f, 73.4f, -137.9f), [305] = new(7.2f, 54.2f, -159.3f),
        [307] = new(29.2f, 63.6f, -186f), [308] = new(0f, 92.5f, -139.3f), [309] = new(0f, 65.1f, -95.3f),
        [310] = new(-0.2f, 53.3f, -84.9f), [311] = new(0.1f, 69.2f, -152.8f), [320] = new(0f, 64.9f, -129.7f),
        [322] = new(0f, 60.6f, -171.7f), [324] = new(0f, 62.2f, -114f), [325] = new(-3f, 65.6f, -144.2f),
        [404] = new(0f, 68.5f, -158.6f), [701] = new(30f, 68f, -126f),
    };

    private static string Root
    {
        get
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
                directory = directory.Parent;
            return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
        }
    }

    private static IEnumerable<int> CatalogParts()
    {
        var path = Path.Combine(Root, "SWLOR.Game.Server/Feature/AppearanceDefinition/ItemAppearance/PistolAppearanceDefinition.cs");
        var text = Regex.Replace(File.ReadAllText(path), @"//[^\n]*", "");
        var middle = Regex.Match(text, @"MiddleParts.*?\{(.*?)\};", RegexOptions.Singleline);
        Assert.That(middle.Success, Is.True, "The selectable pistol catalog must be readable.");
        return Regex.Matches(middle.Groups[1].Value, @"\b\d+\b").Select(match => int.Parse(match.Value));
    }

    [Test]
    public void EverySelectablePistolHasCompiledFiniteGeometry()
    {
        foreach (var part in CatalogParts())
        {
            var (data, model) = Read(part);
            Assert.That(BitConverter.ToUInt32(data, 0), Is.Zero, $"Part #{part} must ship compiled.");
            var meshes = model.GetMeshNodes().Where(mesh => mesh.Render).ToArray();
            Assert.That(meshes, Is.Not.Empty, $"Part #{part} must contain visible geometry.");
            Assert.That(meshes.Any(mesh => mesh.Vertices.Length > 0 && mesh.Faces.Length > 0), Is.True,
                $"Part #{part} must contain rendered vertices and faces.");
            var worldVertices = new List<Vector3>();
            var hasVisibleTriangle = false;
            foreach (var mesh in meshes)
            {
                Assert.That(mesh.Vertices.All(Finite), Is.True, $"Part #{part}/{mesh.Name} positions");
                var transform = World(mesh);
                var transformed = mesh.Vertices.Select(vertex => Vector3.Transform(vertex, transform)).ToArray();
                Assert.That(transformed.All(Finite), Is.True, $"Part #{part}/{mesh.Name} transformed positions");
                worldVertices.AddRange(transformed);
                Assert.That(mesh.Normals.All(Finite), Is.True, $"Part #{part}/{mesh.Name} normals");
                Assert.That(mesh.TextureCoordinates.All(uv => float.IsFinite(uv.X) && float.IsFinite(uv.Y)),
                    Is.True, $"Part #{part}/{mesh.Name} UVs");
                foreach (var face in mesh.Faces)
                {
                    Assert.That(new[] { face.VertexIndex0, face.VertexIndex1, face.VertexIndex2 },
                        Is.All.InRange(0, mesh.Vertices.Length - 1), $"Part #{part}/{mesh.Name} face");
                    var edge1 = transformed[face.VertexIndex1] - transformed[face.VertexIndex0];
                    var edge2 = transformed[face.VertexIndex2] - transformed[face.VertexIndex0];
                    hasVisibleTriangle |= Vector3.Cross(edge1, edge2).LengthSquared() > 0;
                }
            }
            Assert.That(hasVisibleTriangle, Is.True, $"Part #{part} must contain a nonzero-area rendered triangle.");
            Assert.That(worldVertices.Any(vertex => vertex != worldVertices[0]), Is.True,
                $"Part #{part} transforms must preserve visible geometry.");
        }
    }

    [Test]
    public void EverySelectablePistolKeepsItsFullSize()
    {
        Assert.That(LengthInCentimetres.Keys, Is.EquivalentTo(CatalogParts()),
            "Record the approved length of a pistol added to the catalog.");
        Assert.Multiple(() =>
        {
            foreach (var (part, expected) in LengthInCentimetres)
            {
                var depths = Triangles(Read(part).Model).SelectMany(triangle => triangle).Select(point => point.Z).ToArray();
                Assert.That((depths.Max() - depths.Min()) * 100, Is.EqualTo(expected).Within(0.1f), $"Part #{part} length in cm");
            }
        });
    }

    [Test]
    public void EverySelectablePistolStaysOnItsApprovedSeat()
    {
        Assert.That(SeatInMillimetres.Keys, Is.EquivalentTo(CatalogParts()),
            "Record the approved seat of a pistol added to the catalog.");
        Assert.Multiple(() =>
        {
            foreach (var (part, expected) in SeatInMillimetres)
            {
                var points = Triangles(Read(part).Model).SelectMany(triangle => triangle).ToArray();
                var middle = (points.Aggregate(Vector3.Min) + points.Aggregate(Vector3.Max)) * 500;
                Assert.That(Vector3.Distance(middle, expected), Is.LessThan(1f),
                    $"Part #{part} sits at {middle}, not at its approved {expected} mm");
            }
        });
    }

    [Test]
    public void EverySelectablePistolHandleRestsInTheReferenceFist()
    {
        // The male human fist closes around weapon-space Z -45 to 80 mm, 30 mm to either side of the hook. At the
        // height of the middle finger (5 mm) the handle must have a front and a back face in there.
        const float height = 0.005f;
        Assert.Multiple(() =>
        {
            foreach (var part in CatalogParts())
            {
                var depths = Triangles(Read(part).Model).SelectMany(triangle => Crossings(triangle, height))
                    .Where(point => MathF.Abs(point.X) < 0.03f).Select(point => point.Z).ToArray();
                Assert.That(depths.Any(depth => depth is > -0.045f and < 0.005f), Is.True, $"Part #{part} handle front");
                Assert.That(depths.Any(depth => depth is > 0.005f and < 0.08f), Is.True, $"Part #{part} handle back");
            }
        });
    }

    [Test]
    public void PistolAnimationsKeepTheGunSeated()
    {
        foreach (var part in CatalogParts())
        {
            var model = Read(part).Model;
            foreach (var animation in model.Animations.Where(animation => animation.GeometryRoot != null))
            foreach (var key in animation.GeometryRoot!.PositionValues)
                Assert.That(Vector3.Distance(key, model.GeometryRoot!.Position), Is.LessThan(0.0001f),
                    $"Part #{part}/{animation.Name} must key the root where the gun is seated.");
        }
    }

    private static IEnumerable<Vector3[]> Triangles(MdlModel model)
    {
        foreach (var mesh in model.GetMeshNodes().Where(mesh => mesh.Render))
        {
            var transform = World(mesh);
            var points = mesh.Vertices.Select(vertex => Vector3.Transform(vertex, transform)).ToArray();
            foreach (var face in mesh.Faces)
                yield return [points[face.VertexIndex0], points[face.VertexIndex1], points[face.VertexIndex2]];
        }
    }

    private static IEnumerable<Vector3> Crossings(Vector3[] triangle, float height)
    {
        for (var index = 0; index < 3; index++)
        {
            var (from, to) = (triangle[index], triangle[(index + 1) % 3]);
            if (from.Y > height != to.Y > height)
                yield return Vector3.Lerp(from, to, (height - from.Y) / (to.Y - from.Y));
        }
    }

    private static (byte[] Data, MdlModel Model) Read(int part)
    {
        var slot = part % 100 * 10 + part / 100;
        var path = Path.Combine(Root, $"SWLOR_Haks/sw_weapon/wbwsh_m_{slot:000}.mdl");
        if (!Directory.Exists(Path.GetDirectoryName(path)))
            Assert.Ignore("Initialize the SWLOR_Haks sw_weapon folder to audit pistol assets.");
        var data = File.ReadAllBytes(path);
        return (data, new MdlReader().Parse(data));
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static Matrix4x4 World(MdlNode node)
    {
        var local = Matrix4x4.CreateScale(node.Scale) * Matrix4x4.CreateFromQuaternion(node.Orientation) *
                    Matrix4x4.CreateTranslation(node.Position);
        return node.Parent == null ? local : local * World(node.Parent);
    }
}
