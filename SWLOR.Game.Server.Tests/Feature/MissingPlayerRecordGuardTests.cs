using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.SnippetDefinition;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Tests.Support;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// DM avatars and creatures a DM possesses count as players to the engine but have no saved player record,
/// so every record lookup on a path they can reach must treat a missing record as "not a player".
/// </summary>
public class MissingPlayerRecordGuardTests
{
    private const string NotPlayerMessage = "Only players may use the workbench.";

    // The record checks read no injected service, so an instance without its constructor is enough.
    private static readonly LightsaberWorkbenchService Workbench = Bare<LightsaberWorkbenchService>();
    private static readonly KeyItemService KeyItems = Bare<KeyItemService>();
    private static readonly QuestService Quests = Bare<QuestService>();

    private static T Bare<T>() where T : class => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));

    [Test]
    public void Workbench_DeniesCreatureWithoutPlayerRecord()
    {
        Workbench.ValidateRecord(null).Should().Be(NotPlayerMessage);
    }

    [Test]
    public void Workbench_DeniesCharactersThatAreNotForceSensitive()
    {
        var record = new Player("record") { CharacterType = CharacterType.Standard };

        Workbench.ValidateRecord(record).Should().Be("Only force sensitive characters may use the workbench.");
    }

    [Test]
    public void Workbench_AcceptsForceSensitiveCharacters()
    {
        var record = new Player("record") { CharacterType = CharacterType.ForceSensitive };

        Workbench.ValidateRecord(record).Should().BeEmpty();
    }

    [Test]
    public void KeyItem_MissingRecordHasNoKeyItems()
    {
        KeyItems.RecordHasKeyItem(null, KeyItemType.DantooineMountainJunglesMap).Should().BeFalse();
        KeyItems.RecordHasAllKeyItems(null, new List<KeyItemType> { KeyItemType.DantooineMountainJunglesMap }).Should().BeFalse();
    }

    [Test]
    public void KeyItem_MissingRecordMeetsAnEmptyRequirement()
    {
        KeyItems.RecordHasAllKeyItems(null, new List<KeyItemType>()).Should().BeTrue();
        KeyItems.RecordHasAllKeyItems(null, null).Should().BeTrue();
    }

    [Test]
    public void KeyItem_ReadsKeyItemsFromTheRecord()
    {
        var record = new Player("record");
        record.KeyItems[KeyItemType.DantooineMountainJunglesMap] = DateTime.UtcNow;

        KeyItems.RecordHasKeyItem(record, KeyItemType.DantooineMountainJunglesMap).Should().BeTrue();
        KeyItems.RecordHasAllKeyItems(record, new List<KeyItemType> { KeyItemType.DantooineMountainJunglesMap }).Should().BeTrue();
        KeyItems.RecordHasAllKeyItems(record, new List<KeyItemType>
        {
            KeyItemType.DantooineMountainJunglesMap,
            KeyItemType.DantooineCrystalCaveMap
        }).Should().BeFalse();
    }

    [Test]
    public void CompletedQuestCondition_IsFalseWithoutPlayerRecord()
    {
        QuestSnippetDefinition.HasCompletedAll(null, new[] { "mon_starlane" }).Should().BeFalse();
    }

    [Test]
    public void CompletedQuestCondition_RequiresEveryQuestToBeCompleted()
    {
        var record = new Player("record");
        record.Quests["done"] = new PlayerQuest { DateLastCompleted = DateTime.UtcNow };
        record.Quests["active"] = new PlayerQuest();

        QuestSnippetDefinition.HasCompletedAll(record, new[] { "done" }).Should().BeTrue();
        QuestSnippetDefinition.HasCompletedAll(record, new[] { "done", "active" }).Should().BeFalse();
        QuestSnippetDefinition.HasCompletedAll(record, new[] { "done", "missing" }).Should().BeFalse();
    }

    [Test]
    public void MonNeraConversation_OpensAtTheOfferForCreatureWithoutPlayerRecord()
    {
        var session = StartMonNera(record: null);

        session.CurrentNode.Id.Should().Be("offer");
    }

    [Test]
    public void MonNeraConversation_OpensAtTheCompletedLineForPlayerWhoFinishedTheQuest()
    {
        var record = new Player("record");
        record.Quests["mon_starlane"] = new PlayerQuest { DateLastCompleted = DateTime.UtcNow };

        var session = StartMonNera(record);

        session.CurrentNode.Id.Should().Be("completed");
    }

    [Test]
    public void ContractBoard_MissingRecordHasNoActiveContract()
    {
        Quests.RecordHasActiveQuest(null, "contract").Should().BeFalse();
    }

    [Test]
    public void ContractBoard_ActiveContractIsAcceptedAndNotCompleted()
    {
        var record = new Player("record");
        record.Quests["active"] = new PlayerQuest();
        record.Quests["done"] = new PlayerQuest { DateLastCompleted = DateTime.UtcNow };

        Quests.RecordHasActiveQuest(record, "active").Should().BeTrue();
        Quests.RecordHasActiveQuest(record, "done").Should().BeFalse();
        Quests.RecordHasActiveQuest(record, "missing").Should().BeFalse();
    }

    [Test]
    public void ContractBoard_DetailLookupUsesTheNullSafeCheck()
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "QuestContractBoardViewModel.cs"));

        source.Should().Contain("Quest.RecordHasActiveQuest(dbPlayer, questId)");
        source.Should().NotContain("dbPlayer.Quests");
    }

    [Test]
    public void ContractBoardQuestCalls_GuardMissingRecords()
    {
        var root = FindRepositoryRoot();
        var quest = File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", "Domain", "Quests", "QuestService.cs"));
        // QuestDetail's lifecycle lives in QuestLifecycleService (P5-12i2); the reader drops its `detail.` receiver.
        var detail = StaticHelperSource.Read("QuestDetail.cs");

        quest.Should().Contain("dbPlayer == null || !dbPlayer.Quests.ContainsKey(questId)");
        detail.Should().Contain("dbPlayer == null || !dbPlayer.Quests.ContainsKey(QuestId)");
    }

    [Test]
    public void ConversationStartFailure_LogsTheFullException()
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server", "Domain", "Foundation", "ConversationService.cs"));

        source.Should().Contain("ReportStartFailure(player, conversationId, ex);");
        source.Should().Contain("Log.WriteError(exception, \"NUI conversation");
    }

    /// <summary>
    /// Runs Nera Venn's real conversation graph with the quest conditions answered from a saved record, the way the
    /// quest snippets do for a live player.
    /// </summary>
    private static ConversationSession StartMonNera(Player record)
    {
        var path = Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server", "ConversationData", "mon_nera.conversation.json");
        var graph = JsonConvert.DeserializeObject<ConversationGraph>(File.ReadAllText(path))!;

        var runtime = new ConversationRuntime();
        runtime.RegisterCondition("condition-completed-quest", (_, args) => QuestSnippetDefinition.HasCompletedAll(record, args));
        runtime.RegisterCondition("condition-on-quest-state", (_, args) =>
            record != null &&
            record.Quests.TryGetValue(args[0], out var quest) &&
            quest.DateLastCompleted == null &&
            quest.CurrentState.ToString() == args[1]);
        runtime.RegisterCondition("condition-has-quest", (_, args) =>
            record != null &&
            record.Quests.TryGetValue(args[0], out var quest) &&
            quest.DateLastCompleted == null);
        runtime.RegisterCondition("condition-can-accept-quest", (_, _) => record != null);

        var session = new ConversationSession(graph, new ConversationContext(1, 2), runtime);
        session.Start().Should().BeTrue();
        return session;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
