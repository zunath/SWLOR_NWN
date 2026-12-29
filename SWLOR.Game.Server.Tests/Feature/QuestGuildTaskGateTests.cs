using System.Text.Json;
using FluentAssertions;
using FluentAssertions.Execution;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service.KeyItemService;
using SWLOR.Game.Server.Service.QuestService;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Hunter's Guild tasks whose targets are only found behind a key item door or teleporter must carry that key item as a prerequisite,
/// so the guild board offers them only to players who can reach the targets.
/// </summary>
public sealed partial class QuestConversationTests
{
    /// <summary>
    /// Every Hunter's Guild task whose targets are only behind gated content, and the key item that opens it.
    /// </summary>
    private static readonly Dictionary<string, KeyItemType> GatedHuntersGuildTasks = new()
    {
        // The Colicoid Experiment is locked in the experiment room on the CZ-220 maintenance level.
        ["hun_tsk_001"] = KeyItemType.CZ220ExperimentRoomKey,
        // The Mandalorian Leader and Warriors only spawn inside the Mandalorian facility, and only the Leader drops lightsaber parts.
        ["hun_tsk_204"] = KeyItemType.MandalorianFacilityKey,
        ["hun_tsk_205"] = KeyItemType.MandalorianFacilityKey,
        ["hun_tsk_210"] = KeyItemType.MandalorianFacilityKey,
        // The Fleshleader only spawns inside the Coxxion base.
        ["hun_tsk_406"] = KeyItemType.CoxxionBaseKey,
    };

    private static Dictionary<string, QuestDetail> HuntersGuildTasks() =>
        BuildQuests().Values.Where(quest => quest.GuildType == GuildType.HuntersGuild).ToDictionary(quest => quest.QuestId);

    [Test]
    public void GuildTask_GatedHuntersGuildTasksRequireTheKeyItemThatOpensTheirTargets()
    {
        using var scope = new AssertionScope();
        var tasks = HuntersGuildTasks();

        foreach (var (questId, keyItem) in GatedHuntersGuildTasks)
        {
            tasks.Should().ContainKey(questId);
            tasks[questId].Prerequisites.OfType<RequiredKeyItemPrerequisite>().Select(prerequisite => prerequisite.KeyItemType)
                .Should().Equal(new[] { keyItem }, questId);
        }
    }

    [Test]
    public void GuildTask_HuntersGuildTasksWithReachableTargetsHaveNoPrerequisites()
    {
        using var scope = new AssertionScope();

        foreach (var task in HuntersGuildTasks().Values.Where(task => !GatedHuntersGuildTasks.ContainsKey(task.QuestId)))
            task.Prerequisites.Should().BeEmpty(task.QuestId);
    }

    [Test]
    public void GuildTask_KillTargetsOnlyBehindAKeyItemTeleporterRequireThatKeyItem()
    {
        using var scope = new AssertionScope();
        var areas = ReadAreas();
        var areaByTag = areas.SelectMany(area => area.Objects.Select(obj => (obj.Tag, area.Resref)))
            .Where(pair => pair.Tag.Length > 0)
            .GroupBy(pair => pair.Tag)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Resref).ToHashSet());

        // Which areas each area can be entered from, and with which key item (Invalid when no key is needed).
        var entrances = new List<(string From, string To, KeyItemType Key)>();
        foreach (var area in areas)
        foreach (var obj in area.Objects)
        {
            var destination = obj.Locals.GetValueOrDefault("DESTINATION", string.Empty);
            var key = int.TryParse(obj.Locals.GetValueOrDefault("KEY_ITEM_ID", "0"), out var id) ? (KeyItemType)id : KeyItemType.Invalid;
            foreach (var target in new[] { (obj.LinkedTo, KeyItemType.Invalid), (destination, key) })
            foreach (var to in areaByTag.GetValueOrDefault(target.Item1, new HashSet<string>()))
                if (to != area.Resref)
                    entrances.Add((area.Resref, to, target.Item2));
        }

        // An area every entrance into needs a key item is behind that key.
        var keyedAreas = entrances.GroupBy(entrance => entrance.To)
            .Where(group => group.All(entrance => entrance.Key != KeyItemType.Invalid))
            .ToDictionary(group => group.Key, group => group.Select(entrance => entrance.Key).ToHashSet());

        var spawnTables = typeof(ISpawnListDefinition).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(ISpawnListDefinition).IsAssignableFrom(type))
            .SelectMany(type => ((ISpawnListDefinition)Activator.CreateInstance(type)!).BuildSpawnTables())
            .ToDictionary(table => table.Key, table => table.Value.Spawns
                .Where(spawn => spawn.Type == ObjectType.Creature).Select(spawn => spawn.Resref.ToLowerInvariant()).ToArray());
        var groupsByCreature = ModuleDocuments("utc")
            .GroupBy(utc => Field(utc, "TemplateResRef").ToLowerInvariant())
            .ToDictionary(creature => creature.Key, creature => creature
                .SelectMany(utc => new[] { Local(utc, "QUEST_NPC_GROUP_ID"), Local(utc, "QUEST_NPC_GROUP_ID_2") })
                .Where(id => id.Length > 0).ToArray());
        string[] Groups(string resref) => groupsByCreature.GetValueOrDefault(resref.ToLowerInvariant(), Array.Empty<string>());

        var areasByGroup = new Dictionary<string, HashSet<string>>();
        foreach (var area in areas)
        {
            var creatures = area.Objects.Where(obj => obj.Kind == "Creature List")
                .SelectMany(obj => new[] { obj.Locals.GetValueOrDefault("QUEST_NPC_GROUP_ID", ""), obj.Locals.GetValueOrDefault("QUEST_NPC_GROUP_ID_2", "") }
                    .Concat(Groups(obj.TemplateResRef)))
                .Concat(area.Objects.Where(obj => obj.Kind == "WaypointList").Select(obj => obj.Tag)
                    .Concat(area.SpawnTables)
                    .Where(spawnTables.ContainsKey)
                    .SelectMany(table => spawnTables[table]).SelectMany(Groups));
            foreach (var group in creatures.Where(group => group.Length > 0))
            {
                if (!areasByGroup.TryGetValue(group, out var groupAreas))
                    areasByGroup[group] = groupAreas = new HashSet<string>();
                groupAreas.Add(area.Resref);
            }
        }

        var gatedCount = 0;
        foreach (var task in HuntersGuildTasks().Values)
        foreach (var objective in task.States.Values.SelectMany(state => state.GetObjectives()).OfType<KillTargetObjective>())
        {
            var spawnAreas = areasByGroup.GetValueOrDefault(((int)objective.Group).ToString(), new HashSet<string>());
            if (spawnAreas.Count == 0 || !spawnAreas.All(keyedAreas.ContainsKey))
                continue;

            gatedCount++;
            var keys = spawnAreas.SelectMany(area => keyedAreas[area]).ToHashSet();
            task.Prerequisites.OfType<RequiredKeyItemPrerequisite>().Should().Contain(prerequisite => keys.Contains(prerequisite.KeyItemType),
                $"{task.QuestId} targets {objective.Group}, which only spawns in {string.Join(", ", spawnAreas)} behind {string.Join(", ", keys)}");
        }

        gatedCount.Should().BeGreaterThanOrEqualTo(3, "the Mandalorian Leader, Mandalorian Warriors and Fleshleader tasks are behind key item teleporters");
    }

    private sealed record AreaObject(string Kind, string Tag, string TemplateResRef, string LinkedTo, Dictionary<string, string> Locals);

    private sealed record AreaContents(string Resref, IReadOnlyList<AreaObject> Objects, IReadOnlyList<string> SpawnTables);

    private static List<AreaContents> ReadAreas()
    {
        static string Text(JsonElement obj, string field) =>
            obj.TryGetProperty(field, out var wrapper) && wrapper.TryGetProperty("value", out var value) ? value.ToString() : string.Empty;

        static Dictionary<string, string> Locals(JsonElement obj)
        {
            var locals = new Dictionary<string, string>();
            if (!obj.TryGetProperty("VarTable", out var table) || !table.TryGetProperty("value", out var variables))
                return locals;
            foreach (var variable in variables.EnumerateArray())
                locals[Text(variable, "Name")] = Text(variable, "Value");
            return locals;
        }

        var areas = new List<AreaContents>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "Module", "git"), "*.git.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var objects = new List<AreaObject>();
            foreach (var list in new[] { "Creature List", "Placeable List", "TriggerList", "Door List", "WaypointList" })
            {
                if (!document.RootElement.TryGetProperty(list, out var wrapper)) continue;
                foreach (var obj in wrapper.GetProperty("value").EnumerateArray())
                    objects.Add(new AreaObject(list, Text(obj, "Tag"), Text(obj, "TemplateResRef"), Text(obj, "LinkedTo"), Locals(obj)));
            }

            var spawnTables = Locals(document.RootElement)
                .Where(local => local.Key.StartsWith("CREATURE_SPAWN_TABLE_ID"))
                .Select(local => local.Value).ToArray();
            areas.Add(new AreaContents(Path.GetFileName(path)[..^".git.json".Length], objects, spawnTables));
        }

        return areas;
    }
}
