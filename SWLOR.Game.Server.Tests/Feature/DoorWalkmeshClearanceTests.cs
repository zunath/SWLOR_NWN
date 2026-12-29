using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.NWN.Formats.TwoDA;

namespace SWLOR.Game.Server.Tests.Feature;

// Every door's walking lane must stay clear of placeable walkmeshes, which the engine places by position and Bearing only.
public class DoorWalkmeshClearanceTests
{
    private const float LaneHalfWidth = .5f;
    private const float LaneDepth = 1.8f;
    private const float WalkBandLow = .3f;
    private const float WalkBandHigh = 1.8f;

    // Crossings checked in the engine or client that do not stop players: area | door tag | door x,y | walkmesh models.
    private static readonly Dictionary<string, string> ReviewedCrossings = new()
    {
        ["moseis_dow_ca001 | por_rideau_005 | 86.13,98.50 | swc_bldg_b_tat09,swc_bldg_b_tat11"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 87.45,64.94 | swc_bldg_b_tat10"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 98.50,113.87 | swc_bldg_b_tat09"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 115.25,124.49 | swc_bldg_b_tat02"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 124.70,114.86 | swc_bldg_b_tat03"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 125.06,127.45 | swc_bldg_b_tat03"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 125.51,95.25 | swc_bldg_b_tat03,swc_bldg_b_tat08"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_ca001 | por_rideau_005 | 125.51,105.25 | swc_bldg_b_tat03"] = "Builder prefab chain (Mos Esper) that no player transition leads to.",
        ["moseis_dow_can | por_metal001 | 95.00,156.00 | swc_bldg_b_tat03"] = "Facade door in the Mos Esper prefab chain: it opens from the street, and behind it is the building.",
        ["na_ka_pref_scene | CastleDoor | 164.83,2.26 | phod_facility13b"] = "Builder prefab area that no transition leads to.",
        ["na_ka_pref_scene | CastleDoor | 164.83,9.20 | phod_facility13b"] = "Builder prefab area that no transition leads to.",
        ["na_ka_pref_scene | CastleDoor | 164.83,30.90 | phod_facility13b"] = "Builder prefab area that no transition leads to.",
        ["na_ka_pref_scene | CastleDoor | 164.83,37.77 | phod_facility13b"] = "Builder prefab area that no transition leads to.",
        ["narshadaar_promi | areatag_to_areanote | 85.00,212.70 | phod_dwho05"] = "Builder prefab area reached only from its own prefab casino.",
        ["prefabgridsnowy | CaveExit | 65.26,5.49 | swc_bld_bk_cor02"] = "Builder prefab area that no transition leads to.",
        ["pw_ar_sc_arki001 | _mdrn_dt_ship6 | 70.00,135.00 | daf_sw233"] = "The engine opens it and walks through from both sides.",
        ["veles_tradecon | concourse_closed_lift | 5.00,30.00 | aswtor_012,daf_sw207"] = "Plot lift locked to a key no one holds; it is meant to stay shut.",
        ["veles_tradecon | concourse_warehouse_door | 25.00,30.00 | aswtor_012"] = "The engine opens it and walks through from both sides.",
        ["viscaranwswamp | pw_sc_repubeng_gate | 293.00,189.35 | bhp_dkft3d"] = "The engine opens it and walks through from both sides.",
    };

    [Test]
    public void DoorLanes_StayClearOfPlaceableWalkmeshes()
    {
        var root = FindRoot();
        var meshes = Directory.EnumerateFiles(Path.Combine(root, "SWLOR_Haks"), "*.pwk", SearchOption.AllDirectories)
            .GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        meshes.Should().NotBeEmpty("the HAK sources must be checked out");
        var appearances = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da"));
        var nodes = new Dictionary<string, List<Vector3[][]>>(StringComparer.OrdinalIgnoreCase);

        var crossings = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Module", "git"), "*.git.json").Order())
        {
            using var git = JsonDocument.Parse(File.ReadAllText(file, Encoding.Latin1));
            if (!git.RootElement.TryGetProperty("Door List", out var doors) || !git.RootElement.TryGetProperty("Placeable List", out var placeables))
                continue;
            var area = Path.GetFileName(file)[..^".git.json".Length];
            var walkmeshPlaceables = Value(placeables).EnumerateArray()
                .Select(p => (Placeable: p, Model: appearances.GetValue(Value(p, "Appearance").GetInt32(), "ModelName")))
                .Where(p => p.Model != null && meshes.ContainsKey(p.Model))
                .ToList();
            if (walkmeshPlaceables.Count == 0)
                continue;

            using var are = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Module", "are", area + ".are.json"), Encoding.Latin1));
            var size = new Vector2(Value(are.RootElement, "Width").GetInt32(), Value(are.RootElement, "Height").GetInt32()) * 10f;

            foreach (var door in Value(doors).EnumerateArray())
            {
                // Scenery: locked, unbreakable, needing a key that does not exist, and leading nowhere.
                if (Value(door, "Locked").GetByte() != 0 && Value(door, "KeyRequired").GetByte() != 0 && Value(door, "Plot").GetByte() != 0
                    && string.IsNullOrEmpty(Text(door, "KeyName")) && string.IsNullOrEmpty(Text(door, "LinkedTo")))
                    continue;
                var doorPosition = new Vector3(Number(door, "X"), Number(door, "Y"), Number(door, "Z"));
                var bearing = Number(door, "Bearing");
                var toDoorFrame = Matrix4x4.CreateTranslation(-doorPosition) * Matrix4x4.CreateRotationZ(-bearing);
                var blockers = new[] { new SortedSet<string>(), new SortedSet<string>() };
                foreach (var (placeable, model) in walkmeshPlaceables)
                {
                    if (!nodes.TryGetValue(model!, out var local))
                        nodes[model!] = local = ReadNodes(meshes[model!]).ToList();
                    var reach = local.SelectMany(n => n).SelectMany(t => t).Select(v => new Vector2(v.X, v.Y).Length()).DefaultIfEmpty().Max();
                    if (Vector2.Distance(new Vector2(Number(placeable, "X"), Number(placeable, "Y")), new Vector2(doorPosition.X, doorPosition.Y)) > reach + LaneDepth + 1f)
                        continue;
                    var placement = Matrix4x4.CreateRotationZ(Number(placeable, "Bearing"))
                        * Matrix4x4.CreateTranslation(Number(placeable, "X"), Number(placeable, "Y"), Number(placeable, "Z"));
                    var inDoorFrame = local
                        .Select(n => n.Select(t => t.Select(v => Vector3.Transform(Vector3.Transform(v, placement), toDoorFrame)).ToArray()).ToList())
                        .ToList();
                    if (inDoorFrame.Any(n => BlocksLane(n, 0f, LaneDepth))) blockers[0].Add(model!.ToLowerInvariant());
                    if (inDoorFrame.Any(n => BlocksLane(n, -LaneDepth, 0f))) blockers[1].Add(model!.ToLowerInvariant());
                }

                // Faces leading out of the area are never walked on; a transition needs one clear face, any other door all of them.
                var faces = new[] { 1f, -1f }
                    .Select((side, i) => (Blockers: blockers[i], Point: new Vector2(doorPosition.X - MathF.Sin(bearing) * side, doorPosition.Y + MathF.Cos(bearing) * side)))
                    .Where(face => face.Point.X >= 0 && face.Point.Y >= 0 && face.Point.X <= size.X && face.Point.Y <= size.Y)
                    .ToList();
                var blocked = string.IsNullOrEmpty(Text(door, "LinkedTo"))
                    ? faces.Any(face => face.Blockers.Count > 0)
                    : faces.All(face => face.Blockers.Count > 0);
                if (blocked)
                    crossings.Add($"{area} | {Text(door, "Tag")} | {Coordinate(doorPosition.X)},{Coordinate(doorPosition.Y)} | {string.Join(",", faces.SelectMany(face => face.Blockers).Distinct().Order())}");
            }
        }

        string.Join(Environment.NewLine, crossings.Distinct().Except(ReviewedCrossings.Keys)).Should().BeEmpty(
            "a placeable walkmesh across a door's lane stops players reaching the door; move the door or the placeable, or check it in the client and list it as reviewed");
        string.Join(Environment.NewLine, ReviewedCrossings.Keys.Except(crossings)).Should().BeEmpty("a reviewed crossing that no longer exists should leave the list");
    }

    // In the door's frame (door along X, passage along Y): a face crosses the lane at walking height, or the lane lies inside the node's closed solid.
    private static bool BlocksLane(List<Vector3[]> node, float near, float far)
    {
        if (node.Any(t => CrossesLane(t, near, far)))
            return true;
        const float height = (WalkBandLow + WalkBandHigh) / 2f;
        for (var u = -LaneHalfWidth; u <= LaneHalfWidth + .001f; u += LaneHalfWidth / 2f)
        for (var v = near; v <= far + .001f; v += (far - near) / 6f)
        {
            int above = 0, below = 0;
            foreach (var t in node)
            {
                var z = HeightAt(t, new Vector2(u, v));
                if (z == null) continue;
                if (z > height) above++;
                else below++;
            }
            if (above % 2 == 1 && below % 2 == 1)
                return true;
        }
        return false;
    }

    private static float? HeightAt(Vector3[] t, Vector2 p)
    {
        var d = (t[1].X - t[0].X) * (t[2].Y - t[0].Y) - (t[1].Y - t[0].Y) * (t[2].X - t[0].X);
        if (Math.Abs(d) < 1e-6f) return null;
        var s = ((p.X - t[0].X) * (t[2].Y - t[0].Y) - (p.Y - t[0].Y) * (t[2].X - t[0].X)) / d;
        var r = ((t[1].X - t[0].X) * (p.Y - t[0].Y) - (t[1].Y - t[0].Y) * (p.X - t[0].X)) / d;
        if (s < 0 || r < 0 || s + r > 1) return null;
        return t[0].Z + s * (t[1].Z - t[0].Z) + r * (t[2].Z - t[0].Z);
    }

    // Clips the triangle to the lane's vertical prism, then checks the part inside it against the walking band.
    private static bool CrossesLane(Vector3[] triangle, float near, float far)
    {
        IEnumerable<Vector3> polygon = triangle;
        foreach (var (distance, edge) in new (Func<Vector3, float> Distance, float Edge)[]
                 {
                     (v => v.X, -LaneHalfWidth), (v => -v.X, -LaneHalfWidth), (v => v.Y, near), (v => -v.Y, -far),
                 })
        {
            var points = polygon.ToList();
            var kept = new List<Vector3>();
            for (var i = 0; i < points.Count; i++)
            {
                var (a, b) = (points[i], points[(i + 1) % points.Count]);
                var (da, db) = (distance(a) - edge, distance(b) - edge);
                if (da >= 0) kept.Add(a);
                if (da >= 0 != db >= 0) kept.Add(Vector3.Lerp(a, b, da / (da - db)));
            }
            polygon = kept;
        }

        var clipped = polygon.ToList();
        return clipped.Count > 0 && clipped.Max(v => v.Z) >= WalkBandLow && clipped.Min(v => v.Z) <= WalkBandHigh;
    }

    private static IEnumerable<Vector3[][]> ReadNodes(string file)
    {
        foreach (Match node in Regex.Matches(File.ReadAllText(file), @"(?is)node\s+trimesh\s+\S+\s+(.*?)endnode"))
        {
            var lines = node.Groups[1].Value.Split('\n').Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(l => l.Length > 0).ToArray();
            var vi = Array.FindIndex(lines, l => l[0] == "verts");
            var fi = Array.FindIndex(lines, l => l[0] == "faces");
            if (vi < 0 || fi < 0 || int.Parse(lines[vi][1]) == 0) continue;
            var position = lines.FirstOrDefault(l => l[0] == "position")?.Skip(1).Select(Parse).ToArray() ?? new float[3];
            var orientation = lines.FirstOrDefault(l => l[0] == "orientation")?.Skip(1).Select(Parse).ToArray() ?? new float[4];
            var axis = new Vector3(orientation[0], orientation[1], orientation[2]);
            var rotation = Math.Abs(orientation[3]) < .00001f || axis == Vector3.Zero ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), orientation[3]);
            var transform = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position[0], position[1], position[2]);
            var vertices = lines.Skip(vi + 1).Take(int.Parse(lines[vi][1]))
                .Select(l => Vector3.Transform(new Vector3(Parse(l[0]), Parse(l[1]), Parse(l[2])), transform)).ToArray();
            yield return lines.Skip(fi + 1).Take(int.Parse(lines[fi][1]))
                .Select(face => face.Take(3).Select(i => vertices[int.Parse(i)]).ToArray())
                .ToArray();
        }
    }

    private static JsonElement Value(JsonElement element) => element.GetProperty("value");
    private static JsonElement Value(JsonElement element, string field) => Value(element.GetProperty(field));
    private static string Text(JsonElement element, string field) => Value(element, field).GetString()!;
    private static float Number(JsonElement element, string field) => Value(element, field).GetSingle();
    private static string Coordinate(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static float Parse(string value) => float.Parse(value, CultureInfo.InvariantCulture);

    private static string FindRoot()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        return root?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
