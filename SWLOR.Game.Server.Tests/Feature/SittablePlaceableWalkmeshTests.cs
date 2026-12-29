using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.NWN.Formats.TwoDA;

namespace SWLOR.Game.Server.Tests.Feature;

public class SittablePlaceableWalkmeshTests
{
    private const int StoolSeatAppearance = 32127;
    private const int ChairSeatAppearance = 32128;

    [Test]
    public void GizkaDeluxeCounter_UsesTheFourVisibleChairsAsSeats()
    {
        static JsonElement Value(JsonElement placeable, string field) => placeable.GetProperty(field).GetProperty("value");

        var path = Path.Combine(FindRoot(), "Module", "git", "pw_ar_narshahub.git.json");
        using var area = JsonDocument.Parse(File.ReadAllText(path, System.Text.Encoding.Latin1));
        var placeables = Value(area.RootElement, "Placeable List").EnumerateArray().ToArray();
        var sign = placeables.Single(p => Value(p, "LocName").TryGetProperty("0", out var name) && name.GetString() == "Gizka Deluxe");
        var counterX = Value(sign, "X").GetSingle();
        var counterY = Value(sign, "Y").GetSingle();
        var seats = placeables.Where(p => Value(p, "TemplateResRef").GetString() is "swd_chair001" or "night_invissit")
            .Where(p => Value(p, "X").GetSingle() - counterX is > 0f and < 2f && Math.Abs(Value(p, "Y").GetSingle() - counterY) < 3f)
            .ToArray();

        seats.Should().HaveCount(4);
        foreach (var seat in seats)
        {
            Value(seat, "Appearance").GetInt32().Should().Be(31631);
            Value(seat, "Static").GetInt32().Should().Be(0);
            Value(seat, "Useable").GetInt32().Should().Be(1);
            Value(seat, "OnUsed").GetString().Should().Be("zep_use_chair");
            Value(seat, "Z").GetSingle().Should().BeApproximately(0.2f, 0.05f, "the chair's use points must be at sidewalk height");
        }
    }

    [Test]
    public void StoolSeat_UsesAPointAtTheSeatCentreWithoutCollision()
    {
        var root = FindRoot();
        var model = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da")).GetValue(StoolSeatAppearance, "ModelName");
        var walkmesh = ModelWalkmesh(root, model!);

        var useNode = ReadEngineUseNodes(walkmesh).Should().ContainSingle(
            "a sitter faces from the seat toward its use point and faces east without one").Subject;
        useNode.X.Should().Be(0f, "the sitter faces straight out of the seat front");
        useNode.Y.Should().BeInRange(-0.1f, -0.01f,
            "a point past the stool edge lands under the counter or table, and players walking up from behind stall");
        File.ReadLines(walkmesh).Should().NotContain(line => line.TrimStart().StartsWith("node trimesh", StringComparison.Ordinal),
            "the stool carries the collision; a seat footprint would block its own use point");
    }

    [Test]
    public void ChairSeat_UsesAPointAtTheSeatCentreAndBlocksWalkingThroughTheChair()
    {
        var root = FindRoot();
        var model = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da")).GetValue(ChairSeatAppearance, "ModelName");
        model.Should().Be("zlc_x94_chair");
        var walkmesh = ModelWalkmesh(root, model!);

        var useNode = ReadEngineUseNodes(walkmesh).Should().ContainSingle(
            "a sitter faces from the seat toward its use point and faces east without one").Subject;
        useNode.X.Should().Be(0f, "the sitter faces straight out of the seat front");
        useNode.Y.Should().BeInRange(-0.1f, -0.01f, "a point past the chair edge lands under the table, and players walking up stall");

        // The chair models have no walkmesh of their own, so the seat keeps the older helper's footprint. A raised box or a smaller
        // footprint also stopped players walking through, but left them stuck beside the chair instead of walking around it.
        var (corners, faces) = ReadFootprint(walkmesh);
        faces.Should().HaveCount(2).And.OnlyContain(face => face.Material == "7", "the chair must stop players walking through it");
        corners.Should().OnlyContain(corner => corner.Z == 0f, "the footprint lies on the floor");
        corners.Min(corner => corner.X).Should().BeApproximately(-0.447f, 0.001f);
        corners.Max(corner => corner.X).Should().BeApproximately(0.612f, 0.001f);
        corners.Min(corner => corner.Y).Should().BeApproximately(-0.396f, 0.001f);
        corners.Max(corner => corner.Y).Should().BeApproximately(0.578f, 0.001f);
        for (var column = 0; column < 20; column++)
        for (var row = 0; row < 20; row++)
        {
            var x = -0.447f + 1.059f * (column + 0.5f) / 20f;
            var y = -0.396f + 0.974f * (row + 0.5f) / 20f;
            faces.Should().Contain(face => Covers(corners[face.A], corners[face.B], corners[face.C], x, y), $"the footprint must have no gap at ({x:0.00}, {y:0.00})");
        }
    }

    [Test]
    public void BarStoolSeats_FaceTheirFrontAndLiftTheSitter()
    {
        static JsonElement Value(JsonElement placeable, string field) => placeable.GetProperty(field).GetProperty("value");
        static float DrawnBase(JsonElement stool) =>
            Value(stool, "Z").GetSingle() + (stool.TryGetProperty("VisTransformList", out var transforms) && transforms.GetProperty("value").GetArrayLength() > 0
                ? transforms.GetProperty("value")[0].GetProperty("TranslateZ").GetProperty("value").GetProperty("ValueTo").GetProperty("value").GetSingle()
                : 0f);

        const int barStool = 31610;
        const int invisibleChair = 1604;
        var seatCount = 0;
        foreach (var path in Directory.EnumerateFiles(Path.Combine(FindRoot(), "Module", "git"), "*.git.json"))
        {
            var text = File.ReadAllText(path, System.Text.Encoding.Latin1);
            if (!text.Contains($"\"value\": {barStool}", StringComparison.Ordinal)) continue;

            using var area = JsonDocument.Parse(text);
            var placeables = Value(area.RootElement, "Placeable List").EnumerateArray().ToArray();
            var stools = placeables.Where(p => Value(p, "Appearance").GetInt32() == barStool).ToArray();
            var seats = placeables.Where(p => Value(p, "Appearance").GetInt32() is invisibleChair or StoolSeatAppearance && Value(p, "Useable").GetInt32() == 1);
            foreach (var seat in seats)
            {
                var x = Value(seat, "X").GetSingle();
                var y = Value(seat, "Y").GetSingle();
                var stool = stools.MinBy(s => MathF.Pow(Value(s, "X").GetSingle() - x, 2) + MathF.Pow(Value(s, "Y").GetSingle() - y, 2));
                if (MathF.Pow(Value(stool, "X").GetSingle() - x, 2) + MathF.Pow(Value(stool, "Y").GetSingle() - y, 2) > 0.09f) continue;

                seatCount++;
                var where = $"{Path.GetFileName(path)} seat at ({x:0.00}, {y:0.00})";
                Value(seat, "Appearance").GetInt32().Should().Be(StoolSeatAppearance, $"the {where} must be reachable when tucked against a counter");
                // The engine discards a use point more than 60 degrees below its seat, and the sitter then faces east. Seats stand on
                // the floor; some stools are drawn up to 0.16 m into it, and seats raised onto a stool top sit 0.66 m above it.
                (Value(seat, "Z").GetSingle() - DrawnBase(stool)).Should().BeLessThan(0.2f, $"the {where} must stand on the floor to keep its use point");
                Value(seat, "OnUsed").GetString().Should().Be(ScriptName.OnPlaceableSit, $"the {where} must lift its sitter");
                var lift = Value(seat, "VarTable").EnumerateArray().Single(v => Value(v, "Name").GetString() == SeatHeight.SeatVariable);
                Value(lift, "Type").GetInt32().Should().Be(2, "SIT_HEIGHT is a float");
                Value(lift, "Value").GetSingle().Should().BeInRange(0f, 0.3f, $"the {where} lifts its sitter onto the stool top");
            }
        }

        seatCount.Should().Be(159, "every seat on the bar stool is covered");
    }

    [TestCase("veles_sheriff", 37, 5)]
    [TestCase("jeditemp_int", 49, 8)]
    [TestCase("pw_ar_undrnasha", 10, 1)]
    public void InvisibleSeats_StandLowEnoughToKeepTheirUsePoint(string area, int seatCount, int solidChairSeats)
    {
        static JsonElement Value(JsonElement placeable, string field) => placeable.GetProperty(field).GetProperty("value");

        const int invisibleChair = 1604;
        var root = FindRoot();
        // The engine discards a use point more than 60 degrees below its seat, and every sitter then faces east. The floor under
        // these areas' seats is at height 0, so the seat's own height is its height above the use point.
        float HighestKept(string model)
        {
            var useNode = ReadEngineUseNodes(ModelWalkmesh(root, model)).Should().ContainSingle().Subject;
            return MathF.Tan(MathF.PI / 3f) * MathF.Sqrt(useNode.X * useNode.X + useNode.Y * useNode.Y);
        }

        var highest = new Dictionary<int, float> { [invisibleChair] = HighestKept("zlc_x94"), [StoolSeatAppearance] = HighestKept("zlc_x94_stool"), [ChairSeatAppearance] = HighestKept("zlc_x94_chair") };
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Module", "git", $"{area}.git.json"), System.Text.Encoding.Latin1));
        var seats = Value(json.RootElement, "Placeable List").EnumerateArray()
            .Where(p => highest.ContainsKey(Value(p, "Appearance").GetInt32()) && Value(p, "Useable").GetInt32() == 1)
            .ToArray();

        seats.Should().HaveCount(seatCount);
        // Chairs tucked against a table need the point at their centre: 0.35 m in front of them the table blocks it and players stall.
        // They also need the solid helper, because the chair models themselves do not stop anyone walking through them.
        seats.Count(p => Value(p, "Appearance").GetInt32() == ChairSeatAppearance).Should().Be(solidChairSeats);
        foreach (var seat in seats)
            Value(seat, "Z").GetSingle().Should().BeLessThan(highest[Value(seat, "Appearance").GetInt32()],
                $"the seat at ({Value(seat, "X").GetSingle():0.00}, {Value(seat, "Y").GetSingle():0.00}) must keep its use point to turn the sitter to the chair's front");
    }

    [TestCase("veles_sheriff", 9)]
    [TestCase("jeditemp_int", 8)]
    public void InvisibleSeats_TurnSittersToTheChairFront(string area, int seatsOnChairs)
    {
        // Plasteel, leather and cockpit chairs: every model has its back at +Y and opens toward -Y.
        int[] chairs = { 32039, 32041, 32042 };
        var placeables = ReadPlacements(area);
        var seats = placeables.Where(p => p.Appearance is 1604 or StoolSeatAppearance or ChairSeatAppearance)
            .Select(seat => (Seat: seat, Chair: placeables.Where(p => chairs.Contains(p.Appearance)).MinBy(p => Distance(p, seat))!))
            .Where(pair => Distance(pair.Chair, pair.Seat) < 0.3f)
            .ToArray();

        seats.Should().HaveCount(seatsOnChairs);
        foreach (var (seat, chair) in seats)
        {
            var where = $"({seat.X:0.00}, {seat.Y:0.00})";
            DegreesApart(seat.Bearing, chair.Bearing).Should().BeLessThan(0.05f, $"the seat at {where} must be turned exactly as its chair");
            // The older helper's own use point is 0.36 degrees off its centre line.
            DegreesApart(SitterFacing(seat), chair.Bearing - MathF.PI / 2f).Should().BeLessThan(0.5f, $"the sitter at {where} must face out of the chair");
        }
    }

    [Test]
    public void SewersStool_TurnsTheSitterToTheTable()
    {
        const int table = 31608;
        var placeables = ReadPlacements("pw_ar_undrnasha");
        var seat = placeables.Single(p => p.Appearance == ChairSeatAppearance);
        var nearest = placeables.Where(p => p.Appearance == table).MinBy(p => Distance(p, seat))!;

        Distance(nearest, seat).Should().BeLessThan(1f);
        DegreesApart(SitterFacing(seat), MathF.Atan2(nearest.Y - seat.Y, nearest.X - seat.X)).Should().BeLessThan(10f);
    }

    private sealed record Placement(int Appearance, float X, float Y, float Bearing);

    private static Placement[] ReadPlacements(string area)
    {
        static JsonElement Value(JsonElement placeable, string field) => placeable.GetProperty(field).GetProperty("value");

        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRoot(), "Module", "git", $"{area}.git.json"), System.Text.Encoding.Latin1));
        return Value(json.RootElement, "Placeable List").EnumerateArray()
            .Select(p => new Placement(Value(p, "Appearance").GetInt32(), Value(p, "X").GetSingle(), Value(p, "Y").GetSingle(), Value(p, "Bearing").GetSingle()))
            .ToArray();
    }

    // The engine turns a sitter from the seat toward its use point, which turns with the seat's bearing.
    private static float SitterFacing(Placement seat)
    {
        var model = seat.Appearance switch { StoolSeatAppearance => "zlc_x94_stool", ChairSeatAppearance => "zlc_x94_chair", _ => "zlc_x94" };
        var useNode = ReadEngineUseNodes(ModelWalkmesh(FindRoot(), model)).Should().ContainSingle().Subject;
        return seat.Bearing + MathF.Atan2(useNode.Y, useNode.X);
    }

    private static float Distance(Placement a, Placement b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static float DegreesApart(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 2f * MathF.PI)) * 180f / MathF.PI;

    [Test]
    public void ChancellorChair_SeatsSittersFacingTheSeatFront()
    {
        var useNode = ReadEngineUseNodes(StructureWalkmesh(FindRoot(), StructureType.ChairChancellor)).Should().ContainSingle(
            "a sitter faces from the chair toward its use point and faces east without one").Subject;

        useNode.X.Should().BeApproximately(0f, 0.01f);
        useNode.Y.Should().BeLessThan(-0.3f, "the seat opens toward model -Y, past its front edge");
    }

    [TestCase(StructureType.Bench)]
    [TestCase(StructureType.ChairDiningGrey)]
    [TestCase(StructureType.AshmarkWorkStool)]
    [TestCase(StructureType.CommandlineWorkStool)]
    public void SeatsOpeningTowardModelPlusY_SeatSittersFacingTheSeatFront(StructureType type)
    {
        AssertFacesModelPlusY(ReadEngineUseNodes(StructureWalkmesh(FindRoot(), type)).Should().ContainSingle().Subject);
    }

    [Test]
    public void Bench_IsApproachedFromItsFront()
    {
        var useNode = ReadEngineUseNodes(StructureWalkmesh(FindRoot(), StructureType.Bench)).Should().ContainSingle().Subject;

        useNode.Y.Should().BeGreaterThan(0.3f, "the seat opens toward model +Y, past its front edge");
    }

    [Test]
    public void DiningChair_KeepsItsUsePointInsideTheSeat()
    {
        var useNode = ReadEngineUseNodes(StructureWalkmesh(FindRoot(), StructureType.ChairDiningGrey)).Should().ContainSingle().Subject;

        // Mon Cala's dining chairs are tucked under their tables; a use point past the 0.25 m seat edge lands under the table,
        // and players walking up from the side or across the table then stall instead of sitting.
        useNode.Y.Should().BeLessThan(0.25f);
    }

    [TestCase("plc_chair2", 1)]
    [TestCase("udp-p-164", -1)]
    [TestCase("udp2-p-01", -1)]
    [TestCase("udp2-p-02", -1)]
    public void PlacedSeats_SeatSittersFacingTheSeatFront(string model, int seatFront)
    {
        var useNode = ReadEngineUseNodes(ModelWalkmesh(FindRoot(), model)).Should().ContainSingle(
            "a sitter faces from the chair toward its use point and faces east without one").Subject;

        if (seatFront > 0)
            AssertFacesModelPlusY(useNode);
        else
        {
            useNode.X.Should().BeApproximately(0f, 0.01f);
            useNode.Y.Should().BeLessThan(-0.3f, "the seat opens toward model -Y, past its front edge");
        }
    }

    private static void AssertFacesModelPlusY((float X, float Y) useNode)
    {
        useNode.Y.Should().BePositive("the seat opens toward model +Y");
        // A use point exactly on model +Y matches the seat's own facing, and the engine then leaves the sitter as they arrived.
        useNode.X.Should().NotBe(0f);
        Math.Abs(useNode.X).Should().BeLessThan(useNode.Y * 0.035f, "the sitter should face within 2 degrees of straight ahead");
    }

    [Test]
    public void SmallWoodBench2_SeatsSittersAcrossTheBench()
    {
        var useNode = ReadEngineUseNodes(StructureWalkmesh(FindRoot(), StructureType.BenchWoodSmall2)).Should().ContainSingle().Subject;

        useNode.X.Should().BeApproximately(0f, 0.01f);
        useNode.Y.Should().BeLessThan(-0.25f, "the bench runs along model X, so sitters face across it rather than along it");
    }

    [TestCase(StructureType.WardrobeCurvedWhite)]
    [TestCase(StructureType.WardrobeGreyLow)]
    public void Wardrobes_AreNotSeats(StructureType type)
    {
        var resref = type.GetAttribute<StructureType, StructureAttribute>().Resref;
        using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRoot(), "Module", "utp", resref + ".utp.json")));

        var onUsed = blueprint.RootElement.GetProperty("OnUsed").GetProperty("value").GetString();

        new[] { "x0_o2_use_chair", "x2_plc_used_sit", "zep_use_chair", "sit" }.Should().NotContain(onUsed);
    }

    [Test]
    public void CurvedWardrobe_BlocksWalkingThroughIt()
    {
        var (verts, faces) = ReadFootprint(StructureWalkmesh(FindRoot(), StructureType.WardrobeCurvedWhite));

        faces.Should().NotBeEmpty().And.OnlyContain(face => face.Material == "7", "every face of the cabinet's footprint is non-walkable");
        (verts.Max(v => v.X) - verts.Min(v => v.X)).Should().BeGreaterThan(2.0f, "the cabinet is 2.1 m wide");
        (verts.Max(v => v.Y) - verts.Min(v => v.Y)).Should().BeGreaterThan(0.75f, "the cabinet is 0.8 m deep");
    }

    // Reads a single-mesh walkmesh. Vertices are moved by the mesh node's own position.
    private static (List<(float X, float Y, float Z)> Verts, List<(int A, int B, int C, string Material)> Faces) ReadFootprint(string path)
    {
        static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
        static int Index(string text) => int.Parse(text, CultureInfo.InvariantCulture);

        var verts = new List<(float X, float Y, float Z)>();
        var faces = new List<(int A, int B, int C, string Material)>();
        var origin = (X: 0f, Y: 0f, Z: 0f);
        var section = string.Empty;
        foreach (var raw in File.ReadLines(path))
        {
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            if (parts[0] is "verts" or "faces" or "tverts" or "node" or "endnode") { section = parts is ["node", "trimesh", ..] ? "mesh" : parts[0]; continue; }
            if (section == "mesh" && parts[0] == "position") origin = (Number(parts[1]), Number(parts[2]), Number(parts[3]));
            else if (section == "verts") verts.Add((origin.X + Number(parts[0]), origin.Y + Number(parts[1]), origin.Z + Number(parts[2])));
            else if (section == "faces") faces.Add((Index(parts[0]), Index(parts[1]), Index(parts[2]), parts[^1]));
        }

        return (verts, faces);
    }

    private static bool Covers((float X, float Y, float Z) a, (float X, float Y, float Z) b, (float X, float Y, float Z) c, float x, float y)
    {
        float Side((float X, float Y, float Z) from, (float X, float Y, float Z) to) => (to.X - from.X) * (y - from.Y) - (to.Y - from.Y) * (x - from.X);

        float[] sides = { Side(a, b), Side(b, c), Side(c, a) };
        return sides.All(side => side >= -1e-6f) || sides.All(side => side <= 1e-6f);
    }

    private static string StructureWalkmesh(string root, StructureType type)
    {
        var resref = type.GetAttribute<StructureType, StructureAttribute>().Resref;
        using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Module", "utp", resref + ".utp.json")));
        var appearance = blueprint.RootElement.GetProperty("Appearance").GetProperty("value").GetInt32();
        var appearances = TwoDAReader.Read(Path.Combine(root, "SWLOR_Haks", "sw_2da", "placeables.2da"));
        var model = appearances.GetValue(appearance, "ModelName");

        return ModelWalkmesh(root, model!);
    }

    private static string ModelWalkmesh(string root, string model)
    {
        return Directory.EnumerateFiles(Path.Combine(root, "SWLOR_Haks"), "*.pwk", SearchOption.AllDirectories)
            .Should().ContainSingle(path => string.Equals(Path.GetFileNameWithoutExtension(path), model, StringComparison.OrdinalIgnoreCase),
                $"model {model}'s walkmesh must ship in the HAKs").Subject;
    }

    // The engine only reads a use node whose "node dummy" line has "pwk_use01"/"pwk_use02" at character 15 (a four-character prefix).
    private static List<(float X, float Y)> ReadEngineUseNodes(string path)
    {
        var nodes = new List<(float X, float Y)>();
        var inUseNode = false;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.TrimStart(' ', '\t');
            if (line.StartsWith("node", StringComparison.Ordinal))
                inUseNode = line.Length >= 24 && string.CompareOrdinal(line, 4, " dummy ", 0, 7) == 0
                    && string.CompareOrdinal(line, 15, "pwk_use0", 0, 8) == 0 && line[23] is '1' or '2';
            else if (inUseNode && line.StartsWith("position", StringComparison.Ordinal))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                nodes.Add((float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture)));
                inUseNode = false;
            }
        }

        return nodes;
    }

    private static string FindRoot()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        return root?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
