using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Tests.Feature;

public class TeleportPlaceableConfigurationTests
{
    private const string PartyTeleportVariable = "TELEPORT_PARTY_MEMBERS";

    [Test]
    public void TradeConcourseWarehouse_RestrictsEntryAndProvidesAnExitAfterDoorRelocks()
    {
        var root = FindRepositoryRoot();
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName, "Module", "git", "veles_tradecon.git.json")));
        var area = document.RootElement;
        var doors = area.GetProperty("Door List").GetProperty("value").EnumerateArray().ToArray();
        var entrance = doors.Single(door => GetString(door, "Tag") == "concourse_warehouse_door");

        GetString(entrance, "KeyName").Should().Be("Key_Smuggler_1");
        entrance.GetProperty("KeyRequired").GetProperty("value").GetInt32().Should().Be(1);
        entrance.GetProperty("Locked").GetProperty("value").GetInt32().Should().Be(1);
        GetString(entrance, "OnOpen").Should().Be(ScriptName.OnDoorAutoRelockOpen);
        GetString(entrance, "OnClosed").Should().Be(ScriptName.OnDoorAutoRelockClosed);
        doors.Where(door => GetString(door, "Tag") != "concourse_warehouse_door")
            .Should().OnlyContain(door => GetString(door, "OnOpen") == string.Empty &&
                                         GetString(door, "OnClosed") == string.Empty);

        var exit = area.GetProperty("Placeable List").GetProperty("value").EnumerateArray()
            .Single(placeable => GetString(placeable, "Tag") == "concourse_warehouse_exit");
        GetString(exit, "OnUsed").Should().Be(ScriptName.OnPlaceableTeleport);
        GetLocalInt(exit, "KEY_ITEM_ID").Should().Be(0);
        GetLocalString(exit, "DESTINATION").Should().Be("V_Warehouse_To_Concourse");
        EnumerateTags(area).Should().Contain(GetString(entrance, "LinkedTo"))
            .And.Contain(GetLocalString(exit, "DESTINATION"));
    }

    [TestCase("esh_prismgrotto", "eu_d_hearta", "esh_cindernexus", "eu_w_heartb", "You feel a strong sense of wrongness below.")]
    [TestCase("esh_cindernexus", "eu_d_heartb", "esh_prismgrotto", "eu_w_hearta", "")]
    public void CinderheartPassage_UsesClickablePersonalTravelWithAWarningOnEntry(
        string source, string deviceTag, string destination, string landingTag, string warning)
    {
        using var departure = ReadArea(source);
        using var arrival = ReadArea(destination);
        var device = AssertPersonalPassage(departure, deviceTag, arrival, landingTag);
        GetLocalString(device, "TELEPORT_WARNING").Should().Be(warning);
        // Keep the Prism's original gate; the Nexus uses the taller stock Tatooine door.
        var fromPrism = deviceTag == "eu_d_hearta";
        AssertInvisibleTargetBesideScenery(departure, device, fromPrism ? 20448 : 30303, allowScaledFacade: fromPrism);
    }

    [Test]
    public void CinderheartReturnGallery_LeavesTheTravelAndFightLanesClear()
    {
        using var nexus = ReadArea("esh_cindernexus");
        using var editor = ReadArea("esh_cindernexus", "gic");
        var placeables = Objects(nexus, "Placeable List").ToArray();
        var editorNotes = Objects(editor, "Placeable List").ToArray();
        editorNotes.Length.Should().Be(placeables.Length, "the Toolset pairs placeable comments by index");

        JsonElement Find(string tag) => placeables.Single(obj => GetString(obj, "Tag") == tag);
        var destination = Find("eu_d_heartb");
        var door = Find("eu_v_heartb");
        Number(door, "Appearance").Should().Be(30303, "the stock Tatooine leaf is taller than the old stone door");
        door.TryGetProperty("VisualTransform", out _).Should().BeFalse("the larger door is native-size");
        var arch = Find("eu_nx_triumph");
        var backing = Find("eu_nx_backing");
        var center = Number(arch, "X");

        Number(destination, "X").Should().Be(center);
        Number(destination, "Y").Should().BeApproximately(19.35, 0.001);
        Number(door, "X").Should().BeApproximately(center, 0.15);
        Number(door, "Y").Should().BeLessThan(Number(destination, "Y") - 2);
        Number(backing, "X").Should().Be(Number(door, "X"));
        Number(backing, "Y").Should().BeLessThan(Number(door, "Y") - 0.5);
        Number(backing, "Z").Should().BeGreaterThan(0.85, "the opaque stone closes the peak of the tall stock arch");

        foreach (var (west, east, appearance) in new[]
                 {
                     ("eu_nx_arc_w", "eu_nx_arc_e", 2185),
                     ("eu_nx_corner_w", "eu_nx_corner_e", 2185),
                     ("eu_nx_jamb_w", "eu_nx_jamb_e", 30020),
                     ("eu_nx_brazier_w", "eu_nx_brazier_e", 30013),
                     ("eu_nx_glow_w", "eu_nx_glow_e", 9443),
                 })
        {
            var a = Find(west);
            var b = Find(east);
            Number(a, "X").Should().BeLessThan(center - 1.5);
            Number(b, "X").Should().BeApproximately(2 * center - Number(a, "X"), 0.001);
            Number(a, "Y").Should().BeApproximately(Number(b, "Y"), 0.001);
            Number(a, "Appearance").Should().Be(appearance);
            Number(b, "Appearance").Should().Be(appearance);
        }

        foreach (var stock in new[]
                 {
                     arch, Find("eu_nx_arc_w"), Find("eu_nx_arc_e"), Find("eu_nx_corner_w"),
                     Find("eu_nx_corner_e"), Find("eu_nx_jamb_w"), Find("eu_nx_jamb_e")
                 })
        {
            stock.TryGetProperty("VisualTransform", out _).Should().BeFalse("the arches and columns keep their original proportions");
        }

        Number(Find("eu_nx_corner_w"), "X").Should().BeLessThan(Number(Find("eu_nx_arc_w"), "X") - 4.5);
        Number(Find("eu_nx_corner_w"), "Y").Should().BeGreaterThan(Number(Find("eu_nx_arc_w"), "Y") + 5);

        foreach (var scenery in new[]
                 {
                     arch, door, backing, Find("eu_nx_arc_w"), Find("eu_nx_arc_e"), Find("eu_nx_corner_w"),
                     Find("eu_nx_corner_e"), Find("eu_nx_jamb_w"), Find("eu_nx_jamb_e"), Find("eu_nx_brazier_w"), Find("eu_nx_brazier_e"),
                     Find("eu_nx_glow_w"), Find("eu_nx_glow_e")
                 })
        {
            Number(scenery, "Y").Should().BeLessThan(27, "the entrance composition must stay out of the open raid floor");
            Number(scenery, "Useable").Should().Be(0);
            GetString(scenery, "OnUsed").Should().BeEmpty();
            GetString(scenery, "OnClick").Should().BeEmpty();
            if (scenery.TryGetProperty("VisualTransform", out _))
            {
                Number(scenery, "Static").Should().Be(0, "the client ignores an instance scale on static props");
                Number(scenery, "Plot").Should().Be(1);
            }

            var index = Array.IndexOf(placeables, scenery);
            GetString(editorNotes[index], "Comment").Should().Be(GetLocalizedString(scenery, "LocName"));
        }
    }



    [Test]
    public void SilverGateMedbay_HasASeparateExitControlBesideTheWorkingDoor()
    {
        using var medbay = ReadArea("pw_sc_sg_medbay");
        using var medbayEditor = ReadArea("pw_sc_sg_medbay", "gic");
        Objects(medbayEditor, "Placeable List").Count().Should().Be(Objects(medbay, "Placeable List").Count());
        using var district = ReadArea("pw_ar_sc_eshanci");
        var control = AssertPersonalPassage(medbay, "sgm_exit_control", district, "sgm_medbay_out");
        var door = AssertPersonalPassage(medbay, "sgm_medbay_exit", district, "sgm_medbay_out");
        AssertPersonalPassage(district, "sgm_medbay_entry", medbay, "sgm_medbay_in");

        GetLocalizedString(control, "LocName").Should().ContainEquivalentOf("Exit Teleporter").And.ContainEquivalentOf("Silver Gate");
        Number(control, "Appearance").Should().Be(479, "the dedicated exit uses the stock invisible click target");
        AssertInvisibleTargetBesideScenery(medbay, door, 30092);
        var distance = Math.Sqrt(new[] { "X", "Y", "Z" }.Sum(axis => Math.Pow(Number(control, axis) - Number(door, axis), 2)));
        distance.Should().BeInRange(0.8, 12, "the control must be easy to find and separately clickable in the entrance lobby");

        var exitNote = Objects(medbay, "WaypointList")
            .Single(point => GetLocalizedString(point, "MapNote") == "Exit to Silver Gate District");
        Number(exitNote, "HasMapNote").Should().Be(1);
        Number(exitNote, "MapNoteEnabled").Should().Be(1);
        var mapDistance = Math.Sqrt(new[] { "X", "Y" }.Sum(axis =>
            Math.Pow(Number(exitNote, axis + "Position") - Number(control, axis), 2)));
        mapDistance.Should().BeLessThan(3, "the map pin marks the teleporter itself");
    }

    [Test]
    public void CinderheartUnderground_OnlyConnectsToShatterveinAndScraplands()
    {
        var root = FindRepositoryRoot();
        var underground = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "esh_ruindescent", "esh_prismgrotto", "esh_sluicemkt", "esh_cindernexus"
        };
        var destinationTags = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var links = new List<(string Source, string Destination)>();
        using var module = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root.FullName, "Module", "ifo", "module.ifo.json"), System.Text.Encoding.Latin1));

        foreach (var entry in Objects(module, "Mod_Area_list"))
        {
            var area = GetString(entry, "Area_Name");
            var path = Path.Combine(root.FullName, "Module", "git", $"{area}.git.json");
            using var git = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var field in new[] { "Door List", "TriggerList", "WaypointList", "Placeable List" })
            {
                foreach (var obj in Objects(git, field))
                {
                    var tag = GetString(obj, "Tag");
                    if (!string.IsNullOrEmpty(tag))
                    {
                        if (!destinationTags.TryGetValue(tag, out var areas))
                            destinationTags[tag] = areas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        areas.Add(area);
                    }

                    var destination = field == "Placeable List" && GetString(obj, "OnUsed") == ScriptName.OnPlaceableTeleport
                        ? GetLocalString(obj, "DESTINATION")
                        : GetString(obj, "LinkedTo");
                    if (!string.IsNullOrEmpty(destination))
                        links.Add((area, destination));
                }
            }
        }

        var boundary = links
            .Where(link => destinationTags.ContainsKey(link.Destination))
            .SelectMany(link => destinationTags[link.Destination].Select(target => (link.Source, Target: target)))
            .Where(link => underground.Contains(link.Source) != underground.Contains(link.Target))
            .Distinct()
            .ToArray();
        boundary.Should().BeEquivalentTo(new[]
        {
            ("pw_sc_esvein", "esh_ruindescent"),
            ("esh_ruindescent", "pw_sc_esvein"),
            ("sc_esscraplands", "esh_sluicemkt"),
            ("esh_sluicemkt", "sc_esscraplands")
        });
    }

    [TestCase("sc_esscraplands", "eu_d_scrapa", "esh_sluicemkt", "eu_w_scrapb")]
    [TestCase("esh_sluicemkt", "eu_d_scrapb", "sc_esscraplands", "eu_w_scrapa")]
    [TestCase("esh_sluicemkt", "eu_d_ferryb", "esh_prismgrotto", "eu_w_ferrya")]
    [TestCase("esh_prismgrotto", "eu_d_ferrya", "esh_sluicemkt", "eu_w_ferryb")]
    [TestCase("esh_ruindescent", "eu_d_prisma", "esh_prismgrotto", "eu_w_prismb")]
    [TestCase("esh_prismgrotto", "eu_d_prismb", "esh_ruindescent", "eu_w_prisma")]
    public void CinderheartApproach_PreservesBothTravelPaths(
        string source, string deviceTag, string destination, string landingTag)
    {
        using var departure = ReadArea(source);
        using var arrival = ReadArea(destination);
        var device = AssertPersonalPassage(departure, deviceTag, arrival, landingTag);
        if (deviceTag is "eu_d_ferrya" or "eu_d_ferryb")
        {
            GetLocalizedString(device, "LocName").Should().StartWith("Freight Lift to ");
            AssertInvisibleTargetBesideScenery(departure, device, 31607, maxDistance: 4);
        }
    }

    [Test]
    public void Shattervein_ReturnPassageUsesInvisibleTargetInFrontOfSwtorGate()
    {
        using var cavern = ReadArea("pw_sc_esvein");
        using var descent = ReadArea("esh_ruindescent");
        using var metadata = ReadArea("pw_sc_esvein", "gic");
        var target = AssertPersonalPassage(cavern, "eu_d_spirea", descent, "eu_w_spireb");
        AssertPersonalPassage(descent, "eu_d_spireb", cavern, "eu_w_spirea");
        AssertInvisibleTargetBesideScenery(cavern, target, 32077);
        var gate = Objects(cavern, "Placeable List").Single(obj => GetString(obj, "Tag") == "esh_spire_sealed_gate");
        Number(gate, "X").Should().Be(Number(target, "X"));
        Number(target, "Y").Should().BeLessThan(Number(gate, "Y"));
        Objects(metadata, "Placeable List").Count().Should().Be(Objects(cavern, "Placeable List").Count());
    }

    [TestCase("esh_cindernexus", 1)]
    [TestCase("esh_prismgrotto", 3)]
    [TestCase("esh_ruindescent", 3)]
    [TestCase("esh_sluicemkt", 3)]
    [TestCase("pw_sc_es_grandct", 0)]
    [TestCase("pw_sc_es_moongdn", 0)]
    [TestCase("pw_sc_hclibrary", 0)]
    [TestCase("pw_sc_sg_medbay", 2)]
    public void NewEshanAreas_UseStockInvisibleTeleporters(string area, int expectedCount)
    {
        using var git = ReadArea(area);
        var placeables = Objects(git, "Placeable List").ToArray();

        var teleporters = placeables
            .Where(obj => GetString(obj, "OnUsed") == ScriptName.OnPlaceableTeleport).ToArray();
        teleporters.Should().HaveCount(expectedCount);
        teleporters.Should().OnlyContain(obj => Number(obj, "Appearance") == 479);
    }

    private static void AssertInvisibleTargetBesideScenery(
        JsonDocument departure, JsonElement device, int sceneryAppearance, bool allowScaledFacade = false, double maxDistance = 3)
    {
        Number(device, "Appearance").Should().Be(479,
            "tele_obj uses the stock large invisible object for its click target");
        var scenery = Objects(departure, "Placeable List").Where(obj =>
            Number(obj, "Appearance") == sceneryAppearance &&
            new[] { "X", "Y", "Z" }.Sum(axis => Math.Pow(Number(obj, axis) - Number(device, axis), 2)) <= maxDistance * maxDistance);
        // The engine ignores an instance scale on static placeables.
        scenery.Should().Contain(obj => (Number(obj, "Static") == 1 || (allowScaledFacade && HasScaledFacade(obj)))
            && Number(obj, "Useable") == 0 && GetString(obj, "OnUsed") == "" && GetString(obj, "OnClick") == "",
            "the visible scenery must mark the click target without handling the transition");
    }

    private static bool HasScaledFacade(JsonElement obj) => Number(obj, "Plot") == 1 &&
        obj.TryGetProperty("VisualTransform", out var transform) && new[] { "ScaleX", "ScaleY", "ScaleZ" }.Any(axis =>
            transform.GetProperty("value").TryGetProperty(axis, out _) && Number(transform.GetProperty("value"), axis) > 1);

    private static JsonElement AssertPersonalPassage(JsonDocument departure, string deviceTag, JsonDocument arrival, string landingTag)
    {
        var device = Objects(departure, "Placeable List").Single(obj => GetString(obj, "Tag") == deviceTag);
        Number(device, "Static").Should().Be(0);
        Number(device, "Useable").Should().Be(1);
        GetString(device, "OnUsed").Should().Be(ScriptName.OnPlaceableTeleport);
        GetLocalInt(device, PartyTeleportVariable).Should().Be(0);
        GetLocalString(device, "DESTINATION").Should().Be(landingTag);
        Objects(arrival, "WaypointList").Should().ContainSingle(point => GetString(point, "Tag") == landingTag);

        var nativeTargets = Objects(arrival, "WaypointList").Concat(Objects(arrival, "Door List"))
            .Select(obj => GetString(obj, "Tag")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nativeLinks = Objects(departure, "TriggerList").Concat(Objects(departure, "Door List"))
            .Select(obj => GetString(obj, "LinkedTo"));
        nativeLinks.Should().NotContain(link => nativeTargets.Contains(link),
            "a native transition would let players bypass the clickable passage");
        return device;
    }

    private static JsonDocument ReadArea(string area, string type = "git") => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(FindRepositoryRoot().FullName, "Module", type, $"{area}.{type}.json")));

    private static JsonElement.ArrayEnumerator Objects(JsonDocument area, string field) =>
        area.RootElement.GetProperty(field).GetProperty("value").EnumerateArray();

    private static double Number(JsonElement obj, string field) => obj.GetProperty(field).GetProperty("value").GetDouble();

    [Test]
    public void TeleportPlaceables_DefinePartyTeleportFlag()
    {
        var teleportObjects = LoadTeleportObjects();

        teleportObjects.Should().NotBeEmpty();
        teleportObjects.Should().OnlyContain(teleport => teleport.PartyTeleportFlag.HasValue);
    }

    [Test]
    public void CapstoneAccessGates_AreOnlyTeleportPlaceablesOptedIntoPartyTeleport()
    {
        var enabledTeleporters = LoadTeleportObjects()
            .Where(teleport => teleport.PartyTeleportFlag == 1)
            .Select(teleport => $"{NormalizePath(teleport.RelativePath)}|{teleport.Name}|{teleport.Destination}|{teleport.TemplateResRef}|{teleport.Tag}")
            .ToArray();

        enabledTeleporters.Should().BeEquivalentTo(new[]
        {
            "Module/git/veles_sewers.git.json|Enter Sewers Depths|VISC_SEWER_DEPTHS_INSIDE|tele_obj|tele_obj",
            "Module/git/veles_sheriff.git.json|Veles Militia Annex|VELES_ANNEX_ENTRY|tele_obj|tele_obj",
            "Module/git/hutlar_testsite.git.json|Jedi Trial Halls|pw_sc_jedihalls_entry|tele_obj|tele_obj",
            "Module/git/tat_anc_nminecli.git.json|Forge Caverns|pw_sc_forgecav_entry|tele_obj|tele_obj",
            "Module/git/tat_anc_rckpass2.git.json|Anchorhead Canyon Range|pw_sc_canyonrng_entry|tele_obj|tele_obj",
            "Module/git/sol_hutlarqcanyo.git.json|Qion Test Site|pw_sc_qiontest_entry|tele_obj|tele_obj",
            "Module/git/moncaladungeon1.git.json|Sith Crypt Depths|pw_sc_cryptdeep_entry|tele_obj|tele_obj",
            "Module/git/viscaranwswamp.git.json|Republic Engineering Bunker|pw_sc_repubeng_entry|tele_obj|tele_obj",
            "Module/git/dath_tarnjungles.git.json|Tarn Jungle Preserve|pw_sc_tarnpres_entry|tele_obj|tele_obj",
            "Module/git/moncalacifacilit.git.json|Medical Sublevel|to_medsublevel|tele_obj|tele_obj",
            "Module/git/dathgrottocavern.git.json|Enter the Grotto Apex Den|DATH_APEX_DEN_INSIDE|tele_obj|tele_obj",
            "Module/git/pw_ar_nsficlub.git.json|[Back Rooms]|SMUG_BACKROOMS|tele_obj|tele_obj",
            "Module/git/czs220_maintlvl.git.json|Enter the Breaker Bay|CZ220_MAINT_ENTRANCE_BREAKER|tele_obj|tele_obj",
            "Module/git/pw_ar_narscorpd.git.json|[Enter Czerka Weapons Testing Facility]|SMUG_CZERKA_WEAPONS_TEST_ENT|tele_obj|tele_obj",
        });

        LoadTeleportObjects()
            .Where(teleport => teleport.PartyTeleportFlag != 1)
            .Should()
            .OnlyContain(teleport => teleport.PartyTeleportFlag == 0);
    }

    // Teleporters whose destinations have never been built (missing districts, interiors, or an
    // inbound route that no longer exists). They fail with the in-game "inform an admin" message
    // today; resolving them needs a content decision (build the destination or remove the
    // placeable), not a retarget. Keyed by "relative path|LocName".
    private static readonly string[] KnownUnbuiltTeleporters =
    {
        "Module/git/druz_shalim.git.json|Invisible Object (Large)|Druzer_Starport_Inside",
    };

    [Test]
    public void TeleportPlaceables_DestinationsResolveToExistingTags()
    {
        var root = FindRepositoryRoot();
        var knownTags = Directory
            .EnumerateFiles(Path.Combine(root.FullName, "Module", "git"), "*.json", SearchOption.AllDirectories)
            .SelectMany(path =>
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                return EnumerateTags(document.RootElement).ToArray();
            })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var placedTeleports = LoadTeleportObjects()
            .Where(teleport => NormalizePath(teleport.RelativePath).StartsWith("Module/git/"))
            .ToArray();

        placedTeleports.Should().NotBeEmpty();
        var broken = placedTeleports
            .Where(teleport => !KnownUnbuiltTeleporters.Contains(
                $"{NormalizePath(teleport.RelativePath)}|{teleport.Name}|{teleport.Destination}",
                StringComparer.OrdinalIgnoreCase))
            .Where(teleport => string.IsNullOrWhiteSpace(teleport.Destination) || !knownTags.Contains(teleport.Destination))
            .Select(teleport => $"{NormalizePath(teleport.RelativePath)}|{teleport.Name}|DESTINATION='{teleport.Destination}'")
            .ToArray();

        broken.Should().BeEquivalentTo(
            Array.Empty<string>(),
            "every placed teleport's DESTINATION local string must match the tag of an object placed somewhere in Module/git");
    }

    private static IEnumerable<string> EnumerateTags(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var tag = GetString(element, "Tag");
            if (!string.IsNullOrEmpty(tag))
            {
                yield return tag;
            }

            foreach (var property in element.EnumerateObject())
            {
                foreach (var nested in EnumerateTags(property.Value))
                {
                    yield return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                foreach (var nested in EnumerateTags(item))
                {
                    yield return nested;
                }
            }
        }
    }

    [Test]
    public void TeleportScript_UsesObjectRangeAndPlayerFacingNamesForPartyTeleport()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "PlaceableScripts.cs"));

        source.Should().Contain("private const float TeleportPartyMemberRange = 8.0f;");
        source.Should().Contain("GetLocalBool(device, \"TELEPORT_PARTY_MEMBERS\")");
        source.Should().Contain("GetDistanceBetween(partyMember, device) > TeleportPartyMemberRange");
        source.Should().Contain("IsInCombatOrHasEnmity(partyMember)");
        source.Should().Contain("PlayerName.GetDisplayName(partyMember, user)");
        source.Should().Contain("You ventured forth with {userName}.");
    }

    private static string NormalizePath(string path)
    {
        return path
            .Replace(Path.DirectorySeparatorChar, '/')
            .Replace(Path.AltDirectorySeparatorChar, '/');
    }

    private static TeleportObject[] LoadTeleportObjects()
    {
        var root = FindRepositoryRoot();
        var searchRoots = new[]
        {
            Path.Combine(root.FullName, "Module", "git"),
            Path.Combine(root.FullName, "Module", "utp"),
        };

        return searchRoots
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories))
            .SelectMany(path => LoadTeleportObjects(root, path))
            .ToArray();
    }

    private static IEnumerable<TeleportObject> LoadTeleportObjects(DirectoryInfo root, string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var relativePath = Path.GetRelativePath(root.FullName, path);

        return EnumerateTeleportObjects(document.RootElement)
            .Select(json => new TeleportObject(
                relativePath,
                GetLocalizedString(json, "LocName"),
                GetString(json, "TemplateResRef"),
                GetString(json, "Tag"),
                GetLocalString(json, "DESTINATION"),
                GetLocalInt(json, PartyTeleportVariable)))
            .ToArray();
    }

    private static IEnumerable<JsonElement> EnumerateTeleportObjects(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (GetString(element, "OnUsed") == "teleport")
            {
                yield return element;
            }

            foreach (var property in element.EnumerateObject())
            {
                foreach (var teleportObject in EnumerateTeleportObjects(property.Value))
                {
                    yield return teleportObject;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                foreach (var teleportObject in EnumerateTeleportObjects(item))
                {
                    yield return teleportObject;
                }
            }
        }
    }

    private static string GetString(JsonElement json, string propertyName)
    {
        return json.TryGetProperty(propertyName, out var property) &&
               property.TryGetProperty("value", out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : string.Empty;
    }

    private static int? GetLocalInt(JsonElement json, string variableName)
    {
        if (!json.TryGetProperty("VarTable", out var varTable) ||
            !varTable.TryGetProperty("value", out var variables) ||
            variables.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var variable in variables.EnumerateArray())
        {
            if (variable.GetProperty("Name").GetProperty("value").GetString() != variableName)
            {
                continue;
            }

            return variable.GetProperty("Value").GetProperty("value").GetInt32();
        }

        return null;
    }

    private static string GetLocalString(JsonElement json, string variableName)
    {
        if (!json.TryGetProperty("VarTable", out var varTable) ||
            !varTable.TryGetProperty("value", out var variables) ||
            variables.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        foreach (var variable in variables.EnumerateArray())
        {
            if (variable.GetProperty("Name").GetProperty("value").GetString() != variableName)
            {
                continue;
            }

            return variable.GetProperty("Value").GetProperty("value").GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string GetLocalizedString(JsonElement json, string propertyName)
    {
        return json.TryGetProperty(propertyName, out var property) &&
               property.TryGetProperty("value", out var value) &&
               value.ValueKind == JsonValueKind.Object &&
               value.TryGetProperty("0", out var text) &&
               text.ValueKind == JsonValueKind.String
            ? text.GetString()!
            : string.Empty;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    private sealed record TeleportObject(
        string RelativePath,
        string Name,
        string TemplateResRef,
        string Tag,
        string Destination,
        int? PartyTeleportFlag);
}
