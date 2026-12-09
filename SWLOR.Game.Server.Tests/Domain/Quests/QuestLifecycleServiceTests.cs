using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Quests;

/// <summary>
/// Unit tests of the quest lifecycle instance (P5-12i2: the bodies that were the members of <see cref="QuestDetail"/>). The engine and the
/// player and events plugins are recording fakes, the database is in memory and the quest registry is the real one; the objective,
/// prerequisite and reward checkers, the encounters, the key items, the menus and the windows are scripted, and the quest's objectives and
/// rewards are the test's own types, which the scripted checkers ask.
/// </summary>
[TestFixture]
public class QuestLifecycleServiceTests
{
    private const uint Hero = 1001;
    private const uint Dm = 1002;
    private const uint Corpse = 1003;
    private const uint Giver = 2001;
    private const string PlayerId = "uuid-1001";

    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _players = null!;
    private FakeEventsPlugin _events = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private QuestService _quests = null!;
    private QuestLifecycleService _lifecycle = null!;
    private ScriptedProxy _gui = null!;
    private ScriptedProxy _keyItems = null!;
    private ScriptedProxy _encounters = null!;
    private ScriptedProxy _menus = null!;
    private ScriptedProxy _objectives = null!;
    private ScriptedProxy _prerequisites = null!;
    private ScriptedProxy _rewards = null!;
    private Player _player = null!;
    private QuestDetail _quest = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetObjectUUID", arguments => "uuid-" + (uint)arguments[0]!);
        _engine.SetReturnHandler("GetIsPC", arguments => (uint)arguments[0]! is Hero or Dm or Corpse);
        _engine.SetReturnHandler("GetIsDM", arguments => (uint)arguments[0]! is Dm);
        _engine.SetReturnHandler("GetIsDead", arguments => (uint)arguments[0]! is Corpse);
        _engine.SetReturnHandler("GetCurrentHitPoints", arguments => (uint)arguments[0]! is Corpse ? 0 : 100);
        _engine.SetReturnHandler("GetEnteringObject", _ => Hero);
        _engine.SetReturn("GetCalendarDay", 3);
        _engine.SetReturn("GetTimeHour", 14);
        _players = new FakePlayerPlugin();
        _events = new FakeEventsPlugin();
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(PlayerPluginRuntime.Override(_players));
        _scopes.Add(EventsPluginRuntime.Override(_events));

        _db = new InMemoryDBService();
        _player = new Player(PlayerId);
        _db.With(_player);
        _quests = new QuestService(_db, QuestServices.CreateEncounters(_db), FacadeForwarder.For<IActivityService>(), FacadeForwarder.For<ICacheService>(),
            FacadeForwarder.For<IConversationService>(), FacadeForwarder.For<IEnmityService>(), FacadeForwarder.For<IItemInventoryService>(), FacadeForwarder.For<IPerkService>());

        var gui = ScriptedProxy.Create<IGuiService>(out _gui);
        var keyItems = ScriptedProxy.Create<IKeyItemService>(out _keyItems);
        var encounters = ScriptedProxy.Create<IQuestEncounterService>(out _encounters);
        var menus = ScriptedProxy.Create<IConversationMenuService>(out _menus);
        var objectives = ScriptedProxy.Create<IQuestObjectiveService>(out _objectives);
        var prerequisites = ScriptedProxy.Create<IQuestPrerequisiteService>(out _prerequisites);
        var rewards = ScriptedProxy.Create<IQuestRewardService>(out _rewards);
        _gui.On("PublishRefreshEvent", _ => null);
        _keyItems.On(nameof(IKeyItemService.GiveKeyItem), _ => null).On(nameof(IKeyItemService.RemoveKeyItem), _ => null);
        _encounters.On(nameof(IQuestEncounterService.RefreshVisibilityForPlayer), _ => null);
        _menus.On(nameof(IConversationMenuService.Start), _ => null);
        _objectives.On(nameof(IQuestObjectiveService.Initialize), arguments =>
        {
            ((RecordingObjective)arguments[0]!).Initialize((string)arguments[2]!);
            return null;
        });
        _objectives.On(nameof(IQuestObjectiveService.IsComplete), arguments => ((RecordingObjective)arguments[0]!).IsComplete((string)arguments[2]!));
        _prerequisites.On(nameof(IQuestPrerequisiteService.MeetsPrerequisite), arguments => ((Prerequisite)arguments[0]!).Met);
        _rewards.On(nameof(IQuestRewardService.GiveReward), arguments =>
        {
            ((RecordingReward)arguments[0]!).Given++;
            return null;
        });
        _rewards.On(nameof(IQuestRewardService.SaveWithCompletion), arguments =>
        {
            ((SavedReward)arguments[0]!).SavedWithStateOf = ((Player)arguments[2]!).Quests["quest"].TimesCompleted;
            return null;
        });

        _lifecycle = new QuestLifecycleService(_db, gui, keyItems, _quests, encounters, menus, objectives, prerequisites, rewards);

        _quest = new QuestDetail { QuestId = "quest", Name = "Quest", IsRepeatable = true };
        _quest.States.Add(1, new QuestStateDetail { JournalText = "First step" });
        _quest.States.Add(2, new QuestStateDetail { JournalText = "Return for payment" });
        _quests.RegisterRuntimeQuest(_quest);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in Enumerable.Reverse(_scopes))
            scope.Dispose();
        _scopes.Clear();
    }

    private IReadOnlyList<JournalEntry> Entries =>
        _players.CallsTo("AddCustomJournalEntry").Select(call => (JournalEntry)call.Arguments[1]!).ToList();

    private IEnumerable<string> Messages => _engine.CallsTo("SendMessageToPC").Select(call => (string)call.Arguments[1]!);

    private IEnumerable<object> Published => _gui.Calls.Where(call => call.Member == "PublishRefreshEvent").Select(call => call.Arguments[1]!);

    private void OnFinalStep(int timesCompleted = 0) =>
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 2, TimesCompleted = timesCompleted };

    // ---- the boot handler

    [Test]
    public void The_registration_is_a_rerun_handler_of_the_module_cache_that_gives_the_registry_and_the_encounters_the_lifecycle()
    {
        var method = typeof(QuestLifecycleService).GetMethod(nameof(QuestLifecycleService.RegisterQuestLifecycle))!;
        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>()
            .Should().ContainSingle().Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>()
            .Should().ContainSingle().Which.Script.Should().Be(ScriptName.OnModuleCacheBefore);
        var quests = ScriptedProxy.Create<IQuestService>(out var questScript);
        var encounters = ScriptedProxy.Create<IQuestEncounterService>(out var encounterScript);
        questScript.On(nameof(IQuestService.RegisterQuestLifecycle), _ => null);
        encounterScript.On(nameof(IQuestEncounterService.RegisterQuestLifecycle), _ => null);
        var lifecycle = new QuestLifecycleService(_db, ScriptedProxy.Create<IGuiService>(out _), ScriptedProxy.Create<IKeyItemService>(out _), quests,
            encounters, ScriptedProxy.Create<IConversationMenuService>(out _), ScriptedProxy.Create<IQuestObjectiveService>(out _),
            ScriptedProxy.Create<IQuestPrerequisiteService>(out _), ScriptedProxy.Create<IQuestRewardService>(out _));

        lifecycle.RegisterQuestLifecycle();

        questScript.Calls.Should().ContainSingle().Which.Arguments[0].Should().BeSameAs(lifecycle);
        encounterScript.Calls.Should().ContainSingle().Which.Arguments[0].Should().BeSameAs(lifecycle);
    }

    [Test]
    public void The_registry_hands_its_quest_steps_to_the_registered_lifecycle()
    {
        var registry = QuestServices.Create(_db);
        registry.RegisterRuntimeQuest(_quest);

        registry.CanAcceptQuest(Hero, "quest").Should().BeTrue("the registry asks its first registered lifecycle, which reads the same record");
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1 };
        registry.CanAcceptQuest(Hero, "quest").Should().BeFalse();
    }

    // ---- accepting

    [Test]
    public void A_player_without_a_record_cannot_accept()
    {
        _engine.SetReturnHandler("GetObjectUUID", _ => "nobody");

        _lifecycle.CanAccept(_quest, Hero).Should().BeFalse();
    }

    [Test]
    public void A_quest_in_progress_cannot_be_accepted_again()
    {
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1 };

        _lifecycle.CanAccept(_quest, Hero).Should().BeFalse();

        Messages.Should().Equal("You have already accepted this quest.");
    }

    [Test]
    public void A_completed_quest_can_be_accepted_again_only_when_it_repeats()
    {
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 2, TimesCompleted = 1, DateLastCompleted = DateTime.UtcNow };

        _lifecycle.CanAccept(_quest, Hero).Should().BeTrue();
        _quest.IsRepeatable = false;
        _lifecycle.CanAccept(_quest, Hero).Should().BeFalse();

        Messages.Should().Equal("You have already completed this quest.");
    }

    [Test]
    public void An_unmet_prerequisite_refuses_the_quest_and_says_so_only_when_asked_to()
    {
        _quest.Prerequisites.Add(new Prerequisite(true));
        _quest.Prerequisites.Add(new Prerequisite(false));

        _lifecycle.CanAccept(_quest, Hero, false).Should().BeFalse();
        Messages.Should().BeEmpty();
        _lifecycle.CanAccept(_quest, Hero).Should().BeFalse();

        Messages.Should().Equal("You do not meet the prerequisites necessary to accept this quest.");
        _prerequisites.Calls.Should().HaveCount(4);
    }

    [Test]
    public void Accepting_starts_the_first_state_writes_the_journal_and_runs_the_accept_actions()
    {
        var accepted = new List<(uint Player, uint Source)>();
        _quest.OnAcceptActions.Add((player, source) => accepted.Add((player, source)));
        _quest.States[1].AddObjective(new RecordingObjective(_player, "first"));

        _lifecycle.Accept(_quest, Hero, Giver).Should().BeTrue();

        var record = _player.Quests["quest"];
        record.CurrentState.Should().Be(1);
        record.ItemProgresses.Should().Equal(new Dictionary<string, int> { ["first"] = 1 });
        _db.Saved.Should().Contain(_player);
        var entry = Entries.Should().ContainSingle().Subject;
        entry.Name.Should().Be("Quest");
        entry.Text.Should().Be("First step");
        entry.Tag.Should().Be("quest");
        entry.State.Should().Be(1);
        entry.IsQuestCompleted.Should().BeFalse();
        entry.CalendarDay.Should().Be(3);
        entry.TimeOfDay.Should().Be(14);
        Messages.Should().Equal("Quest 'Quest' accepted. Refer to your journal for more information on this quest.");
        accepted.Should().Equal((Hero, Giver));
        _encounters.Calls.Should().ContainSingle().Which.Arguments[0].Should().Be(Hero);
        Published.Should().ContainSingle().Which.Should().BeOfType<QuestAcquiredRefreshEvent>().Which.QuestId.Should().Be("quest");
    }

    [Test]
    public void A_dungeon_master_never_accepts()
    {
        _db.With(new Player("uuid-1002"));

        _lifecycle.Accept(_quest, Dm, Giver).Should().BeFalse();

        _db.Saved.Should().BeEmpty();
    }

    // ---- advancing

    [Test]
    public void Advancing_a_quest_the_player_never_accepted_says_so()
    {
        _lifecycle.Advance(_quest, Hero, Giver).Should().BeFalse();

        Messages.Should().Equal("You have not accepted this quest yet.");
    }

    [Test]
    public void A_dead_player_does_not_advance()
    {
        _db.With(new Player("uuid-1003") { Quests = new() { ["quest"] = new PlayerQuest { CurrentState = 1 } } });

        _lifecycle.Advance(_quest, Corpse, Giver).Should().BeFalse();

        Messages.Should().BeEmpty();
    }

    [Test]
    public void Advancing_to_the_next_state_moves_the_journal_grants_its_key_items_and_runs_the_advance_actions()
    {
        var advanced = new List<int>();
        _quest.OnAdvanceActions.Add((player, source, state) => advanced.Add(state));
        _quest.States[1].KeyItemsGrantedOnAdvance.Add(KeyItemType.AvixTathamsWorkReceipt);
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1 };

        _lifecycle.Advance(_quest, Hero, Giver).Should().BeTrue();

        _player.Quests["quest"].CurrentState.Should().Be(2);
        Entries.Should().ContainSingle().Which.Text.Should().Be("Return for payment");
        Messages.Should().Equal("Objective for quest 'Quest' complete! Check your journal for information on the next objective.");
        var granted = _keyItems.Calls.Should().ContainSingle().Subject;
        granted.Member.Should().Be(nameof(IKeyItemService.GiveKeyItem));
        granted.Arguments.Should().Equal(Hero, KeyItemType.AvixTathamsWorkReceipt);
        advanced.Should().Equal(2);
        Published.Should().ContainSingle().Which.Should().BeOfType<QuestProgressedRefreshEvent>();
    }

    [Test]
    public void An_unfinished_objective_holds_the_quest_where_it_is()
    {
        _quest.States[1].AddObjective(new RecordingObjective(_player, "first"));
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1, ItemProgresses = new() { ["first"] = 2 } };

        _lifecycle.Advance(_quest, Hero, Giver).Should().BeFalse();

        _player.Quests["quest"].CurrentState.Should().Be(1);
    }

    [Test]
    public void Advancing_past_the_last_state_completes_the_quest_or_opens_the_reward_menu()
    {
        var reward = new RecordingReward();
        _quest.Rewards.Add(reward);
        OnFinalStep();

        _lifecycle.Advance(_quest, Hero, Giver).Should().BeTrue();
        reward.Given.Should().Be(1);
        _player.Quests["quest"].TimesCompleted.Should().Be(1);

        _quest.AllowRewardSelection = true;
        OnFinalStep(timesCompleted: 1);
        _lifecycle.Advance(_quest, Hero, Giver).Should().BeTrue();

        reward.Given.Should().Be(1, "the menu gives the reward the player picks");
        _engine.CallsTo("SetLocalString").Should().ContainSingle().Which.Arguments.Should().Equal(Hero, "QST_REWARD_SELECTION_QUEST_ID", "quest");
        _menus.Calls.Should().ContainSingle().Which.Arguments.Take(3).Should().Equal(Hero, Hero, QuestMenuNames.QuestRewardSelection);
    }

    // ---- completing

    [Test]
    public void Completing_marks_the_record_saves_the_owed_rewards_first_and_gives_every_reward()
    {
        var completed = new List<uint>();
        var reward = new RecordingReward();
        var saved = new SavedReward();
        _quest.Rewards.Add(reward);
        _quest.Rewards.Add(saved);
        _quest.OnCompleteActions.Add((player, source) => completed.Add(source));
        _quest.KeyItemsRemovedOnComplete.Add(KeyItemType.HalronLinthsWorkReceipt);
        OnFinalStep();

        _lifecycle.Complete(_quest, Hero, Giver, null);

        var record = _player.Quests["quest"];
        record.TimesCompleted.Should().Be(1);
        record.DateLastCompleted.Should().NotBeNull();
        saved.SavedWithStateOf.Should().Be(1, "the owed reward is saved with the completed record");
        saved.Given.Should().Be(1);
        reward.Given.Should().Be(1);
        completed.Should().Equal(Giver);
        _keyItems.Calls.Should().ContainSingle().Which.Member.Should().Be(nameof(IKeyItemService.RemoveKeyItem));
        Messages.Should().Equal("Quest 'Quest' complete!");
        _engine.CallsTo("RemoveJournalQuestEntry").Should().ContainSingle();
        var entry = Entries.Should().ContainSingle().Subject;
        entry.IsQuestCompleted.Should().BeTrue();
        entry.Text.Should().Be("Return for payment");
        _events.CallsTo("SignalEvent").Should().ContainSingle().Which.Arguments[0].Should().Be("SWLOR_COMPLETE_QUEST");
        Published.Should().ContainSingle().Which.Should().BeOfType<QuestCompletedRefreshEvent>();
    }

    [Test]
    public void A_selected_reward_is_given_with_the_rewards_that_cannot_be_selected()
    {
        var always = new RecordingReward();
        var picked = new RecordingReward(selectable: true);
        var other = new RecordingReward(selectable: true);
        _quest.Rewards.AddRange([always, picked, other]);
        _quest.CountsTowardAchievements = false;
        OnFinalStep();

        _lifecycle.Complete(_quest, Hero, Hero, picked);

        always.Given.Should().Be(1);
        picked.Given.Should().Be(1);
        other.Given.Should().Be(0);
        _events.CallsTo("SignalEvent").Should().BeEmpty("player-authored quests do not count toward achievements");
    }

    [Test]
    public void A_quest_completes_only_from_its_final_state_with_every_objective_done()
    {
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1 };
        _lifecycle.CanComplete(_quest, Hero).Should().BeFalse();

        OnFinalStep();
        _quest.States[2].AddObjective(new RecordingObjective(_player, "second"));
        _player.Quests["quest"].ItemProgresses["second"] = 1;
        _lifecycle.CanComplete(_quest, Hero).Should().BeFalse();

        _player.Quests["quest"].ItemProgresses["second"] = 0;
        _lifecycle.CanComplete(_quest, Hero).Should().BeTrue();
        _lifecycle.CanComplete(_quest, Corpse).Should().BeFalse();
    }

    [Test]
    public void GiveRewards_gives_each_reward_of_the_quest()
    {
        var first = new RecordingReward();
        var second = new RecordingReward(selectable: true);
        _quest.Rewards.AddRange([first, second]);

        _lifecycle.GiveRewards(_quest, Hero);

        first.Given.Should().Be(1);
        second.Given.Should().Be(1);
    }

    // ---- abandoning

    [Test]
    public void Abandoning_a_quest_never_completed_removes_it_and_runs_the_abandon_actions()
    {
        var abandoned = new List<uint>();
        _quest.OnAbandonActions.Add(abandoned.Add);
        _quest.KeyItemsRemovedOnAbandon.Add(KeyItemType.AvixTathamsWorkReceipt);
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1 };

        _lifecycle.Abandon(_quest, Hero);

        _player.Quests.Should().NotContainKey("quest");
        _db.Saved.Should().Contain(_player);
        Messages.Should().Equal("Quest 'Quest' has been abandoned!");
        abandoned.Should().Equal(Hero);
        _keyItems.Calls.Should().ContainSingle().Which.Member.Should().Be(nameof(IKeyItemService.RemoveKeyItem));
        _encounters.Calls.Should().ContainSingle();
        Published.Should().ContainSingle().Which.Should().BeOfType<QuestAbandonedRefreshEvent>();
    }

    [Test]
    public void Abandoning_a_repeat_keeps_the_completion_count_and_closes_the_attempt()
    {
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1, TimesCompleted = 2 };

        _lifecycle.Abandon(_quest, Hero);

        _player.Quests["quest"].TimesCompleted.Should().Be(2);
        _player.Quests["quest"].DateLastCompleted.Should().NotBeNull();
        _lifecycle.CanAccept(_quest, Hero).Should().BeTrue("a repeatable quest can be taken again after it is abandoned");
    }

    [Test]
    public void Abandoning_does_nothing_for_a_quest_the_player_does_not_have_or_for_a_dungeon_master()
    {
        _lifecycle.Abandon(_quest, Hero);
        _lifecycle.Abandon(_quest, Dm);

        _db.Saved.Should().BeEmpty();
        Messages.Should().BeEmpty();
    }

    [Test]
    public void A_creature_without_a_player_record_can_neither_complete_nor_abandon()
    {
        // A DM-possessed creature counts as a player to the engine but has no saved record.
        _engine.SetReturnHandler("GetObjectUUID", _ => "nobody");

        _lifecycle.CanComplete(_quest, Hero).Should().BeFalse();
        _lifecycle.Abandon(_quest, Hero);

        _db.Saved.Should().BeEmpty();
        Messages.Should().BeEmpty();
    }

    // ---- forcing completion

    [Test]
    public void Forcing_completion_marks_the_quest_done_without_rewards_and_closes_an_active_journal_entry()
    {
        var reward = new RecordingReward();
        _quest.Rewards.Add(reward);
        _player.Quests["quest"] = new PlayerQuest { CurrentState = 1, ItemProgresses = new() { ["old"] = 3 } };

        _lifecycle.ForceComplete(_quest, Hero);

        var record = _player.Quests["quest"];
        record.TimesCompleted.Should().Be(1);
        record.DateLastCompleted.Should().NotBeNull();
        record.CurrentState.Should().Be(2);
        record.ItemProgresses.Should().BeEmpty();
        reward.Given.Should().Be(0);
        _engine.CallsTo("RemoveJournalQuestEntry").Should().ContainSingle();
        Entries.Should().ContainSingle().Which.IsQuestCompleted.Should().BeTrue();
        Published.Should().ContainSingle().Which.Should().BeOfType<QuestCompletedRefreshEvent>();
    }

    [Test]
    public void Forcing_completion_of_a_quest_never_taken_writes_no_journal_and_ignores_a_dungeon_master()
    {
        _lifecycle.ForceComplete(_quest, Dm);
        _db.Saved.Should().BeEmpty();

        _lifecycle.ForceComplete(_quest, Hero);

        _player.Quests["quest"].TimesCompleted.Should().Be(1);
        Entries.Should().BeEmpty();
        _engine.CallsTo("RemoveJournalQuestEntry").Should().BeEmpty();
    }

    // ---- the lifecycle across logins (formerly QuestLifecycleTests, which compiled QuestDetail with stand-ins)

    [Test]
    public void CompletedQuests_CannotPayOutAgainOrReturnAsActiveOnLogin()
    {
        var reward = new RecordingReward();
        _quest.Rewards.Add(reward);
        _lifecycle.Accept(_quest, Hero, Giver).Should().BeTrue();
        _lifecycle.Advance(_quest, Hero, Giver).Should().BeTrue();
        _lifecycle.Complete(_quest, Hero, Giver, null);
        reward.Given.Should().Be(1);

        _lifecycle.CanComplete(_quest, Hero).Should().BeFalse();
        _lifecycle.Advance(_quest, Hero, Giver).Should().BeFalse();
        _lifecycle.Complete(_quest, Hero, Giver, null);
        reward.Given.Should().Be(1);
        _player.Quests["quest"].TimesCompleted.Should().Be(1);

        _players.ClearCalls();
        LogIn();
        Entries.Should().BeEmpty();
        _player.Quests.Should().ContainKey("quest", "completion history is needed by prerequisites");

        _lifecycle.Accept(_quest, Hero, Giver).Should().BeTrue("a repeatable quest can be explicitly accepted again");
        _player.Quests["quest"].DateLastCompleted.Should().BeNull();
        Entries.Should().ContainSingle().Which.State.Should().Be(1);
    }

    [Test]
    public void RestartAndAdvance_DiscardStaleCountersBeforeInitializingTheNewStage()
    {
        _player.Quests["quest"] = new PlayerQuest
        {
            CurrentState = 2, TimesCompleted = 1, DateLastCompleted = DateTime.UtcNow,
            ItemProgresses = new() { ["old_item"] = 5 },
            KillProgresses = new() { [NPCGroupType.Korriban_AlchemizedFrog] = 1 }
        };
        _quest.States[1].AddObjective(new RecordingObjective(_player, "first"));
        _quest.States[2].AddObjective(new RecordingObjective(_player, "second"));

        _lifecycle.Accept(_quest, Hero, Giver).Should().BeTrue();
        _player.Quests["quest"].ItemProgresses.Should().Equal(new Dictionary<string, int> { ["first"] = 1 });
        _player.Quests["quest"].KillProgresses.Should().BeEmpty();
        _lifecycle.Advance(_quest, Hero, Giver).Should().BeFalse();
        _player.Quests["quest"].ItemProgresses["first"] = 0;
        _lifecycle.Advance(_quest, Hero, Giver).Should().BeTrue();
        _player.Quests["quest"].ItemProgresses.Should().Equal(new Dictionary<string, int> { ["second"] = 1 });
        Entries.Last().Text.Should().Be("Return for payment");
    }

    [Test]
    public void ActiveQuestLogin_RepairsChangedObjectivesWithoutResettingExistingProgress()
    {
        _quest.States[1].AddObjective(new CollectItemObjective("peeled_crayfish", 1));
        _quest.States[1].AddObjective(new CollectItemObjective("other_item", 3));
        _player.Quests["quest"] = new PlayerQuest
        {
            CurrentState = 1, ItemProgresses = new() { ["cooked_crayfish"] = 1, ["other_item"] = 1 }
        };

        LogIn();

        _player.Quests["quest"].ItemProgresses.Should().BeEquivalentTo(
            new Dictionary<string, int> { ["peeled_crayfish"] = 1, ["other_item"] = 1 });
        Entries.Should().ContainSingle().Which.Text.Should().Be("First step");
    }

    /// <summary>The registry's login handler, with the journal delay it asks the engine for run at once.</summary>
    private void LogIn()
    {
        _engine.ClearCalls();
        _quests.LoadPlayerQuests();
        ((Action)_engine.CallsTo("DelayCommand").Single().Arguments[^1]!).Invoke();
    }

    private sealed class Prerequisite(bool met) : IQuestPrerequisite
    {
        public bool Met => met;
    }

    private class RecordingReward(bool selectable = false) : IQuestReward
    {
        public bool IsSelectable => selectable;
        public int Given { get; set; }
    }

    private sealed class SavedReward : RecordingReward, IQuestRewardSavedWithCompletion
    {
        public int SavedWithStateOf { get; set; } = -1;
    }

    /// <summary>An objective that starts its counter at 1 and is done when the test sets it to 0.</summary>
    private sealed class RecordingObjective(Player player, string item) : IQuestObjective
    {
        public void Initialize(string questId) => player.Quests[questId].ItemProgresses[item] = 1;
        public bool IsComplete(string questId) => player.Quests[questId].ItemProgresses[item] == 0;
    }
}
