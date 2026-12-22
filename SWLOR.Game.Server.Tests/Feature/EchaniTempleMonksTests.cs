using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class EchaniTempleMonksTests
{
    private static string Root => FindRoot();
    private static string FindRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Module")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException();
    }
    private static JsonElement Read(string path) => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root, path))).RootElement;
    private static JsonElement Value(JsonElement element, string field) => element.GetProperty(field).GetProperty("value");
    private static Dictionary<string, JsonElement> Variables(JsonElement element) => Value(element, "VarTable").EnumerateArray()
        .ToDictionary(variable => Value(variable, "Name").GetString()!, variable => Value(variable, "Value"));

    [Test]
    public void Monks_AreOptedIntoOnlyTheirOwnControllerAndHaveProtectedEquipment()
    {
        var placed = Value(Read("Module/git/pw_ar_sc_eshanci.git.json"), "Creature List").EnumerateArray().ToArray();
        foreach (var tag in new[] { "es_monk_master", "es_monk_ren", "es_monk_sai" })
        {
            var blueprint = Read($"Module/utc/{tag}.utc.json");
            var npc = placed.Single(npc => Value(npc, "Tag").GetString() == tag);
            foreach (var creature in new[] { blueprint, npc })
            {
                Value(creature, "Description").GetProperty("0").GetString().Should()
                    .Contain("grey").And.NotContain("white").And.NotContain("blue");
                Variables(creature)["ECHANI_MONK"].GetInt32().Should().Be(1);
                Variables(creature)["AI_FLAGS"].GetInt32().Should().Be(0);
                Variables(creature)["VISIBILITY_OBJECT_ID"].GetString().Should().Be(tag.ToUpperInvariant(),
                    "roaming monks must retain their instances and avoid area-bound respawn and return-home AI");
                Variables(creature).Should().NotContainKey("VISIBILITY_HIDDEN_DEFAULT");
                Variables(creature).Should().NotContainKey("ESHAN_PATROL_ROUTE");
                Value(creature, "Appearance_Type").GetInt32().Should().Be(10009);
                Value(creature, "Phenotype").GetInt32().Should().Be(0);
                Value(creature, "Plot").GetInt32().Should().Be(1);
            }
            foreach (var equipment in Value(blueprint, "Equip_ItemList").EnumerateArray())
            {
                var item = Read($"Module/uti/{Value(equipment, "EquippedRes").GetString()}.uti.json");
                Value(item, "Plot").GetInt32().Should().Be(1);
                Variables(item)["NO_ECONOMY"].GetInt32().Should().Be(1);
                var instance = Value(npc, "Equip_ItemList").EnumerateArray()
                    .Single(entry => entry.GetProperty("__struct_id").GetInt32() == equipment.GetProperty("__struct_id").GetInt32());
                Value(instance, "Dropable").GetInt32().Should().Be(0);
                foreach (var field in item.EnumerateObject().Where(field => field.Name != "__data_type"))
                    JsonElement.DeepEquals(field.Value, instance.GetProperty(field.Name)).Should().BeTrue(field.Name);
            }
        }
    }

    [Test]
    public void Outfits_UseNativeGffLabelsAndConsistentArmorParts()
    {
        foreach (var name in new[] { "master", "ren", "sai" })
        foreach (var kind in new[] { "wear", "hood" })
        {
            var item = Read($"Module/uti/esm_{name}_{kind}.uti.json");
            foreach (var field in item.EnumerateObject().Where(field => field.Name != "__data_type"))
            {
                field.Name.Length.Should().BeLessThanOrEqualTo(16, "NWN GFF labels are at most 16 bytes");
                if (!field.Name.StartsWith("ArmorPart_")) continue;
                var extended = "x" + field.Name;
                if (extended.Length > 16) extended = extended[..16];
                Value(item, extended).GetInt32().Should().Be(Value(item, field.Name).GetInt32(),
                    $"{name} {field.Name} must match its native extended field");
            }
        }
    }

    [Test]
    public void Outfits_UseGreyTonesAndCatalogMartialClothing()
    {
        var catalog = ArmorAppearanceCatalog.Definitions[AppearanceType.Echani];
        var parts = new Dictionary<string, AppearanceArmor>
        {
            ["Neck"] = AppearanceArmor.Neck, ["Torso"] = AppearanceArmor.Torso,
            ["Belt"] = AppearanceArmor.Belt, ["Pelvis"] = AppearanceArmor.Pelvis,
            ["LShoul"] = AppearanceArmor.LeftShoulder, ["LBicep"] = AppearanceArmor.LeftBicep,
            ["LFArm"] = AppearanceArmor.LeftForearm, ["LHand"] = AppearanceArmor.LeftHand,
            ["LThigh"] = AppearanceArmor.LeftThigh, ["LShin"] = AppearanceArmor.LeftShin,
            ["LFoot"] = AppearanceArmor.LeftFoot, ["RShoul"] = AppearanceArmor.RightShoulder,
            ["RBicep"] = AppearanceArmor.RightBicep, ["RFArm"] = AppearanceArmor.RightForearm,
            ["RHand"] = AppearanceArmor.RightHand, ["RThigh"] = AppearanceArmor.RightThigh,
            ["RShin"] = AppearanceArmor.RightShin, ["RFoot"] = AppearanceArmor.RightFoot,
            ["Robe"] = AppearanceArmor.Robe
        };
        var silhouettes = new HashSet<string>();
        foreach (var name in new[] { "master", "ren", "sai" })
        {
            var armor = Read($"Module/uti/esm_{name}_wear.uti.json");
            var hood = Read($"Module/uti/esm_{name}_hood.uti.json");
            foreach (var item in new[] { armor, hood })
            {
                var primary = Value(item, "Cloth1Color").GetInt32();
                TintMapPaletteColors.GetColor(TintMapLayerType.Cloth1, primary)
                    .Should().Be(name == "master" ? new TintMapColor(79, 85, 88) : new TintMapColor(128, 128, 128));
                Value(item, "Cloth2Color").GetInt32().Should().Be(name == "master" ? 60 : 22);
                Value(item, "Leather1Color").GetInt32().Should().Be(23);
                Value(item, "Leather2Color").GetInt32().Should().Be(60);
                Value(item, "Metal1Color").GetInt32().Should().Be(name == "master" ? 7 : 6);
                Value(item, "Metal2Color").GetInt32().Should().Be(name == "master" ? 6 : 7);
            }
            foreach (var (field, slot) in parts)
                ArmorAppearanceCatalog.AcceptsSavedStyle(catalog, slot, Value(armor, "ArmorPart_" + field).GetInt32())
                    .Should().BeTrue($"{name} {field} must be a supported saved style");
            var model = Value(hood, "ModelPart1").GetInt32();
            catalog.Helmet.Should().Contain(model);
            Value(hood, "xModelPart1").GetInt32().Should().Be(model);
            Value(armor, "ArmorPart_LBicep").GetInt32().Should().Be(1);
            Value(armor, "ArmorPart_RBicep").GetInt32().Should().Be(1);
            Value(armor, "ArmorPart_LShoul").GetInt32().Should().Be(0);
            Value(armor, "ArmorPart_RShoul").GetInt32().Should().Be(0);
            Value(armor, "ArmorPart_Torso").GetInt32().Should().Be(name == "master" ? 21 : 50);
            silhouettes.Add(string.Join(",", parts.Keys.Select(part => Value(armor, "ArmorPart_" + part).GetInt32())))
                .Should().BeTrue("each monk has a distinct outfit combination");
        }
        TintMapPaletteColors.GetColor(TintMapLayerType.Cloth2, 60).Should().Be(new TintMapColor(128, 128, 128));
        TintMapPaletteColors.GetColor(TintMapLayerType.Cloth2, 22).Should().Be(new TintMapColor(79, 85, 88));
    }

    [Test]
    public void TempleGroup_UsesTheGardenCourtyardAndItsStreetApproach()
    {
        var area = Read("Module/git/pw_ar_sc_eshanci.git.json");
        var paving = Value(area, "Placeable List").EnumerateArray().Single(item =>
            Value(item, "Appearance").GetInt32() == 31994 &&
            Math.Abs(Value(item, "X").GetDouble() - 10.86) < 0.01 &&
            Math.Abs(Value(item, "Y").GetDouble() - 38.13) < 0.01);
        foreach (var tag in new[] { "es_monk_master", "es_monk_ren", "es_monk_sai" })
        {
            var monk = Value(area, "Creature List").EnumerateArray().Single(item =>
                Value(item, "Tag").GetString() == tag);
            Math.Abs(Value(monk, "XPosition").GetDouble() - Value(paving, "X").GetDouble())
                .Should().BeLessThan(4.5, "the monks belong on the garden's circular paving");
            Math.Abs(Value(monk, "YPosition").GetDouble() - Value(paving, "Y").GetDouble())
                .Should().BeLessThan(4.5);
        }
        foreach (var tag in new[] { "es_monk_path_000", "es_monk_note_00" })
        {
            var point = Value(area, "WaypointList").EnumerateArray().Single(item =>
                Value(item, "Tag").GetString() == tag);
            Value(point, "XPosition").GetDouble().Should().Be(10.8);
            Value(point, "YPosition").GetDouble().Should().Be(37.5);
        }
        foreach (var tag in new[] { "es_monk_path_001", "es_monk_path_083" })
        {
            var point = Value(area, "WaypointList").EnumerateArray().Single(item =>
                Value(item, "Tag").GetString() == tag);
            Value(point, "XPosition").GetDouble().Should().Be(10.6);
            Value(point, "YPosition").GetDouble().Should().Be(55);
        }
    }

    [TestCase("es_monk_path_002", "es_monk_path_silver_out_01")]
    [TestCase("es_monk_path_silver_ret_03", "es_monk_path_silver_ret_04")]
    public void SilverGate_RouteCrossesThroughTheModularDoorway(string startTag, string endTag)
    {
        var area = Read("Module/git/pw_ar_sc_eshanci.git.json");
        var doorway = Value(area, "Placeable List").EnumerateArray()
            .Single(item => Value(item, "Appearance").GetInt32() == 30255);
        var waypoints = Value(area, "WaypointList").EnumerateArray().ToArray();
        var start = waypoints.Single(point => Value(point, "Tag").GetString() == startTag);
        var end = waypoints.Single(point => Value(point, "Tag").GetString() == endTag);

        Variables(start)["ECHANI_NEXT"].GetString().Should().Be(endTag);

        var doorwayX = Value(doorway, "X").GetDouble();
        Value(start, "XPosition").GetDouble().Should().BeApproximately(doorwayX, 0.1);
        Value(end, "XPosition").GetDouble().Should().BeApproximately(doorwayX, 0.1);

        var doorwayY = Value(doorway, "Y").GetDouble();
        var startY = Value(start, "YPosition").GetDouble();
        var endY = Value(end, "YPosition").GetDouble();
        Math.Min(startY, endY).Should().BeLessThan(doorwayY - 2);
        Math.Max(startY, endY).Should().BeGreaterThan(doorwayY + 2);
    }

    [Test]
    public void MonkObjects_HaveEditorMetadataAtTheirMatchingIndices()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "Module/git"), "*.git.json"))
        {
            if (!new[] { "esh", "es_", "sc_es" }.Any(part => Path.GetFileName(file).Contains(part))) continue;
            using var area = JsonDocument.Parse(File.ReadAllBytes(file));
            if (!area.RootElement.TryGetProperty("WaypointList", out var list)) continue;
            var waypoints = list.GetProperty("value").EnumerateArray().ToArray();
            if (!waypoints.Any(point => Value(point, "Tag").GetString()!.StartsWith("es_monk_"))) continue;
            var metadata = Read($"Module/gic/{Path.GetFileName(file).Replace(".git.json", ".gic.json")}");
            foreach (var collection in new[] { "WaypointList", "Creature List" })
            {
                var objects = Value(area.RootElement, collection).EnumerateArray().ToArray();
                var editorEntries = Value(metadata, collection).EnumerateArray().ToArray();
                for (var index = 0; index < objects.Length; index++)
                {
                    var tag = Value(objects[index], "Tag").GetString()!;
                    if (!tag.StartsWith("es_monk_")) continue;
                    editorEntries.Length.Should().Be(objects.Length, $"{file} {collection}");
                    var prefix = collection == "WaypointList" ? "Echani monk waypoint: " : "Echani temple monk: ";
                    Value(editorEntries[index], "Comment").GetString().Should().Be(prefix + tag,
                        "editor metadata is paired with the area object by list index");
                    editorEntries[index].GetProperty("__struct_id").GetInt32().Should()
                        .Be(collection == "WaypointList" ? 5 : 4);
                }
            }
        }
    }

    [Test]
    public void Highcrest_VisitsTheSentinelWithoutUsingTheUpperShuttle()
    {
        var area = Read("Module/git/pw_ar_sc_eshancm.git.json");
        var sentinel = Value(area, "Creature List").EnumerateArray()
            .Single(creature => Value(creature, "Tag").GetString() == "hc_daren");
        var route = Value(area, "WaypointList").EnumerateArray()
            .Where(point => Value(point, "Tag").GetString()!.StartsWith("es_monk_path_"))
            .ToArray();
        var visit = route.Single(point => Variables(point).TryGetValue("ECHANI_HOST", out var host)
                                         && host.GetString() == "hc_daren");
        Variables(visit)["ECHANI_SCENE"].GetString().Should().NotBeNullOrEmpty();
        Variables(visit).Should().NotContainKey("ECHANI_TRANSFER",
            "the sentinel conversation must run before the monks return through Highcrest");
        var distanceSquared = new[] { "XPosition", "YPosition", "ZPosition" }.Sum(field =>
            Math.Pow(Value(visit, field).GetDouble() - Value(sentinel, field).GetDouble(), 2));
        distanceSquared.Should().BeLessThanOrEqualTo(64,
            "the controller only includes a host within eight meters of the scene waypoint");

        foreach (var point in route)
        {
            var variables = Variables(point);
            if (variables.TryGetValue("ECHANI_TRANSFER", out var destination))
                destination.GetString().Should().Be("WP_eshan_cityside2",
                    "the monks leave Highcrest by the city road, never the upper shuttle");
        }
    }

    [Test]
    public void OldQuarter_VisitsAllResidentHostsBeforeTakingTheTunnel()
    {
        const string street = "pw_sc_es_oldgate";
        const string shop = "pw_sc_es_cerin";
        var areas = new[] { street, shop }.ToDictionary(
            name => name, name => Read($"Module/git/{name}.git.json"));
        var points = areas.SelectMany(area => Value(area.Value, "WaypointList").EnumerateArray()
                .Where(point => Value(point, "Tag").GetString()!.StartsWith("es_monk_path_"))
                .Select(point => (Tag: Value(point, "Tag").GetString()!, Area: area.Key, Point: point)))
            .ToDictionary(point => point.Tag);
        var visited = new HashSet<string>();
        var hosts = new List<(string Tag, string Area)>();
        var transfers = new List<string>();
        var current = "es_monk_path_005";
        while (true)
        {
            visited.Add(current).Should().BeTrue("the visit must reach the tunnel without looping");
            points.Should().ContainKey(current);
            var (_, area, point) = points[current];
            var variables = Variables(point);
            var waypoints = Value(areas[area], "WaypointList").EnumerateArray().ToArray();
            if (variables.TryGetValue("ECHANI_HOST", out var host) && !string.IsNullOrEmpty(host.GetString()))
            {
                var hostTag = host.GetString()!;
                hosts.Add((hostTag, area));
                var resident = Value(areas[area], "Creature List").EnumerateArray()
                    .Single(creature => Value(creature, "Tag").GetString() == hostTag);
                Variables(point)["ECHANI_SCENE"].GetString().Should().NotBeNullOrEmpty();
                Distance(point, resident).Should().BeLessThanOrEqualTo(8,
                    $"{hostTag} must be within the controller's eight-meter scene range");
                if (hostTag == "es_oq_cerin")
                {
                    variables["ECHANI_SCENE"].GetString().Should().Be("cloth");
                    Variables(resident).Should().NotContainKey("ESHAN_PATROL_ROUTE");
                }
                else
                {
                    var patrol = Variables(resident)["ESHAN_PATROL_ROUTE"].GetString()!
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    patrol.Should().NotBeEmpty();
                    foreach (var patrolTag in patrol)
                    {
                        var patrolPoint = waypoints.Single(waypoint => Value(waypoint, "Tag").GetString() == patrolTag);
                        (Distance(point, patrolPoint) + 0.75).Should().BeLessThanOrEqualTo(8,
                            $"{hostTag} must remain within scene range at {patrolTag}, including patrol arrival tolerance");
                    }
                }
                if (hostTag == "es_oq_sera")
                    variables["ECHANI_SCENE"].GetString().Should().Be("grove");
            }

            if (variables.TryGetValue("ECHANI_TRANSFER", out var transfer))
            {
                var destination = transfer.GetString()!;
                transfers.Add(destination);
                if (destination == "WP_eshan_city_tunright")
                    break;

                var entranceTag = area == street ? "cer_shop_out" : "cer_shop_in";
                var entrance = waypoints.Single(waypoint => Value(waypoint, "Tag").GetString() == entranceTag);
                Distance(point, entrance).Should().BeLessThan(0.1, "the monks use the existing shop doorway");
                points[variables["ECHANI_NEXT"].GetString()!].Area.Should().Be(area == street ? shop : street);
            }
            current = variables["ECHANI_NEXT"].GetString()!;
        }

        transfers.Should().Equal("cer_shop_in", "cer_shop_out", "WP_eshan_city_tunright");
        hosts.Should().Equal(("es_oq_ilya", street), ("es_oq_cerin", shop),
            ("es_oq_toren", street), ("es_oq_sera", street));
    }

    private static double Distance(JsonElement first, JsonElement second) =>
        Math.Sqrt(new[] { "XPosition", "YPosition", "ZPosition" }.Sum(field =>
            Math.Pow(Value(first, field).GetDouble() - Value(second, field).GetDouble(), 2)));

    [TestCase("es_monk_path_064", "es_monk_path_068")]
    [TestCase("es_monk_path_072", "es_monk_path_075")]
    public void KeshPeaks_WalksTheEntranceAndClimbInBothDirections(string start, string finish)
    {
        var area = Read("Module/git/pw_sc_eskeshpeak.git.json");
        var points = Value(area, "WaypointList").EnumerateArray()
            .Where(point => Value(point, "Tag").GetString()!.StartsWith("es_monk_path_"))
            .ToDictionary(point => Value(point, "Tag").GetString()!);
        var visited = new HashSet<string>();
        var current = start;
        while (current != finish)
        {
            visited.Add(current).Should().BeTrue("the mountain walk must reach its destination");
            var point = points[current];
            var variables = Variables(point);
            variables.Should().NotContainKey("ECHANI_TRANSFER",
                "the climb uses the connected mountainside, not the separate lower approach's teleporters");
            Value(point, "YPosition").GetDouble().Should().BeGreaterThan(70,
                "the entrance and spa are connected across the northern mountainside");
            var next = variables["ECHANI_NEXT"].GetString()!;
            points.Should().ContainKey(next);
            var distance = Math.Sqrt(new[] { "XPosition", "YPosition", "ZPosition" }.Sum(field =>
                Math.Pow(Value(point, field).GetDouble() - Value(points[next], field).GetDouble(), 2)));
            distance.Should().BeLessThan(16, "short walking targets keep the group on the authored climb");
            current = next;
        }
        visited.Count.Should().BeGreaterThan(10, "the old route attempted long moves between disconnected approaches");
        if (start == "es_monk_path_064")
            Variables(points["es_monk_path_065"])["ECHANI_SCENE"].GetString().Should().Be("peaks");
        else
            Variables(points[finish])["ECHANI_TRANSFER"].GetString().Should().Be("WP_eshan_to_keshpeaks");
    }

    [TestCase("es_monk_path_012", "es_monk_path_river_up_lower", "es_monk_path_river_up_upper", "es_monk_path_013", true)]
    [TestCase("es_monk_path_026", "es_monk_path_river_down_upper", "es_monk_path_river_down_lower", "es_monk_path_027", false)]
    public void Riverway_UsesBothRampLandings(string start, string firstLanding, string secondLanding, string finish, bool uphill)
    {
        var area = Read("Module/git/pw_sc_esh_riverw.git.json");
        var points = Value(area, "WaypointList").EnumerateArray()
            .Where(point => Value(point, "Tag").GetString()!.StartsWith("es_monk_path_"))
            .ToDictionary(point => Value(point, "Tag").GetString()!);
        Variables(points[start])["ECHANI_NEXT"].GetString().Should().Be(firstLanding);
        Variables(points[firstLanding])["ECHANI_NEXT"].GetString().Should().Be(secondLanding);
        Variables(points[secondLanding])["ECHANI_NEXT"].GetString().Should().Be(finish);

        var upper = points[uphill ? secondLanding : firstLanding];
        var lower = points[uphill ? firstLanding : secondLanding];
        Value(upper, "XPosition").GetDouble().Should().BeInRange(47, 50);
        Value(lower, "XPosition").GetDouble().Should().BeInRange(61, 64);
        Value(upper, "ZPosition").GetDouble().Should().BeApproximately(5, 0.01);
        Value(lower, "ZPosition").GetDouble().Should().BeApproximately(0, 0.01);
        foreach (var landing in new[] { upper, lower })
        {
            Value(landing, "YPosition").GetDouble().Should().BeApproximately(84.5, 0.1,
                "both landings align with the walkable center between the ramp's arch supports");
            Variables(landing)["ECHANI_SCENE"].GetString().Should().BeEmpty();
            Variables(landing).Should().NotContainKey("ECHANI_TRANSFER");
        }
    }


    [Test]
    public void Route_IsOneClosedLoopAndEveryAreaChangeHasAnExistingTransferDestination()
    {
        var points = new Dictionary<string, (string Area, JsonElement Point)>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "Module/git"), "*.git.json"))
        {
            // Only Eshan areas carry the authored monk route.
            if (!new[] { "esh", "es_", "sc_es" }.Any(part => Path.GetFileName(file).Contains(part))) continue;
            var area = JsonDocument.Parse(File.ReadAllBytes(file)).RootElement;
            if (!area.TryGetProperty("WaypointList", out var list)) continue;
            foreach (var point in list.GetProperty("value").EnumerateArray())
            {
                var tag = Value(point, "Tag").GetString()!;
                if (Path.GetFileName(file) == "pw_ar_sc_eshanto.git.json")
                    tag.Should().NotStartWith("es_monk_", "the monks' route excludes Verdant Crown");
                if (tag.StartsWith("es_monk_path_")) points.TryAdd(tag, (file, point)).Should().BeTrue();
                else if (!points.ContainsKey(tag)) points.Add(tag, (file, point));
            }
        }
        var visited = new HashSet<string>();
        var current = "es_monk_path_000";
        while (visited.Add(current))
        {
            var (area, point) = points[current];
            var variables = Variables(point);
            var next = variables["ECHANI_NEXT"].GetString()!;
            points.Should().ContainKey(next);
            if (variables.TryGetValue("ECHANI_TRANSFER", out var transfer))
            {
                points.Should().ContainKey(transfer.GetString()!);
                points[transfer.GetString()!].Area.Should().Be(points[next].Area);
            }
            else points[next].Area.Should().Be(area, "ordinary movement cannot cross an area boundary");
            current = next;
        }
        current.Should().Be("es_monk_path_000");
        visited.Count.Should().Be(points.Keys.Count(tag => tag.StartsWith("es_monk_path_")));
    }
}
