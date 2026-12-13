using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.LootTableDefinition;
using SWLOR.Game.Server.Feature.QuestDefinition;
using SWLOR.Game.Server.Feature.SpawnDefinition;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanScrapyardSmugglerTests
{
    private const string SpawnTableId = "ESHAN_SCRAPLAND_CAVES";

    [Test]
    public void ScrapyardSmugglers_SpawnInTheScraplandCavesInsteadOfTheScraplands()
    {
        var root = FindRepositoryRoot();
        using var caves = ReadArea(root, "pw_sc_es_scrcave");
        using var scraplands = ReadArea(root, "sc_esscraplands");

        GetLocalString(caves.RootElement, "CREATURE_SPAWN_TABLE_ID").Should().Be(SpawnTableId);
        GetLocalInt(caves.RootElement, "CREATURE_SPAWN_COUNT").Should().Be(10);
        GetLocalString(scraplands.RootElement, "CREATURE_SPAWN_TABLE_ID").Should().BeEmpty();

        var spawns = new EshanSpawnDefinition().BuildSpawnTables()[SpawnTableId].Spawns;
        spawns.Should().ContainSingle();
        spawns[0].Resref.Should().Be("esh_scrap_smug");
        spawns[0].Type.Should().Be(ObjectType.Creature);
    }

    [Test]
    public void ScrapyardSmugglers_AreAvailableInTheEshanCreaturePalette()
    {
        var root = FindRepositoryRoot();
        using var palette = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName, "Module", "itp", "creaturepalcus.itp.json")));
        var worldCreatures = palette.RootElement.GetProperty("MAIN").GetProperty("value")
            .EnumerateArray()
            .Single(category => category.TryGetProperty("NAME", out var name) &&
                                name.GetProperty("value").GetString() == "World Creatures");
        var eshan = worldCreatures.GetProperty("LIST").GetProperty("value")
            .EnumerateArray()
            .Single(category => category.GetProperty("ID").GetProperty("value").GetInt32() == 159);
        var smugglers = eshan.GetProperty("LIST").GetProperty("value")
            .EnumerateArray()
            .Where(creature => creature.GetProperty("RESREF").GetProperty("value").GetString() == "esh_scrap_smug")
            .ToArray();

        smugglers.Should().ContainSingle();
        smugglers[0].GetProperty("NAME").GetProperty("value").GetString().Should().Be("Scrapyard Smuggler");
        smugglers[0].GetProperty("FACTION").GetProperty("value").GetString().Should().Be("Hostile");
        smugglers[0].GetProperty("CR").GetProperty("value").GetSingle().Should().Be(48.0f);

        using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName, "Module", "utc", "esh_scrap_smug.utc.json")));
        blueprint.RootElement.GetProperty("PaletteID").GetProperty("value").GetInt32().Should().Be(159,
            "the module packer rebuilds creature palette categories from each blueprint's PaletteID");
    }

    [Test]
    public void ScrapyardSmugglers_DropFlawedAndGoodQualityElectronics()
    {
        var loot = new EshanLootTableDefinition().BuildLootTables()["ESHAN_SCRAPYARD_SMUGGLER"];

        loot.Should().ContainSingle(item =>
            item.Resref == "elec_flawed" && item.Weight == 5 && item.MaxQuantity == 1);
        loot.Should().ContainSingle(item =>
            item.Resref == "elec_good" && item.Weight == 5 && item.MaxQuantity == 1);
    }

    [Test]
    public void ScrapWithoutQuestions_DirectsPlayersIntoTheScraplandsCaves()
    {
        var quest = new EshanQuestDefinition().BuildQuests()["eshan_scrapyard_smugglers"];
        quest.States[1].JournalText.Should().Contain("Enter the Scraplands Caves");

        var root = FindRepositoryRoot();
        using var conversation = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName, "SWLOR.Game.Server", "ConversationData", "esh_smug_raalo.conversation.json")));
        var nodes = conversation.RootElement.GetProperty("Nodes");
        GetNodeText(nodes, "entry-accepted").Should().Contain("Scraplands Caves");
        GetNodeText(nodes, "entry-remind").Should().Contain("Scraplands Caves");
    }

    private static JsonDocument ReadArea(DirectoryInfo root, string resref)
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName, "Module", "git", $"{resref}.git.json")));
    }

    private static string GetNodeText(JsonElement nodes, string nodeId)
    {
        return nodes.GetProperty(nodeId).GetProperty("Text")[0].GetProperty("Text").GetString() ?? string.Empty;
    }

    private static string GetLocalString(JsonElement area, string name)
    {
        return FindLocal(area, name)?.GetProperty("Value").GetProperty("value").GetString() ?? string.Empty;
    }

    private static int GetLocalInt(JsonElement area, string name)
    {
        return FindLocal(area, name)?.GetProperty("Value").GetProperty("value").GetInt32() ?? 0;
    }

    private static JsonElement? FindLocal(JsonElement area, string name)
    {
        foreach (var variable in area.GetProperty("VarTable").GetProperty("value").EnumerateArray())
        {
            if (variable.GetProperty("Name").GetProperty("value").GetString() == name)
                return variable;
        }

        return null;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
