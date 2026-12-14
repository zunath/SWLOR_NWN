using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service.ConversationService;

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
            var graph = JsonConvert.DeserializeObject<ConversationGraph>(File.ReadAllText(
                Path.Combine(Root(), "SWLOR.Game.Server", "ConversationData", id + ".conversation.json")))!;
            Assert.That(graph.Id, Is.EqualTo(id));
            Assert.That(graph.Title, Is.EqualTo(Text(npc, "FirstName")));
            CheckBranches(graph);
        }
    }

    private static void CheckBranches(ConversationGraph graph)
    {
        var paths = new Queue<int[]>();
        var seen = new HashSet<string>();
        paths.Enqueue(Array.Empty<int>());
        while (paths.TryDequeue(out var path))
        {
            var session = new ConversationSession(graph, new ConversationContext(1, 2), new ConversationRuntime());
            Assert.That(session.Start(), Is.True, graph.Id);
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
        Assert.That(seen, Is.EquivalentTo(graph.Nodes.Keys), graph.Id);
    }

    [Test]
    public void EveryResidentSpeaksWithNearbyColleagues()
    {
        var people = Residents().ToDictionary(npc => Field(npc, "Tag"));
        var field = typeof(EchaniCommand).GetField("Exchanges", BindingFlags.Static | BindingFlags.NonPublic);
        var scenes = ((string Tag, string Text)[][])field!.GetValue(null)!;
        var speakers = new HashSet<string>();
        foreach (var scene in scenes)
        {
            var tags = scene.Select(line => line.Tag).Distinct().ToArray();
            Assert.That(tags.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(scene.All(line => !string.IsNullOrWhiteSpace(line.Text)), Is.True);
            foreach (var tag in tags)
            {
                speakers.Add(tag);
                foreach (var other in tags)
                {
                    var dx = (double)people[tag]["XPosition"]!["value"]! - (double)people[other]["XPosition"]!["value"]!;
                    var dy = (double)people[tag]["YPosition"]!["value"]! - (double)people[other]["YPosition"]!["value"]!;
                    Assert.That(Math.Sqrt(dx * dx + dy * dy), Is.LessThan(7.5), $"{tag} and {other}");
                }
            }
        }
        Assert.That(speakers, Is.EquivalentTo(people.Keys));
    }
}
