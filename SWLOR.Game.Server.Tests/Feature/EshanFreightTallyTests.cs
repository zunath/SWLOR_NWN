using System.Text;
using System.Text.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.QuestDefinition;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Tests.Feature;

public sealed class EshanFreightTallyTests
{
    private const string QuestId = "eshan_false_freight_tally";

    [Test]
    public void OptionalFreightJobUsesOnePersonalReadoutAndOneFixedPayment()
    {
        var job = new EshanFarmlandsQuestDefinition().BuildQuests()[QuestId];
        Assert.That(job.IsRepeatable, Is.False);
        Assert.That(job.States.Keys, Is.EquivalentTo(new[] { 1, 2 }));
        Assert.That(job.States.Values.SelectMany(state => state.GetObjectives()), Is.Empty);
        Assert.That(job.Rewards.OfType<GoldReward>().Single().Amount, Is.EqualTo(400));

        using var area = Read("Module/git/esh_sluicemkt.git.json");
        var props = Value(area.RootElement, "Placeable List").EnumerateArray().ToArray();
        var manifest = props.Single(node => Value(node, "Tag").GetString() == "eu_sn_false_tally");
        Assert.That(Value(manifest, "OnUsed").GetString(), Is.EqualTo("quest_placeable"));
        Assert.That(Value(manifest, "Useable").GetInt32(), Is.EqualTo(1));
        var locals = Value(manifest, "VarTable").EnumerateArray().ToDictionary(node => Value(node, "Name").GetString()!);
        Assert.That(Value(locals["QUEST_ID"], "Value").GetString(), Is.EqualTo(QuestId));
        Assert.That(Value(locals["QUEST_STATE"], "Value").GetInt32(), Is.EqualTo(1));
        Assert.That(props.Where(prop => Value(prop, "TemplateResRef").GetString() == "tele_obj")
            .Select(prop => Value(prop, "Appearance").GetInt32()), Is.EqualTo(new[] { 479, 479, 479 }));
    }

    [Test]
    public void ScraplandsEntranceKeepsOnlyItsOriginalSceneryAndInvisiblePersonalTeleport()
    {
        using var area = Read("Module/git/sc_esscraplands.git.json");
        var props = Value(area.RootElement, "Placeable List").EnumerateArray().ToArray();
        var target = props.Single(node => Value(node, "Tag").GetString() == "eu_d_scrapa");
        var facade = props.Single(node => Value(node, "Tag").GetString() == "_mdrn_pl_fac13xc");
        Assert.That(props.Any(node => Value(node, "Tag").GetString() == "eu_f_scrapa"), Is.False);
        Assert.That(Value(target, "Appearance").GetInt32(), Is.EqualTo(479));
        Assert.That(Value(target, "OnUsed").GetString(), Is.EqualTo("teleport"));
        var locals = Value(target, "VarTable").EnumerateArray().ToDictionary(node => Value(node, "Name").GetString()!);
        Assert.That(Value(locals["DESTINATION"], "Value").GetString(), Is.EqualTo("eu_w_scrapb"));
        Assert.That(Value(locals["TELEPORT_PARTY_MEMBERS"], "Value").GetInt32(), Is.Zero);
        Assert.That(Value(facade, "Appearance").GetInt32(), Is.EqualTo(20829));
        Assert.That(Value(facade, "Useable").GetInt32(), Is.Zero);
        Assert.That(Value(facade, "OnUsed").GetString(), Is.Empty);
        Assert.That(Value(target, "Y").GetDouble(), Is.LessThan(Value(facade, "Y").GetDouble()));
    }

    private static JsonElement Value(JsonElement node, string field) => node.GetProperty(field).GetProperty("value");

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md")))
            root = root.Parent;
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path), Encoding.Latin1));
    }
}
