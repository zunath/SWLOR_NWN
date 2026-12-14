using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.KeyItemService;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A guild task whose targets are behind gated content carries the gate as a prerequisite, and the guild board offers it only to a
/// player who meets it, so nobody is handed a task they cannot finish.
/// </summary>
public class GuildTaskGatingTests
{
    private const string GatedTaskId = "gated_task";
    private const string OpenTaskId = "open_task";

    private static QuestDetail BuildTask(string questId, KeyItemType requiredKeyItem = KeyItemType.Invalid)
    {
        var builder = new QuestBuilder()
            .Create(questId, questId)
            .IsRepeatable()
            .IsGuildTask(GuildType.HuntersGuild, 0);

        if (requiredKeyItem != KeyItemType.Invalid)
            builder.PrerequisiteKeyItem(requiredKeyItem);

        return builder.Build()[questId];
    }

    private static Func<IQuestPrerequisite, bool> HoldsKeyItems(params KeyItemType[] keyItems) =>
        prerequisite => prerequisite is RequiredKeyItemPrerequisite keyItem && keyItems.Contains(keyItem.KeyItemType);

    private static readonly Dictionary<string, PlayerQuest> NoQuests = new();

    [Test]
    public void TaskWithoutPrerequisites_IsOfferedToEveryPlayer()
    {
        Guild.IsTaskOfferedToPlayer(BuildTask(OpenTaskId), NoQuests, HoldsKeyItems()).Should().BeTrue();
    }

    [Test]
    public void GatedTask_IsLeftOffTheBoardForAPlayerWithoutTheKeyItem()
    {
        var task = BuildTask(GatedTaskId, KeyItemType.CZ220ExperimentRoomKey);

        Guild.IsTaskOfferedToPlayer(task, NoQuests, HoldsKeyItems()).Should().BeFalse();
        Guild.IsTaskOfferedToPlayer(task, NoQuests, HoldsKeyItems(KeyItemType.MandalorianFacilityKey)).Should().BeFalse(
            "a different key does not open the experiment room");
    }

    [Test]
    public void GatedTask_IsOfferedOnceThePlayerHoldsTheKeyItem()
    {
        var task = BuildTask(GatedTaskId, KeyItemType.CZ220ExperimentRoomKey);

        Guild.IsTaskOfferedToPlayer(task, NoQuests, HoldsKeyItems(KeyItemType.CZ220ExperimentRoomKey)).Should().BeTrue();
    }

    [Test]
    public void GatedTaskInProgress_StaysOnTheBoardSoThePlayerCanReportOrAbandonIt()
    {
        var task = BuildTask(GatedTaskId, KeyItemType.CZ220ExperimentRoomKey);
        var quests = new Dictionary<string, PlayerQuest>
        {
            [GatedTaskId] = new() { CurrentState = 1, DateLastCompleted = null }
        };

        Guild.IsTaskOfferedToPlayer(task, quests, HoldsKeyItems()).Should().BeTrue();
    }

    [Test]
    public void CompletedGatedTask_IsLeftOffAgainForAPlayerWhoNoLongerHoldsTheKeyItem()
    {
        var task = BuildTask(GatedTaskId, KeyItemType.CZ220ExperimentRoomKey);
        var quests = new Dictionary<string, PlayerQuest>
        {
            [GatedTaskId] = new() { TimesCompleted = 1, DateLastCompleted = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) }
        };

        Guild.IsTaskOfferedToPlayer(task, quests, HoldsKeyItems()).Should().BeFalse();
    }

    [Test]
    [NonParallelizable]
    public void HuntersGuildBoard_LeavesOffTheGatedTaskUntilThePlayerHoldsTheKeyItem()
    {
        var gated = BuildTask(GatedTaskId, KeyItemType.CZ220ExperimentRoomKey);
        var open = BuildTask(OpenTaskId);
        var activeTasks = (Dictionary<GuildType, Dictionary<string, QuestDetail>>)typeof(Guild)
            .GetField("_activeGuildTasks", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        activeTasks.TryGetValue(GuildType.HuntersGuild, out var originalTasks);
        activeTasks[GuildType.HuntersGuild] = new Dictionary<string, QuestDetail> { [GatedTaskId] = gated, [OpenTaskId] = open };

        try
        {
            Dictionary<string, QuestDetail> Board(params KeyItemType[] keyItems) =>
                Guild.GetGuildTasksForPlayer(GuildType.HuntersGuild, NoQuests,
                    task => Guild.IsTaskOfferedToPlayer(task, NoQuests, HoldsKeyItems(keyItems)));

            Board().Keys.Should().Equal(OpenTaskId);
            Board(KeyItemType.CZ220ExperimentRoomKey).Keys.Should().Equal(GatedTaskId, OpenTaskId);
        }
        finally
        {
            if (originalTasks == null)
                activeTasks.Remove(GuildType.HuntersGuild);
            else
                activeTasks[GuildType.HuntersGuild] = originalTasks;
        }
    }
}
