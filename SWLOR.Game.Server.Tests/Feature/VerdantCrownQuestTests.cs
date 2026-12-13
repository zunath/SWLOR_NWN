using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.QuestDefinition;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Tests.Feature;

public class VerdantCrownQuestTests
{
    private const string Crown = "pw_ar_sc_eshanto";
    private const string Warmth = "eshan_warmth_under_stone";
    private const string Ledger = "eshan_last_shuttle_ledger";
    private const string Press = "eshan_first_press";

    [TestCase(Warmth, 3, 700, 350)]
    [TestCase(Ledger, 3, 700, 350)]
    [TestCase(Press, 2, 600, 400)]
    public void CrownQuestIsLocalOneTimeAndUsesFixedRewards(string questId, int stages, int xp, int credits)
    {
        var quest = new VerdantCrownQuestDefinition().BuildQuests()[questId];

        quest.IsRepeatable.Should().BeFalse();
        quest.AllowRewardSelection.Should().BeFalse();
        quest.Prerequisites.Should().BeEmpty();
        quest.States.Keys.Should().Equal(Enumerable.Range(1, stages));
        quest.States.Values.Should().OnlyContain(state => state.JournalText.Length > 0);
        quest.States.Values.SelectMany(state => state.GetObjectives()).Should().BeEmpty();
        quest.Rewards.Should().HaveCount(2);
        quest.Rewards.OfType<XPReward>().Should().ContainSingle().Which.Amount.Should().Be(xp);
        quest.Rewards.OfType<GoldReward>().Should().ContainSingle().Which.Amount.Should().Be(credits);
    }

    [TestCase("vc_heat_bed", Warmth, 1, "swd2_comp004", 31713)]
    [TestCase("vc_heat_panel", Warmth, 2, "daf_sw316", 31859)]
    [TestCase("vc_ledger_depart", Ledger, 1, "swd3_comp009", 31832)]
    [TestCase("vc_ledger_arrive", Ledger, 2, "swd2_comp005", 31752)]
    public void ReadoutUsesGroundedStockAssetsAndDoesNotOfferFinalPayment(
        string tag, string questId, int state, string template, int appearance)
    {
        using var live = Read($"Module/git/{Crown}.git.json");
        var prop = ReadList(live.RootElement, "Placeable List").EnumerateArray().Single(node => Text(node, "Tag") == tag);

        Text(prop, "TemplateResRef").Should().Be(template);
        Value(prop, "Appearance").GetInt32().Should().Be(appearance);
        Value(prop, "Z").GetDouble().Should().Be(2.2);
        if (tag == "vc_heat_panel")
        {
            Value(prop, "X").GetDouble().Should().Be(25.4);
            Value(prop, "Y").GetDouble().Should().Be(40.2);
            Value(prop, "Bearing").GetDouble().Should().BeApproximately(Math.PI / 2, 0.000001);
        }
        Text(prop, "OnUsed").Should().Be("quest_placeable");
        Value(prop, "Useable").GetInt32().Should().Be(1);
        Value(prop, "Static").GetInt32().Should().Be(0);
        Value(prop, "HasInventory").GetInt32().Should().Be(0);
        var locals = ReadList(prop, "VarTable").EnumerateArray().ToDictionary(node => Text(node, "Name"));
        locals.Keys.Should().BeEquivalentTo(new[] { "QUEST_ID", "QUEST_STATE", "QUEST_MESSAGE" });
        Text(locals["QUEST_ID"], "Value").Should().Be(questId);
        Value(locals["QUEST_STATE"], "Value").GetInt32().Should().Be(state);
        Text(locals["QUEST_MESSAGE"], "Value").Should().NotBeNullOrWhiteSpace();
        state.Should().BeLessThan(new VerdantCrownQuestDefinition().BuildQuests()[questId].States.Count);

        foreach (var landing in new[] { (X: 18d, Y: 38.5d), (X: 134.5d, Y: 62.3d) })
        {
            var dx = Value(prop, "X").GetDouble() - landing.X;
            var dy = Value(prop, "Y").GetDouble() - landing.Y;
            Math.Sqrt(dx * dx + dy * dy).Should().BeGreaterThan(2.5d, "the small marker must stay outside the immediate landing");
        }
    }

    [Test]
    public void NativeCookAndEditorMetadataAlignWithoutChangingTheTwoTransitTags()
    {
        using var live = Read($"Module/git/{Crown}.git.json");
        using var editor = Read($"Module/gic/{Crown}.gic.json");
        using var blueprint = Read("Module/utc/vc_cook_nali.utc.json");

        foreach (var list in new[] { "Creature List", "Placeable List" })
            ReadList(live.RootElement, list).GetArrayLength().Should().Be(ReadList(editor.RootElement, list).GetArrayLength());

        var cook = ReadList(live.RootElement, "Creature List").EnumerateArray().Single(node => Text(node, "Tag") == "vc_cook_nali");
        foreach (var actor in new[] { cook, blueprint.RootElement })
        {
            Text(actor, "Conversation").Should().Be("vc_cook_nali");
            Text(actor, "TemplateResRef").Should().Be("vc_cook_nali");
            Text(actor, "ScriptDialogue").Should().Be("dialog_start");
            Text(actor, "Subrace").Should().Be("Echani");
            Value(actor, "Phenotype").GetInt32().Should().Be(0);
            Text(actor, "ScriptHeartbeat").Should().BeEmpty("Nali stays at the noodle counter");
            ReadList(actor, "VarTable").EnumerateArray()
                .Select(local => Text(local, "Name")).Should().NotContain(new[]
                {
                    "ESHAN_PATROL_ROUTE", "ESHAN_PATROL_PAUSE_SECONDS"
                }, "a fixed quest contact has no civilian patrol configuration");
        }


        using var palette = Read("Module/itp/creaturepalcus.itp.json");
        var cityPalette = Value(Value(Value(palette.RootElement, "MAIN")[2], "LIST")[9], "LIST");
        var cookEntry = cityPalette.EnumerateArray().Single(node => Text(node, "RESREF") == "vc_cook_nali");
        Text(cookEntry, "NAME").Should().Be("Nali Rehn");

        ReadList(live.RootElement, "Placeable List").EnumerateArray().Take(2).Select(node => Text(node, "Tag"))
            .Should().Equal("vc_access_exit_0", "vc_access_exit_1");
    }

    [TestCase("esh_war_seris", "ledger-lit", "ledger-patrol", "ledger-payment", Ledger, 3)]
    [TestCase("vc_cook_nali", "press-queue", "press-orchard", "press-payment", Press, 2)]
    public void AdvisoryChoicesAreDistinctBeforeTheSameGatedPayment(
        string graphId, string first, string second, string payment, string questId, int state)
    {
        using var graph = Read($"SWLOR.Game.Server/ConversationData/{graphId}.conversation.json");
        var choices = graph.RootElement.GetProperty("Choices");
        var nodes = graph.RootElement.GetProperty("Nodes");
        var responses = new List<string>();

        foreach (var choiceId in new[] { first, second })
        {
            var choice = choices.GetProperty(choiceId);
            choice.GetProperty("Actions").GetArrayLength().Should().Be(0);
            var target = choice.GetProperty("Next")[0].GetProperty("TargetNodeId").GetString()!;
            var node = nodes.GetProperty(target);
            responses.Add(node.GetProperty("Text")[0].GetProperty("Text").GetString()!);
            var offer = node.GetProperty("Choices").EnumerateArray().Single(route =>
                route.GetProperty("ChoiceId").GetString() == payment);
            var condition = offer.GetProperty("Conditions")[0];
            condition.GetProperty("Key").GetString().Should().Be("condition-on-quest-state");
            condition.GetProperty("Arguments").EnumerateArray().Select(argument => argument.GetString())
                .Should().Equal(questId, state.ToString());
        }

        responses.Should().OnlyHaveUniqueItems();
        var payout = choices.GetProperty(payment).GetProperty("Actions")[0];
        payout.GetProperty("Key").GetString().Should().Be("action-advance-quest");
        payout.GetProperty("Arguments")[0].GetString().Should().Be(questId);
    }

    private static string Text(JsonElement node, string name) => Value(node, name).GetString()!;
    private static JsonElement Value(JsonElement node, string name) => node.GetProperty(name).GetProperty("value");
    private static JsonElement ReadList(JsonElement node, string name) => Value(node, name);

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;

        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path), Encoding.Latin1));
    }
}
