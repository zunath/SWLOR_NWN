using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.SpawnDefinition;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanModuleWiringTests
{
    [Test]
    public void WhiteCraneEstates_IsRegisteredAsABuildableTreetopSettlement()
    {
        const string area = "esh_skycourt";
        using var module = Read("Module/ifo/module.ifo.json");
        var areas = Value(module.RootElement, "Mod_Area_list").EnumerateArray();
        Assert.That(areas.Count(entry => Value(entry, "Area_Name").GetString() == area), Is.EqualTo(1));

        using var terrain = Read($"Module/are/{area}.are.json");
        Assert.That(Value(terrain.RootElement, "Tileset").GetString(), Is.EqualTo("wce01"));
        Assert.That(Value(terrain.RootElement, "Width").GetInt32(), Is.EqualTo(32));
        Assert.That(Value(terrain.RootElement, "Height").GetInt32(), Is.EqualTo(32));
        Assert.That(Value(terrain.RootElement, "Tile_List").GetArrayLength(), Is.EqualTo(32 * 32));

        using var instances = Read($"Module/git/{area}.git.json");
        var buildable = Value(instances.RootElement, "VarTable").EnumerateArray()
            .Single(variable => Value(variable, "Name").GetString() == "IS_BUILDABLE");
        Assert.That(Value(buildable, "Value").GetInt32(), Is.EqualTo(1));
    }

    [Test]
    public void WhiteCraneEstates_EachBathHasTwoSeparateUsableSeats()
    {
        using var area = Read("Module/git/esh_skycourt.git.json");
        using var blueprint = Read("Module/utp/night_invissit.utp.json");
        var objects = Value(area.RootElement, "Placeable List").EnumerateArray().ToArray();
        var baths = objects.Where(p => Value(p, "TemplateResRef").GetString() == "wce_bath").ToArray();
        var seats = objects.Where(p => Value(p, "TemplateResRef").GetString() == "night_invissit").ToArray();
        Assert.That(baths, Has.Length.EqualTo(2));

        foreach (var bath in baths)
        {
            var center = Position(bath);
            var pair = seats.Where(p => Vector2.Distance(Position(p), center) < 1.32f).ToArray();
            Assert.That(pair, Has.Length.EqualTo(2), $"Seats in bath at {center}");
            Assert.That(Vector2.Distance(Position(pair[0]), Position(pair[1])), Is.GreaterThan(0.8f));
            foreach (var seat in pair)
            {
                Assert.That(Value(seat, "Appearance").GetInt32(), Is.EqualTo(Value(blueprint.RootElement, "Appearance").GetInt32()));
                Assert.That(Value(seat, "Tag").GetString(), Is.EqualTo(Value(blueprint.RootElement, "Tag").GetString()));
                Assert.That(Value(seat, "Static").GetInt32(), Is.Zero);
                Assert.That(Value(seat, "Useable").GetInt32(), Is.EqualTo(1));
                Assert.That(Value(seat, "OnUsed").GetString(), Is.EqualTo("zep_use_chair"));
                Assert.That(Value(seat, "Z").GetSingle() - Value(bath, "Z").GetSingle(), Is.EqualTo(0.47f).Within(0.02f));
            }
        }

        static Vector2 Position(JsonElement p) => new(Value(p, "X").GetSingle(), Value(p, "Y").GetSingle());
    }

    [Test]
    public void WhiteCraneEstates_LabelsTheLandmarksAndReturnGateOnTheMap()
    {
        using var instances = Read("Module/git/esh_skycourt.git.json");
        var pins = Value(instances.RootElement, "WaypointList").EnumerateArray()
            .Where(p => Value(p, "HasMapNote").GetInt32() == 1 &&
                        Value(p, "MapNoteEnabled").GetInt32() == 1)
            .ToArray();

        Assert.That(pins.Select(p => Value(p, "Tag").GetString()), Is.Unique);
        var labels = pins.Select(p => Value(p, "MapNote").GetProperty("0").GetString());
        Assert.That(labels, Is.SupersetOf(new[]
        {
            "Sand and Stone Garden", "Meditation Pavilion", "Guardian Pool",
            "Training Courtyard", "Dueling Circle", "Crane Falls", "Tea House",
            "Meditation Hall", "East Terrace", "To Verdant Crown",
            "Cherry Blossom Pavilion", "Bathhouse Terrace", "Wayside Shrine"
        }));
    }

    [TestCase("pw_ar_sc_eshanto", "vc_access")]
    public void ShuttleAccess_HasPairedUsableExitsAndSeparateArrivals(string area, string prefix)
    {
        using var document = Read($"Module/git/{area}.git.json");
        var root = document.RootElement;
        for (var side = 0; side < 2; side++)
        {
            var destination = $"{prefix}_arrival_{side}";
            AssertTeleport(root, destination);
            AssertWaypoint(root, destination);
            var arrival = Value(root, "WaypointList").EnumerateArray().Single(item =>
                Value(item, "Tag").GetString() == destination);
            var exit = Value(root, "Placeable List").EnumerateArray().Single(item =>
                Value(item, "Tag").GetString() == $"{prefix}_exit_{side}");
            Assert.That(Value(arrival, "XPosition").GetDouble(), Is.EqualTo(Value(exit, "X").GetDouble()));
            Assert.That(Value(arrival, "YPosition").GetDouble(), Is.EqualTo(Value(exit, "Y").GetDouble() - 1.5).Within(0.001));
            Assert.That(Value(arrival, "ZPosition").GetDouble(), Is.EqualTo(Value(exit, "Z").GetDouble()));
        }
    }

    [TestCase("pw_ar_sc_eshancm", "pw_ar_sc_eshanto", "eshan_uppercity", "eshan_lowercity")]
    [TestCase("pw_ar_sc_eshanto", "esh_skycourt", "wp_esh_crane", "wp_esh_crown")]
    [TestCase("pw_sc_eskeshpeak", "pw_sc_eshspa", "ESHAN_INSIDE_SPA", "ESHAN_KESH_SPA_EXIT")]
    public void PublicTeleportEntrances_HaveUsableReturnRoutes(string outside, string inside, string entrance, string exit)
    {
        using var exterior = Read($"Module/git/{outside}.git.json");
        using var interior = Read($"Module/git/{inside}.git.json");
        AssertTeleport(exterior.RootElement, entrance);
        AssertWaypoint(interior.RootElement, entrance);
        AssertTeleport(interior.RootElement, exit);
        AssertWaypoint(exterior.RootElement, exit);
    }

    [TestCase("pw_sc_eshbattle", "esh_battle_to_base", "WP_esh_battle_base", "esh_nc_redoubt", "WP_esh_nc_base")]
    [TestCase("esh_nc_redoubt", "esh_base_to_battle", "WP_esh_nc_base", "pw_sc_eshbattle", "WP_esh_battle_base")]
    public void BattlegroundsGarrisonPass_HasGroundLevelGeometryAndPairedWaypoints(
        string areaName, string triggerTag, string approachTag, string destinationArea, string destinationTag)
    {
        using var area = Read($"Module/git/{areaName}.git.json");
        using var destination = Read($"Module/git/{destinationArea}.git.json");
        var trigger = Value(area.RootElement, "TriggerList").EnumerateArray()
            .Single(item => Value(item, "Tag").GetString() == triggerTag);
        var approach = Value(area.RootElement, "WaypointList").EnumerateArray()
            .Single(item => Value(item, "Tag").GetString() == approachTag);
        Assert.That(Value(trigger, "LinkedTo").GetString(), Is.EqualTo(destinationTag));
        Assert.That(Value(trigger, "LinkedToFlags").GetInt32(), Is.EqualTo(2));
        AssertWaypoint(destination.RootElement, destinationTag);

        // Trigger vertices are offsets from the trigger origin, not world-space coordinates.
        var triggerZ = Value(trigger, "ZPosition").GetDouble();
        var approachZ = Value(approach, "ZPosition").GetDouble();
        var vertices = Value(trigger, "Geometry").EnumerateArray().ToArray();
        Assert.That(vertices, Has.Length.EqualTo(4));
        foreach (var vertex in vertices)
            Assert.That(triggerZ + Value(vertex, "PointZ").GetDouble(), Is.EqualTo(approachZ).Within(0.25));
    }

    [Test]
    public void HighcrestStores_AreNotBlackMarketsInBlueprintsOrPlacedCopies()
    {
        foreach (var name in new[] { "hc_nema_shop", "hc_orel_shop", "hc_vesa_shop" })
        {
            using var store = Read($"Module/utm/{name}.utm.json");
            Assert.That(Value(store.RootElement, "BlackMarket").GetInt32(), Is.Zero);
        }
        using var area = Read("Module/git/pw_ar_sc_eshancm.git.json");
        var stores = Value(area.RootElement, "StoreList").EnumerateArray().ToArray();
        Assert.That(stores, Has.Length.EqualTo(3));
        foreach (var store in stores)
            Assert.That(Value(store, "BlackMarket").GetInt32(), Is.Zero);
    }

    [Test]
    public void Orbit_UsesRegisteredEshanSpawnTables()
    {
        using var area = Read("Module/git/eshanorbit.git.json");
        var locals = Value(area.RootElement, "VarTable").EnumerateArray()
            .Select(variable => Value(variable, "Value").ToString()).ToArray();
        foreach (var table in new[] { "SPACE_ESHAN_ORBIT", "SPACE_RESOURCES_ESHAN_ORBIT" })
            Assert.That(locals, Does.Contain(table));
        Assert.That(new SpaceSpawnDefinition().BuildSpawnTables()["SPACE_ESHAN_ORBIT"].Spawns, Is.Not.Empty);
        Assert.That(new SpaceResourceSpawnDefinition().BuildSpawnTables()["SPACE_RESOURCES_ESHAN_ORBIT"].Spawns, Is.Not.Empty);
    }

    [Test]
    public void EveryEshanArea_HasLocalStuckRecoveryAndMatchingEditorMetadata()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Module")))
            root = root.Parent;
        var areas = Directory.GetFiles(Path.Combine(root!.FullName, "Module", "are"), "*.are.json")
            .Where(path =>
            {
                using var area = JsonDocument.Parse(File.ReadAllBytes(path));
                return Value(area.RootElement, "Name").TryGetProperty("0", out var name) &&
                       name.GetString()!.StartsWith("Eshan - ", StringComparison.Ordinal);
            }).ToArray();
        Assert.That(areas, Is.Not.Empty);
        foreach (var path in areas)
        {
            var area = Path.GetFileName(path).Replace(".are.json", "");
            using var git = Read($"Module/git/{area}.git.json");
            using var gic = Read($"Module/gic/{area}.gic.json");
            var waypoints = Value(git.RootElement, "WaypointList").EnumerateArray().ToArray();
            Assert.That(waypoints.Count(point => Value(point, "Tag").GetString() == "STUCK_WAYPOINT"),
                Is.EqualTo(1), area + " must recover locally rather than falling back to CZ-220");
            var editorWaypoints = Value(gic.RootElement, "WaypointList").EnumerateArray().ToArray();
            Assert.That(editorWaypoints.Length, Is.EqualTo(waypoints.Length), area);
            var stuckIndex = Array.FindIndex(waypoints,
                point => Value(point, "Tag").GetString() == "STUCK_WAYPOINT");
            var expectedComment = area == "esh_nc_redoubt"
                ? "Area recovery waypoint."
                : "Local /stuck recovery at the area entrance or medical terminal";
            Assert.That(Value(editorWaypoints[stuckIndex], "Comment").GetString(),
                Is.EqualTo(expectedComment), area);
        }
    }

    [Test]
    public void RaaloKes_WearsSmugglerArmorInBothBlueprintAndPlacedInstance()
    {
        using var blueprint = Read("Module/utc/esh_smug_raalo.utc.json");
        using var scraplands = Read("Module/git/sc_esscraplands.git.json");
        var raalo = Value(scraplands.RootElement, "Creature List").EnumerateArray()
            .Single(creature => Value(creature, "TemplateResRef").GetString() == "esh_smug_raalo");
        foreach (var creature in new[] { blueprint.RootElement, raalo })
        {
            var chest = Value(creature, "Equip_ItemList").EnumerateArray()
                .Single(item => item.GetProperty("__struct_id").GetInt32() == 2);
            Assert.That(Value(chest, "EquippedRes").GetString(), Is.EqualTo("pirate_armor"));
        }
        using var armor = Read("Module/uti/pirate_armor.uti.json");
        Assert.That(Value(armor.RootElement, "BaseItem").GetInt32(), Is.EqualTo(16));
        var placedArmor = Value(raalo, "Equip_ItemList").EnumerateArray()
            .Single(item => item.GetProperty("__struct_id").GetInt32() == 2);
        Assert.That(Value(placedArmor, "Dropable").GetInt32(), Is.Zero);
        foreach (var field in armor.RootElement.EnumerateObject().Where(field => field.Name != "__data_type"))
            Assert.That(JsonElement.DeepEquals(placedArmor.GetProperty(field.Name), field.Value), Is.True, field.Name);
    }

    [TestCase("esh_prismgrotto", 1)]
    [TestCase("esh_sluicemkt", 1)]
    [TestCase("esh_skycourt", 12)]
    [TestCase("pw_ar_sc_eshanci", 3)]
    [TestCase("pw_ar_sc_eshancm", 2)]
    [TestCase("pw_sc_es_cmd", 18)]
    [TestCase("pw_sc_es_grandct", 6)]
    [TestCase("pw_sc_es_moongdn", 12)]
    [TestCase("pw_sc_es_oldgate", 6)]
    [TestCase("pw_sc_esh_riverw", 2)]
    [TestCase("pw_sc_eshhouse", 9)]
    [TestCase("pw_sc_eskeshpeak", 2)]
    [TestCase("pw_sc_hclibrary", 2)]
    [TestCase("sc_eshfarmland", 1)]
    public void Benches_HaveThreeSeparateUsableSeatsFacingOut(string area, int expectedBenches)
    {
        using var document = Read($"Module/git/{area}.git.json");
        var objects = Value(document.RootElement, "Placeable List").EnumerateArray().ToArray();
        var benches = objects.Where(p => Value(p, "Appearance").GetInt32() is 31569 or 31830 or 31831 or 21256).ToArray();
        using var seatBlueprint = Read("Module/utp/night_invissit.utp.json");
        var seats = objects.Where(p => Value(p, "TemplateResRef").GetString() == "night_invissit").ToArray();
        Assert.That(benches, Has.Length.EqualTo(expectedBenches));

        foreach (var bench in benches)
        {
            var center = Position(bench);
            var bearing = Value(bench, "Bearing").GetSingle();
            var length = new Vector3(MathF.Cos(bearing), MathF.Sin(bearing), 0);
            // The curved bench has its back on the opposite side of the model.
            var reversed = Value(bench, "Appearance").GetInt32() == 31569;
            var onBench = seats.Where(s => Vector3.Distance(center, Position(s)) < 1.15f)
                .OrderBy(s => Vector3.Dot(Position(s) - center, length)).ToArray();
            Assert.That(onBench, Has.Length.EqualTo(3), $"Bench at {center}");
            for (var i = 0; i < onBench.Length; i++)
            {
                var seat = onBench[i];
                Assert.That(Value(seat, "Appearance").GetInt32(), Is.EqualTo(Value(seatBlueprint.RootElement, "Appearance").GetInt32()));
                Assert.That(Value(seat, "Tag").GetString(), Is.EqualTo(Value(seatBlueprint.RootElement, "Tag").GetString()));
                Assert.That(Value(seat, "Static").GetInt32(), Is.Zero);
                Assert.That(Value(seat, "Useable").GetInt32(), Is.EqualTo(1));
                Assert.That(Value(seat, "OnUsed").GetString(), Is.EqualTo("zep_use_chair"));
                var alignment = MathF.Cos(Value(seat, "Bearing").GetSingle() - bearing);
                Assert.That(reversed ? -alignment : alignment, Is.GreaterThan(0.99f), $"Facing at {center}");
                if (i > 0)
                    Assert.That(Vector3.Dot(Position(seat) - Position(onBench[i - 1]), length),
                        Is.GreaterThan(0.65f), $"Seat spacing at {center}");
            }
        }

        static Vector3 Position(JsonElement p) =>
            new(Value(p, "X").GetSingle(), Value(p, "Y").GetSingle(), Value(p, "Z").GetSingle());
    }

    private static void AssertTeleport(JsonElement area, string destination)
    {
        var matches = Value(area, "Placeable List").EnumerateArray().Where(item =>
            Value(item, "OnUsed").GetString() == "teleport" &&
            Value(item, "VarTable").EnumerateArray().Any(variable =>
                Value(variable, "Name").GetString() == "DESTINATION" &&
                Value(variable, "Value").GetString() == destination)).ToArray();
        Assert.That(matches, Has.Length.EqualTo(1));
        Assert.That(Value(matches[0], "Useable").GetInt32(), Is.EqualTo(1));
        Assert.That(Value(matches[0], "Static").GetInt32(), Is.Zero);
    }

    private static void AssertWaypoint(JsonElement area, string tag) =>
        Assert.That(Value(area, "WaypointList").EnumerateArray().Count(item => Value(item, "Tag").GetString() == tag), Is.EqualTo(1));

    private static JsonElement Value(JsonElement element, string name) => element.GetProperty(name).GetProperty("value");

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path)));
    }
}
