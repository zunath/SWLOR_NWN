using System.Reflection;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanCitadelLifeTests
{
    private static T Schedule<T>(string method) where T : Delegate =>
        typeof(EshanCitadelLife).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<T>();

    private static readonly Func<int, int, int, int, int> GetScheduleMinute =
        Schedule<Func<int, int, int, int, int>>("GetScheduleMinute");
    private static readonly Func<int, int, int> GetPatrolSlot = Schedule<Func<int, int, int>>("GetPatrolSlot");
    private static readonly Func<int, int, string> GetIvaraStop = Schedule<Func<int, int, string>>("GetIvaraStop");
    private static readonly Func<int, string> GetKeshStop = Schedule<Func<int, string>>("GetKeshStop");
    private delegate int SparringTurn(ref int tick, bool atPracticeMats, bool bothReady);
    private static readonly SparringTurn AdvanceSparring = Schedule<SparringTurn>("AdvanceSparring");
    private static readonly Func<int, string> GetKeeperStop = Schedule<Func<int, string>>("GetKeeperStop");
    private static readonly Func<int, int, int, bool> IsOpen = Schedule<Func<int, int, int, bool>>("IsOpen");
    private static readonly Func<Dictionary<uint, List<uint>>, uint, uint, uint[]> FindRoute =
        Schedule<Func<Dictionary<uint, List<uint>>, uint, uint, uint[]>>("FindRoute");

    [TestCase(7, 2, 59, 6, 449)]
    [TestCase(7, 3, 0, 6, 450)]
    [TestCase(7, 0, 23, 6, 423)]
    [TestCase(7, 0, 24, 6, 424)]
    [TestCase(18, 3, 0, 6, 1110)]
    [TestCase(23, 5, 59, 6, 1439)]
    [TestCase(12, 30, 0, 60, 750)]
    [TestCase(7, 6, 0, 6, 479)]
    public void ScheduleNormalizesTheModuleClock(
        int hour, int elapsedMinute, int elapsedSecond, int minutesPerHour, int expected) =>
        GetScheduleMinute(hour, elapsedMinute, elapsedSecond, minutesPerHour).Should().Be(expected);

    [TestCase(419, 0, -1)]
    [TestCase(420, 0, 0)]
    [TestCase(423, 1, -1)]
    [TestCase(424, 1, 0)]
    [TestCase(460, 0, -1)]
    [TestCase(461, 1, 0)]
    [TestCase(729, 0, 1)]
    [TestCase(1030, 0, 2)]
    [TestCase(1267, 1, 3)]
    public void WatchDispatchesInStaggeredWindows(int minute, int guard, int slot) =>
        GetPatrolSlot(minute, guard).Should().Be(slot);

    [Test]
    public void ResidentsUseMinuteBoundariesAndSeparateDestinations()
    {
        GetIvaraStop(449, 2).Should().Be("iv_home");
        GetIvaraStop(450, 2).Should().Be("iv_dummy");
        GetKeshStop(479).Should().Be("ks_home");
        GetKeshStop(480).Should().Be("ks_mat");
        GetIvaraStop(569, 2).Should().Be("iv_mat");
        GetIvaraStop(570, 2).Should().Be("iv_home");
        GetIvaraStop(720, 3).Should().Be("browse3");
        GetKeshStop(1139).Should().Be("ks_pav");
        GetKeshStop(1140).Should().Be("ks_home");

        GetKeeperStop(419).Should().Be("ta_home");
        GetKeeperStop(420).Should().Be("ta_west");
        GetKeeperStop(780).Should().Be("ta_east");
        GetKeeperStop(1109).Should().Be("ta_east");
        GetKeeperStop(1110).Should().Be("ta_lamp_e");
        GetKeeperStop(1139).Should().Be("ta_lamp_e");
        GetKeeperStop(1140).Should().Be("ta_lamp_w");
        GetKeeperStop(1169).Should().Be("ta_lamp_w");
        GetKeeperStop(1170).Should().Be("ta_home");
    }

    [TestCase("e", 1f)]
    [TestCase("w", -1f)]
    public void GardenKeeperStopsWithinReachAndFacesEachActualLamp(string side, float direction)
    {
        using var garden = Read("Module/git/pw_sc_es_moongdn.git.json");
        var stop = List(garden.RootElement, "WaypointList").Single(
            node => Text(node, "Tag") == $"es_wp_ta_lamp_{side}");
        var lamp = List(garden.RootElement, "Placeable List").Single(
            node => Text(node, "Tag") == $"es_mg_lamp_{side}");
        Value(lamp, "Appearance").GetInt32().Should().Be(32031);
        Value(lamp, "X").GetSingle().Should().BeApproximately(
            Value(stop, "XPosition").GetSingle() + direction * 0.8f, 0.01f);
        Value(lamp, "Y").GetSingle().Should().Be(Value(stop, "YPosition").GetSingle());
        Value(lamp, "Z").GetSingle().Should().Be(Value(stop, "ZPosition").GetSingle());
        Value(stop, "XOrientation").GetSingle().Should().Be(direction);
        Value(stop, "YOrientation").GetSingle().Should().Be(0f);
    }

    [TestCase(479, 8, 17, false)]
    [TestCase(480, 8, 17, true)]
    [TestCase(1019, 8, 17, true)]
    [TestCase(1020, 8, 17, false)]
    [TestCase(599, 10, 18, false)]
    [TestCase(600, 10, 18, true)]
    [TestCase(1080, 10, 18, false)]
    public void ShopsOpenAndCloseAtTheirPostedHours(int minute, int opening, int closing, bool open) =>
        IsOpen(minute, opening, closing).Should().Be(open);

    [Test]
    public void SparringStartsOnArrivalAlternatesAndPausesWithoutLosingTheTurn()
    {
        var tick = 0;
        AdvanceSparring(ref tick, false, true).Should().Be(-1);
        AdvanceSparring(ref tick, true, true).Should().Be(0);
        AdvanceSparring(ref tick, true, true).Should().Be(-1);
        AdvanceSparring(ref tick, true, true).Should().Be(-1);
        AdvanceSparring(ref tick, true, false).Should().Be(-1);
        AdvanceSparring(ref tick, true, true).Should().Be(1);
        AdvanceSparring(ref tick, true, true).Should().Be(-1);
        AdvanceSparring(ref tick, true, true).Should().Be(-1);
        AdvanceSparring(ref tick, true, true).Should().Be(0);
        AdvanceSparring(ref tick, false, false).Should().Be(-1);
        AdvanceSparring(ref tick, true, true).Should().Be(0);
    }

    [Test]
    public void KeshOffersTheGardenGreetingBeforeTheCitadelFallback()
    {
        using var graph = Read("SWLOR.Game.Server/ConversationData/es_gc_kesh.conversation.json");
        AssertRoutes(graph.RootElement.GetProperty("EntryPoints"));
        AssertRoutes(graph.RootElement.GetProperty("Choices").GetProperty("return").GetProperty("Next"));

        static void AssertRoutes(JsonElement routes)
        {
            routes[0].GetProperty("TargetNodeId").GetString().Should().Be("garden_greeting");
            var gate = routes[0].GetProperty("Conditions")[0];
            gate.GetProperty("Key").GetString().Should().Be("condition-local-number");
            gate.GetProperty("Arguments").EnumerateArray().Select(arg => arg.GetString())
                .Should().Equal("area", "es_gc_moon_garden", "=", "1");
            gate.GetProperty("IsNegated").GetBoolean().Should().BeFalse();
            routes[1].GetProperty("TargetNodeId").GetString().Should().Be("greeting");
            routes[1].GetProperty("Conditions").GetArrayLength().Should().Be(0);
        }
    }

    [Test]
    public void ShortestRouteKeepsBothPassageWaypointsInOrder()
    {
        var links = new Dictionary<uint, List<uint>>
        {
            [1] = new() { 2, 5 }, [2] = new() { 1, 3 }, [3] = new() { 2, 4 },
            [4] = new() { 3 }, [5] = new() { 1, 6 }, [6] = new() { 5 }
        };

        FindRoute(links, 1, 4).Should().Equal(1, 2, 3, 4);
        FindRoute(links, 4, 1).Should().Equal(4, 3, 2, 1);
        FindRoute(links, 4, 4).Should().Equal(4);
    }

    [Test]
    public void ScheduledActorsHaveBlueprintsButAreNotOwnedByAreaSpawns()
    {
        using var city = Read("Module/git/pw_sc_es_grandct.git.json");
        using var garden = Read("Module/git/pw_sc_es_moongdn.git.json");
        var actors = List(city.RootElement, "Creature List").Concat(List(garden.RootElement, "Creature List")).ToArray();
        var tags = new[] { "es_gc_captain", "es_gc_sentry", "es_gc_patrol1", "es_gc_patrol2", "es_gc_ivara",
            "es_gc_kesh", "es_gc_mera", "es_gc_venn", "es_mg_tali" };
        foreach (var tag in tags)
        {
            actors.Should().NotContain(node => Text(node, "Tag") == tag);
            using var blueprint = Read($"Module/utc/{tag}.utc.json");
            var actor = blueprint.RootElement;
            Text(actor, "Tag").Should().Be(tag);
            Text(actor, "Subrace").Should().Be("Echani");
            Text(actor, "Conversation").Should().Be(tag);
            Text(actor, "ScriptDialogue").Should().Be("dialog_start");
            Text(actor, "TemplateResRef").Should().Be(tag);
            Value(actor, "Phenotype").GetInt32().Should().Be(0);
            using var graph = Read($"SWLOR.Game.Server/ConversationData/{tag}.conversation.json");
            graph.RootElement.GetProperty("Id").GetString().Should().Be(tag);
        }

        foreach (var post in new[] { "es_wp_hall_captain", "es_wp_hall_sentry" })
            List(city.RootElement, "WaypointList").Count(node => Text(node, "Tag") == post).Should().Be(1);

        var shops = List(city.RootElement, "StoreList").ToArray();
        foreach (var (graphId, storeId) in new[] { ("es_gc_mera", "es_gc_provisions"), ("es_gc_venn", "es_gc_outfitter") })
        {
            var shop = shops.Single(node => Text(node, "Tag") == storeId);
            List(shop, "StoreList").Where(bin => bin.TryGetProperty("ItemList", out _))
                .SelectMany(bin => List(bin, "ItemList")).Should().NotBeEmpty();
            using var graph = Read($"SWLOR.Game.Server/ConversationData/{graphId}.conversation.json");
            var action = graph.RootElement.GetProperty("Choices").GetProperty("shop").GetProperty("Actions")[0];
            action.GetProperty("Arguments")[0].GetString().Should().Be(storeId);
        }

        List(city.RootElement, "WaypointList").Concat(List(garden.RootElement, "WaypointList"))
            .Select(node => Text(node, "Tag")).Where(tag => tag.StartsWith("es_wp_")).Should().OnlyHaveUniqueItems();
    }


    [TestCase(true, true, ActionType.MoveToPoint, true)]
    [TestCase(true, false, ActionType.MoveToPoint, false)]
    [TestCase(true, true, ActionType.DialogObject, false)]
    [TestCase(true, true, ActionType.Invalid, false)]
    [TestCase(false, true, ActionType.MoveToPoint, false)]
    public void InteractionsOnlyInterruptScheduledMovement(
        bool canDrive, bool ownsWalk, ActionType action, bool canStop)
    {
        var resident = typeof(EshanCitadelLife).Assembly.GetType(
            "SWLOR.Game.Server.Feature.EshanCitadelResident")!;
        var stop = resident.GetMethod("CanStopWalk", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<bool, bool, ActionType, bool>>();
        stop(canDrive, ownsWalk, action).Should().Be(canStop);
    }

    [Test]
    public void CitadelAndGardenResidentsHaveUniqueEntriesInTheEshanCreaturePalette()
    {
        using var palette = Read("Module/itp/creaturepalcus.itp.json");
        var list = Value(Value(Value(palette.RootElement, "MAIN")[2], "LIST")[9], "LIST");
        foreach (var tag in new[] { "es_gc_captain", "es_gc_sentry", "es_gc_patrol1", "es_gc_patrol2",
                     "es_gc_ivara", "es_gc_kesh", "es_gc_mera", "es_gc_venn", "es_mg_tali" })
        {
            using var blueprint = Read($"Module/utc/{tag}.utc.json");
            var entry = list.EnumerateArray().Single(node => Text(node, "RESREF") == tag);
            Text(entry, "NAME").Should().Be(Value(blueprint.RootElement, "FirstName").GetProperty("0").GetString());
        }
    }

    private static string Text(JsonElement node, string name) => Value(node, name).GetString()!;
    private static JsonElement Value(JsonElement node, string name) => node.GetProperty(name).GetProperty("value");
    private static JsonElement.ArrayEnumerator List(JsonElement node, string name) => Value(node, name).EnumerateArray();

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;

        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path), Encoding.Latin1));
    }
}
