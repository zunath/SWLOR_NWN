using System.Collections;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.SnippetDefinition;
using SWLOR.Game.Server.Service.AIService;
using SWLOR.Game.Server.Service.ConversationService;
using Animation = SWLOR.NWN.API.NWScript.Enum.Animation;

namespace SWLOR.Game.Server.Tests.Feature;

public class EchaniCommandTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SWLOR.Game.Server.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException();
    }

    private static string Field(JToken npc, string name) => (string)npc[name]!["value"]!;
    private static string Text(JToken npc, string name) => (string)npc[name]!["value"]!["0"]!;
    private static JToken[] Residents() => JObject.Parse(File.ReadAllText(
        Path.Combine(Root(), "Module", "git", "pw_sc_es_cmd.git.json"), Encoding.Latin1))
        ["Creature List"]!["value"]!.ToArray();

    private static ConversationGraph Graph(string id) =>
        JsonConvert.DeserializeObject<ConversationGraph>(File.ReadAllText(
            Path.Combine(Root(), "SWLOR.Game.Server", "ConversationData", id + ".conversation.json")))!;

    [Test]
    public void ResidentsHaveDistinctDescriptionsAndMatchingConversationsOnTheirBlueprints()
    {
        var residents = Residents();
        Assert.That(residents, Has.Length.EqualTo(39));
        Assert.That(residents.Select(npc => Field(npc, "Conversation")), Is.Unique);
        Assert.That(residents.Select(npc => Text(npc, "FirstName")), Is.Unique);
        Assert.That(residents.Select(npc => Text(npc, "Description")), Is.Unique);
        foreach (var npc in residents)
        {
            var resref = Field(npc, "TemplateResRef");
            var blueprint = JObject.Parse(File.ReadAllText(
                Path.Combine(Root(), "Module", "utc", resref + ".utc.json"), Encoding.Latin1));
            foreach (var key in new[] { "FirstName", "Description", "Conversation", "ScriptDialogue" })
                Assert.That(JToken.DeepEquals(npc[key], blueprint[key]), Is.True, $"{resref} {key}");
            Assert.That(Text(npc, "Description"), Is.Not.Empty, resref);
            Assert.That(Field(npc, "ScriptDialogue"), Is.EqualTo("dialog_start"), resref);
            var id = Field(npc, "Conversation");
            Assert.That(id.Length, Is.InRange(1, 16), resref);
            var graph = Graph(id);
            Assert.That(graph.Id, Is.EqualTo(id));
            Assert.That(graph.Title, Is.EqualTo(Text(npc, "FirstName")));
            CheckBranches(graph);
        }
    }

    [Test]
    public void VisitorsHaveDistinctNamesAndPlayableConversationsWithoutPermanentPlacements()
    {
        var residents = Residents();
        var names = residents.Select(npc => Text(npc, "FirstName")).ToHashSet();
        foreach (var id in new[] { "es_cmd_envoy", "es_cmd_farmer", "es_cmd_courier" })
        {
            Assert.That(residents.Any(npc => Field(npc, "TemplateResRef") == id), Is.False, id);
            var npc = JObject.Parse(File.ReadAllText(
                Path.Combine(Root(), "Module", "utc", id + ".utc.json"), Encoding.Latin1));
            foreach (var key in new[] { "Tag", "TemplateResRef", "Conversation" })
                Assert.That(Field(npc, key), Is.EqualTo(id), key);
            Assert.That(Field(npc, "ScriptDialogue"), Is.EqualTo("dialog_start"), id);
            Assert.That((int)npc["Gender"]!["value"]!, Is.EqualTo(1), id);
            Assert.That(Text(npc, "Description"), Is.Not.Empty, id);
            var graph = Graph(id);
            Assert.That(graph.Id, Is.EqualTo(id));
            Assert.That(graph.Title, Is.EqualTo(Text(npc, "FirstName")));
            Assert.That(names.Add(graph.Title), Is.True, id);
            CheckBranches(graph);
        }
    }

    private static ConversationRuntime Runtime(Player player)
    {
        var runtime = new ConversationRuntime();
        runtime.RegisterCondition("condition-completed-quest",
            (_, args) => QuestSnippetDefinition.HasCompletedAll(player, args));
        return runtime;
    }

    [TestCase("es_cmd_guard", "eshan_old_north_road", "old_road", "waystone")]
    [TestCase("es_cmd_cira", "eshan_starwort_hands", "starwort", "Starwort")]
    [TestCase("es_cmd_farmer", "eshan_false_freight_tally", "tally", "flour")]
    [TestCase("es_cmd_courier", "eshan_hunter_trap", "hunters", "Hunters")]
    [TestCase("es_cmd_tirsa", "esh_dispatches", "dispatches", "nine days")]
    [TestCase("es_cmd_council", "esh_wolf_meat", "stores", "Daven")]
    [TestCase("es_cmd_ursa", "esh_chili", "chili", "chili oil")]
    [TestCase("es_cmd_evi", "esh_scout_cache", "convoys", "convoys")]
    [TestCase("es_cmd_signals", "eshan_scout_screen", "receiver", "receiver")]
    [TestCase("es_cmd_captain", "esh_garrison_3", "banners", "banners")]
    public void CommandRecognizesCompletedWorkOnlyAndKeepsTheUsualTopics(
        string id, string quest, string greeting, string detail)
    {
        var graph = Graph(id);
        var player = new Player("visitor");
        var runtime = Runtime(player);
        ConversationSession Start()
        {
            var session = new ConversationSession(graph, new ConversationContext(1, 2), runtime);
            Assert.That(session.Start(), Is.True, id);
            return session;
        }

        var ordinary = Start();
        Assert.That(ordinary.CurrentNode.Id, Is.EqualTo("greeting"));
        player.Quests["unrelated"] = new PlayerQuest { DateLastCompleted = DateTime.UtcNow };
        Assert.That(Start().CurrentNode.Id, Is.EqualTo("greeting"));
        player.Quests[quest] = new PlayerQuest { CurrentState = 1 };
        Assert.That(Start().CurrentNode.Id, Is.EqualTo("greeting"));
        player.Quests[quest].DateLastCompleted = DateTime.UtcNow;
        var recognized = Start();
        Assert.That(recognized.CurrentNode.Id, Is.EqualTo(greeting));
        Assert.That(recognized.CurrentText.Any(block => block.Text.Contains(detail)), Is.True, id);
        Assert.That(recognized.VisibleChoices.Select(choice => choice.Id),
            Is.EqualTo(ordinary.VisibleChoices.Select(choice => choice.Id)));
        player.Quests.Clear();
        Assert.That(Start().CurrentNode.Id, Is.EqualTo("greeting"));
    }

    [Test]
    public void EviIntroducesTheDisagreementBeforeThePlayerCanAskAboutTheAccounts()
    {
        var player = new Player("visitor");
        player.Quests["esh_scout_cache"] = new PlayerQuest { DateLastCompleted = DateTime.UtcNow };
        var session = new ConversationSession(Graph("es_cmd_evi"), new ConversationContext(1, 2), Runtime(player));

        Assert.That(session.Start(), Is.True);
        var greeting = string.Concat(session.CurrentText.Select(block => block.Text));
        Assert.That(greeting, Does.Contain("two drivers").And.Contain("can't agree"));
        Assert.That(session.VisibleChoices.Select(choice => choice.Text.Text), Does.Contain("Where do the accounts differ?"));
    }

    [Test]
    public void BothDoorGuardsCanGreetAtTheArrivalWaypoint()
    {
        var area = JObject.Parse(File.ReadAllText(
            Path.Combine(Root(), "Module", "git", "pw_sc_es_cmd.git.json"), Encoding.Latin1));
        var arrival = area["WaypointList"]!["value"]!.Single(w => Field(w, "Tag") == "wp_esh_cmd_in");
        var scene = typeof(EchaniCommand).Assembly.GetType("SWLOR.Game.Server.Feature.EchaniCommandScene", true)!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var x = (float)arrival["XPosition"]!["value"]!;
        var y = (float)arrival["YPosition"]!["value"]!;
        Assert.That(scene.GetMethod("RoomAt", flags)!.Invoke(null, new object[] { x, y })!.ToString(), Is.EqualTo("Entry"));
        var range = (float)scene.GetField("Earshot", flags)!.GetRawConstantValue()!;
        foreach (var post in new[] { "WestGuard", "EastGuard" })
        {
            var tag = (string)scene.GetField(post, flags)!.GetRawConstantValue()!;
            var guard = area["Creature List"]!["value"]!.Single(npc => Field(npc, "Tag") == tag);
            var dx = x - (float)guard["XPosition"]!["value"]!;
            var dy = y - (float)guard["YPosition"]!["value"]!;
            Assert.That(dx * dx + dy * dy, Is.LessThanOrEqualTo(range * range), tag);
        }
    }

    private static void CheckBranches(ConversationGraph graph)
    {
        var visited = new HashSet<string>();
        foreach (var entry in graph.EntryPoints)
        {
            var player = new Player("visitor");
            foreach (var quest in entry.Conditions.SelectMany(condition => condition.Arguments))
                player.Quests[quest] = new PlayerQuest { DateLastCompleted = DateTime.UtcNow };
            visited.UnionWith(Traverse(graph, Runtime(player), entry.TargetNodeId));
        }
        Assert.That(visited, Is.EquivalentTo(graph.Nodes.Keys), graph.Id);
    }

    private static HashSet<string> Traverse(ConversationGraph graph, ConversationRuntime runtime, string greeting)
    {
        var paths = new Queue<int[]>();
        var seen = new HashSet<string>();
        paths.Enqueue(Array.Empty<int>());
        while (paths.TryDequeue(out var path))
        {
            var session = new ConversationSession(graph, new ConversationContext(1, 2), runtime);
            Assert.That(session.Start(), Is.True, graph.Id);
            Assert.That(session.CurrentNode.Id, Is.EqualTo(greeting), graph.Id);
            foreach (var choice in path)
                session.SelectChoice(choice);
            Assert.That(session.HasEnded, Is.False, graph.Id);
            if (!seen.Add(session.CurrentNode.Id)) continue;

            var options = session.VisibleChoices.ToList();
            var exit = options.FindIndex(option => option.EndsConversation);
            Assert.That(exit, Is.GreaterThanOrEqualTo(0), graph.Id);
            Assert.That(options.Count(option => !option.EndsConversation),
                Is.GreaterThanOrEqualTo(path.Length == 0 ? 2 : 1), graph.Id);
            for (var i = 0; i < options.Count; i++)
                if (!options[i].EndsConversation)
                    paths.Enqueue(path.Append(i).ToArray());
            session.SelectChoice(exit);
            Assert.That(session.HasEnded, Is.True, graph.Id);
        }
        return seen;
    }

    [TestCase(true, AIFlag.ReturnHome, AIFlag.None, AIFlag.ReturnHome)]
    [TestCase(true, AIFlag.RandomWalk | AIFlag.ReturnHome, AIFlag.RandomWalk, AIFlag.ReturnHome)]
    [TestCase(true, AIFlag.RandomWalk, AIFlag.RandomWalk, AIFlag.None)]
    [TestCase(true, AIFlag.None, AIFlag.None, AIFlag.None)]
    [TestCase(false, AIFlag.ReturnHome, AIFlag.ReturnHome, AIFlag.None)]
    public void WalksPauseOnlyTheSpawnedResidentsReturnHomeFlag(
        bool resident, AIFlag initial, AIFlag active, AIFlag paused)
    {
        var walk = typeof(EchaniCommand).Assembly.GetType("SWLOR.Game.Server.Feature.EchaniCommandWalk", true)!;
        var plan = walk.GetMethod("PlanWalkFlags", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<AIFlag, bool, (AIFlag Active, AIFlag Paused)>>();
        Assert.That(plan(initial, resident), Is.EqualTo((active, paused)));
    }

    [Test]
    public void EachVisitorAttendsHerOwnBriefingAndTheRosterWraps()
    {
        var sceneType = typeof(EchaniCommand).Assembly.GetType("SWLOR.Game.Server.Feature.EchaniCommandScene", true)!;
        var visit = sceneType.GetMethod("PlanVisit", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<bool, int, int, (int Visitor, int Next, int Pending)>>();
        var cursor = 0;
        foreach (var visitor in new[] { 0, 1, 2, 0 })
        {
            var entrance = visit(false, cursor, 0);
            Assert.That(entrance.Visitor, Is.EqualTo(visitor));
            var briefing = visit(true, entrance.Next, entrance.Pending);
            Assert.That(briefing, Is.EqualTo((visitor, entrance.Next, 0)));
            Assert.That(visit(true, cursor, 0), Is.EqualTo(briefing));
            cursor = briefing.Next;
        }
    }

    [Test]
    public void EveryResidentSpeaksWithNearbyColleagues()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var sceneType = typeof(EchaniCommand).Assembly.GetType("SWLOR.Game.Server.Feature.EchaniCommandScene", true)!;
        var roomAt = sceneType.GetMethod("RoomAt", flags, new[] { typeof(float), typeof(float) })!;
        var exchanges = (IDictionary)typeof(EchaniCommand).GetField("Exchanges", flags)!.GetValue(null)!;
        var people = Residents().ToDictionary(npc => Field(npc, "Tag"), npc =>
            (X: (float)npc["XPosition"]!["value"]!, Y: (float)npc["YPosition"]!["value"]!));
        var speakers = new HashSet<string>();
        var expressiveSpeakers = new HashSet<string>();
        var count = 0;
        foreach (DictionaryEntry room in exchanges)
        {
            var scenes = ((string Tag, string Text, Animation Gesture)[][])room.Value!;
            Assert.That(scenes, Is.Not.Empty, room.Key.ToString());
            count += scenes.Length;
            foreach (var scene in scenes)
            {
                var tags = scene.Select(line => line.Tag).Distinct().ToArray();
                Assert.That(tags.Length, Is.GreaterThanOrEqualTo(2));
                foreach (var (tag, text, gesture) in scene)
                {
                    Assert.That(string.IsNullOrWhiteSpace(text), Is.False, tag);
                    Assert.That(people.TryGetValue(tag, out var position), Is.True, tag);
                    var actualRoom = roomAt.Invoke(null, new object[] { position.X, position.Y });
                    Assert.That(actualRoom, Is.EqualTo(room.Key), tag);
                    speakers.Add(tag);
                    Assert.That(Enum.IsDefined(gesture), Is.True, text);
                    Assert.That(gesture, Is.InRange(Animation.LoopingPause, Animation.FireForgetSpasm), text);
                    if (gesture is not (Animation.LoopingTalkNormal or Animation.LoopingTalkForceful))
                        expressiveSpeakers.Add(tag);
                }
                foreach (var tag in tags)
                {
                    foreach (var other in tags)
                    {
                        var dx = people[tag].X - people[other].X;
                        var dy = people[tag].Y - people[other].Y;
                        Assert.That(Math.Sqrt(dx * dx + dy * dy), Is.LessThan(7.5), $"{tag} and {other}");
                    }
                }
            }
        }
        Assert.That(count, Is.EqualTo(46));
        Assert.That(speakers, Is.EquivalentTo(people.Keys));
        Assert.That(expressiveSpeakers, Is.EquivalentTo(people.Keys));
    }
}
