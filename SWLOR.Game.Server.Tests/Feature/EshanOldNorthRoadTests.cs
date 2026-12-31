using System.Text;
using System.Text.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.QuestDefinition;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Tests.Feature;

public sealed class EshanOldNorthRoadTests
{
    private const string QuestId = "eshan_old_north_road";

    [Test]
    public void TheOldNorthRoadIsAnOptionalOneTimeRubbingAndHandoff()
    {
        var quest = new EshanFarmlandsQuestDefinition().BuildQuests()[QuestId];
        Assert.That(quest.IsRepeatable, Is.False);
        Assert.That(quest.States.Keys, Is.EquivalentTo(new[] { 1, 2 }));
        Assert.That(quest.States.Values.SelectMany(state => state.GetObjectives()), Is.Empty);
        Assert.That(quest.Rewards.Single(), Is.TypeOf<GoldReward>());
        Assert.That(quest.Rewards.OfType<GoldReward>().Single().Amount, Is.EqualTo(400));
    }

    [TestCase("esh_fam_mara", "old-road-offer-node", "old-road-accept", "action-accept-quest", "condition-can-accept-quest", "")]
    [TestCase("es_eb_waystone", "weathered", "take-rubbing", "action-advance-quest", "condition-on-quest-state", "1")]
    [TestCase("es_eb_rellan", "payoff", "take-pay", "action-advance-quest", "condition-on-quest-state", "2")]
    public void OnlyTheExplicitStateGatedChoiceChangesQuestState(
        string graphId, string nodeId, string choiceId, string action, string condition, string state)
    {
        using var graph = Read($"SWLOR.Game.Server/ConversationData/{graphId}.conversation.json");
        var root = graph.RootElement;
        var choices = root.GetProperty("Choices");
        var allActions = choices.EnumerateObject().SelectMany(p => p.Value.GetProperty("Actions").EnumerateArray());
        var operation = allActions.Single();
        Assert.That(operation.GetProperty("Key").GetString(), Is.EqualTo(action));
        Assert.That(operation.GetProperty("Arguments")[0].GetString(), Is.EqualTo(QuestId));
        Assert.That(choices.GetProperty(choiceId).GetProperty("Actions").GetArrayLength(), Is.EqualTo(1));

        var routes = root.GetProperty("Nodes").GetProperty(nodeId).GetProperty("Choices").EnumerateArray();
        var route = routes.Single(r => r.GetProperty("ChoiceId").GetString() == choiceId);
        var gate = route.GetProperty("Conditions").EnumerateArray().Single();
        Assert.That(gate.GetProperty("Key").GetString(), Is.EqualTo(condition));
        Assert.That(gate.GetProperty("IsNegated").GetBoolean(), Is.False);
        var args = gate.GetProperty("Arguments").EnumerateArray().Select(arg => arg.GetString());
        Assert.That(args, Is.EqualTo(state.Length == 0 ? new[] { QuestId } : new[] { QuestId, state }));
    }

    [Test]
    public void WaystoneRoutesDirectlyToItsConversationOnTheBlueprintAndInTheFarmlands()
    {
        using var template = Read("Module/utp/es_eb_waystone.utp.json");
        using var area = Read("Module/git/sc_eshfarmland.git.json");
        var placed = Value(area.RootElement, "Placeable List").EnumerateArray()
            .Single(item => Value(item, "Tag").GetString() == "es_eb_waystone");

        foreach (var stone in new[] { template.RootElement, placed })
        {
            Assert.That(Value(stone, "Tag").GetString(), Is.EqualTo("es_eb_waystone"));
            Assert.That(Value(stone, "Conversation").GetString(), Is.EqualTo("es_eb_waystone"));
            Assert.That(Value(stone, "OnUsed").GetString(), Is.EqualTo("dialog_start"));
            Assert.That(Value(stone, "Static").GetInt32(), Is.Zero);
            Assert.That(Value(stone, "Useable").GetInt32(), Is.EqualTo(1));
            var route = Value(stone, "VarTable").EnumerateArray().Single();
            Assert.That(Value(route, "Name").GetString(), Is.EqualTo("CONVERSATION"));
            Assert.That(Value(route, "Value").GetString(), Is.EqualTo("es_eb_waystone"));
        }
    }

    private static JsonElement Value(JsonElement root, string key) => root.GetProperty(key).GetProperty("value");

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path), Encoding.Latin1));
    }
}
