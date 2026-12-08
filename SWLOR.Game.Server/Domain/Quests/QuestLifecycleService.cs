using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.NWN.API.NWNX;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What a quest does for a player (a part of the quest service, Readmes/MaintainabilityRefactorStaticHelpers.md, P5-12i2): accepting,
    /// advancing, completing and abandoning a quest, its journal entries and its rewards, the bodies that were the members of
    /// <see cref="QuestDetail"/>, moved here unchanged. The quest's own values are read as <c>detail.</c> and the services it reached through
    /// the lookup are this class's fields. The quest registry and the quest encounters reach it through <see cref="IQuestLifecycleSteps"/>.
    /// </summary>
    public class QuestLifecycleService : IQuestLifecycleService
    {
        private readonly IDBService _db;
        private readonly IGuiService _gui;
        private readonly IKeyItemService _keyItem;
        private readonly IQuestService _quest;
        private readonly IQuestEncounterService _questEncounter;
        private readonly IConversationMenuService _conversationMenu;
        private readonly IQuestObjectiveService _questObjective;
        private readonly IQuestPrerequisiteService _questPrerequisite;
        private readonly IQuestRewardService _questReward;

        public QuestLifecycleService(
            IDBService db,
            IGuiService gui,
            IKeyItemService keyItem,
            IQuestService quest,
            IQuestEncounterService questEncounter,
            IConversationMenuService conversationMenu,
            IQuestObjectiveService questObjective,
            IQuestPrerequisiteService questPrerequisite,
            IQuestRewardService questReward)
        {
            _db = db;
            _gui = gui;
            _keyItem = keyItem;
            _quest = quest;
            _questEncounter = questEncounter;
            _conversationMenu = conversationMenu;
            _questObjective = questObjective;
            _questPrerequisite = questPrerequisite;
            _questReward = questReward;
        }

        /// <summary>
        /// Gives the quest registry and the quest encounters this lifecycle. They cannot take it through their constructors: it reads the
        /// registry and refreshes the encounters. A reload rebuilds all three, so the handler runs again.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterQuestLifecycle()
        {
            _quest.RegisterQuestLifecycle(this);
            _questEncounter.RegisterQuestLifecycle(this);
        }

        /// <summary>
        /// Returns true if player can accept this quest. Returns false otherwise.
        /// </summary>
        /// <param name="detail">The quest to check</param>
        /// <param name="player">The player to check</param>
        /// <returns>true if player can accept, false otherwise</returns>
        public bool CanAccept(QuestDetail detail, uint player, bool sendFeedback = true)
        {
            // Retrieve the player's current quest status for this quest.
            // If they haven't accepted it yet, this will be null.
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            if (dbPlayer == null)
                return false;

            dbPlayer.Quests.TryGetValue(detail.QuestId, out var quest);

            // If the status is null, it's assumed that the player hasn't accepted it yet.
            if (quest != null)
            {
                // If the quest isn't repeatable, prevent the player from accepting it after it's already been completed.
                if (quest.TimesCompleted > 0)
                {
                    // If it's repeatable, then we don't care if they've already completed it.
                    if (!detail.IsRepeatable)
                    {
                        if (sendFeedback)
                            SendMessageToPC(player, "You have already completed this quest.");
                        return false;
                    }
                }
                // If the player already accepted the quest, prevent them from accepting it again.
                else
                {
                    if (sendFeedback)
                        SendMessageToPC(player, "You have already accepted this quest.");
                    return false;
                }
            }

            // Check whether the player meets all necessary prerequisites.
            foreach (var prereq in detail.Prerequisites)
            {
                if (!_questPrerequisite.MeetsPrerequisite(prereq, player))
                {
                    if (sendFeedback)
                        SendMessageToPC(player, "You do not meet the prerequisites necessary to accept this quest.");
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Returns true if player can complete this quest. Returns false otherwise.
        /// </summary>
        /// <param name="detail">The quest to check</param>
        /// <param name="player">The player to check</param>
        /// <returns>true if player can complete, false otherwise</returns>
        public bool CanComplete(QuestDetail detail, uint player)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return false;

            // Has the player even accepted this quest?
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer != null && dbPlayer.Quests.ContainsKey(detail.QuestId) ? dbPlayer.Quests[detail.QuestId] : null;

            if (quest == null || quest.DateLastCompleted != null) return false;

            // Is the player on the final state of this quest?
            if (quest.CurrentState != detail.GetStates().Count()) return false;

            var state = detail.GetState(quest.CurrentState);
            // Are all objectives complete?
            foreach (var objective in state.GetObjectives())
            {
                if (!_questObjective.IsComplete(objective, player, detail.QuestId))
                {
                    return false;
                }
            }

            // Met all requirements. We can complete this quest.
            return true;
        }

        /// <summary>
        /// Opens the reward selection menu wherein players can select the reward they want.
        /// If quest is not configured to allow reward selection, quest will be marked complete instead
        /// and all rewards will be given to the player.
        /// </summary>
        /// <param name="detail">The quest being completed</param>
        /// <param name="player">The player to request a reward from</param>
        /// <param name="questSource">The source of the quest reward giver</param>
        private bool RequestRewardSelectionFromPC(QuestDetail detail, uint player, uint questSource)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return false;

            if (detail.AllowRewardSelection)
            {
                SetLocalString(player, "QST_REWARD_SELECTION_QUEST_ID", detail.QuestId);
                _conversationMenu.Start(player, player, QuestMenuNames.QuestRewardSelection);
            }
            else
            {
                Complete(detail, player, questSource, null);
            }

            return true;
        }

        /// <summary>
        /// Gives all rewards for this quest to the player.
        /// </summary>
        /// <param name="detail">The quest whose rewards are given.</param>
        /// <param name="player">The player receiving the rewards.</param>
        public void GiveRewards(QuestDetail detail, uint player)
        {
            foreach (var reward in detail.Rewards)
            {
                _questReward.GiveReward(reward, player);
            }
        }

        /// <summary>
        /// Abandons a quest.
        /// </summary>
        /// <param name="detail">The quest being abandoned.</param>
        /// <param name="player">The player abandoning a quest.</param>
        public void Abandon(QuestDetail detail, uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            // DM-possessed creatures have no player record.
            if (dbPlayer == null || !dbPlayer.Quests.ContainsKey(detail.QuestId))
                return;

            // This is a repeatable quest. Mark the completion date to now
            // so that we don't lose how many times it's been completed.
            if (dbPlayer.Quests[detail.QuestId].TimesCompleted > 0)
            {
                dbPlayer.Quests[detail.QuestId].DateLastCompleted = DateTime.UtcNow;
            }
            // This quest hasn't been completed yet. It's safe to remove it completely.
            else
            {
                dbPlayer.Quests.Remove(detail.QuestId);
            }

            _db.Set(dbPlayer);
            SendMessageToPC(player, $"Quest '{detail.Name}' has been abandoned!");

            foreach (var action in detail.OnAbandonActions)
            {
                action.Invoke(player);
            }

            foreach (var keyItem in detail.KeyItemsRemovedOnAbandon)
            {
                _keyItem.RemoveKeyItem(player, keyItem);
            }

            _questEncounter.RefreshVisibilityForPlayer(player);
            _gui.PublishRefreshEvent(player, new QuestAbandonedRefreshEvent(detail.QuestId));
        }

        /// <summary>
        /// Accepts a quest using the configured settings.
        /// </summary>
        /// <param name="detail">The quest being accepted.</param>
        /// <param name="player">The player accepting the quest.</param>
        /// <param name="questSource">The source of the quest giver</param>
        public bool Accept(QuestDetail detail, uint player, uint questSource)
        {
            if (!GetIsPC(player) || GetIsDM(player)) return false;

            if (!CanAccept(detail, player))
            {
                return false;
            }

            // By this point, it's assumed the player will accept the quest.
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = _quest.GetQuestById(detail.QuestId);
            var playerQuest = dbPlayer.Quests.ContainsKey(detail.QuestId) ? dbPlayer.Quests[detail.QuestId] : new PlayerQuest();

            // Retrieve the first quest state for this quest.
            playerQuest.CurrentState = 1;
            playerQuest.DateLastCompleted = null;
            playerQuest.ItemProgresses.Clear();
            playerQuest.CombatProgresses.Clear();
            playerQuest.KillProgresses.Clear();
            dbPlayer.Quests[detail.QuestId] = playerQuest;
            _db.Set(dbPlayer);

            var state = detail.GetState(1);
            foreach (var objective in state.GetObjectives())
            {
                _questObjective.Initialize(objective, player, detail.QuestId);
            }

            // Add the journal entry to the player.
            PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
            {
                Name = quest.Name,
                Text = state.JournalText,
                Tag = detail.QuestId,
                State = playerQuest.CurrentState,
                Priority = 1,
                IsQuestCompleted = false,
                IsQuestDisplayed = true,
                Updated = 0,
                CalendarDay = GetCalendarDay(),
                TimeOfDay = GetTimeHour()
            });

            // Notify them that they've accepted a quest.
            SendMessageToPC(player, "Quest '" + detail.Name + "' accepted. Refer to your journal for more information on this quest.");

            // Run any quest-specific code.
            foreach (var action in detail.OnAcceptActions)
            {
                action.Invoke(player, questSource);
            }

            _questEncounter.RefreshVisibilityForPlayer(player);
            _gui.PublishRefreshEvent(player, new QuestAcquiredRefreshEvent(detail.QuestId));
            return true;
        }

        /// <summary>
        /// Advances the player to the next quest state.
        /// </summary>
        /// <param name="detail">The quest being advanced.</param>
        /// <param name="player">The player advancing to the next quest state</param>
        /// <param name="questSource">The source of quest advancement</param>
        public bool Advance(QuestDetail detail, uint player, uint questSource)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return false;

            // Retrieve the player's current quest state.
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = _quest.GetQuestById(detail.QuestId);
            var playerQuest = dbPlayer.Quests.ContainsKey(detail.QuestId) ? dbPlayer.Quests[detail.QuestId] : new PlayerQuest();

            // Can't find a state? Notify the player they haven't accepted the quest.
            if (playerQuest.CurrentState <= 0)
            {
                SendMessageToPC(player, "You have not accepted this quest yet.");
                return false;
            }

            // If this quest has already been completed, exit early.
            // This is used in case a module builder incorrectly configures a quest.
            // We don't want to risk giving duplicate rewards.
            if (playerQuest.DateLastCompleted != null ||
                (playerQuest.TimesCompleted > 0 && !detail.IsRepeatable)) return false;

            var currentState = detail.GetState(playerQuest.CurrentState);

            // Check quest objectives. If not complete, exit early.
            foreach (var objective in currentState.GetObjectives())
            {
                if (!_questObjective.IsComplete(objective, player, detail.QuestId))
                    return false;
            }

            var lastState = detail.GetStates().Last();

            // If this is the last state, the assumption is that it's time to complete the quest.
            if (playerQuest.CurrentState == lastState.Key)
            {
                return RequestRewardSelectionFromPC(detail, player, questSource);
            }
            else
            {
                // Progress player's quest status to the next state.
                playerQuest.CurrentState++;
                playerQuest.ItemProgresses.Clear();
                playerQuest.CombatProgresses.Clear();
                playerQuest.KillProgresses.Clear();
                var nextState = detail.GetState(playerQuest.CurrentState);

                // Update the player's journal
                PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
                {
                    Name = quest.Name,
                    Text = nextState.JournalText,
                    Tag = detail.QuestId,
                    State = playerQuest.CurrentState,
                    Priority = 1,
                    IsQuestCompleted = false,
                    IsQuestDisplayed = true,
                    Updated = 0,
                    CalendarDay = GetCalendarDay(),
                    TimeOfDay = GetTimeHour()
                });

                // Notify the player they've progressed.
                SendMessageToPC(player, "Objective for quest '" + detail.Name + "' complete! Check your journal for information on the next objective.");

                // Save changes
                dbPlayer.Quests[detail.QuestId] = playerQuest;
                _db.Set(dbPlayer);

                // Create any extended data entries for the next state of the quest.
                foreach (var objective in nextState.GetObjectives())
                {
                    _questObjective.Initialize(objective, player, detail.QuestId);
                }

                foreach (var keyItem in currentState.KeyItemsGrantedOnAdvance)
                {
                    _keyItem.GiveKeyItem(player, keyItem);
                }

                // Run any quest-specific code.
                foreach (var action in detail.OnAdvanceActions)
                {
                    action.Invoke(player, questSource, playerQuest.CurrentState);
                }

                _questEncounter.RefreshVisibilityForPlayer(player);
                _gui.PublishRefreshEvent(player, new QuestProgressedRefreshEvent(detail.QuestId));
                return true;
            }
        }

        /// <summary>
        /// Marks this quest as completed for a player without granting rewards, running completion
        /// actions, or requiring objectives to be met. Used by DM tooling to open quest-gated
        /// content such as capstone perk unlocks.
        /// </summary>
        /// <param name="detail">The quest being marked complete.</param>
        /// <param name="player">The player whose quest record is marked complete.</param>
        public void ForceComplete(QuestDetail detail, uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(detail.QuestId) ? dbPlayer.Quests[detail.QuestId] : new PlayerQuest();
            var hadActiveJournalEntry = quest.CurrentState > 0 && quest.TimesCompleted <= 0;

            if (quest.TimesCompleted <= 0)
            {
                quest.TimesCompleted = 1;
                quest.DateLastCompleted = DateTime.UtcNow;
            }

            quest.CurrentState = detail.GetStates().Count();
            quest.ItemProgresses.Clear();
            quest.CombatProgresses.Clear();
            quest.KillProgresses.Clear();
            dbPlayer.Quests[detail.QuestId] = quest;
            _db.Set(dbPlayer);

            if (hadActiveJournalEntry)
            {
                // The quest was in the player's journal as active. Mirror Complete()'s journal
                // handling: custom entries cannot be removed outright, so the entry is re-added
                // flagged as completed and drops off entirely at the player's next login.
                RemoveJournalQuestEntry(detail.QuestId, player, false);

                if (detail.States.ContainsKey(quest.CurrentState))
                {
                    PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
                    {
                        Name = detail.Name,
                        Text = detail.States[quest.CurrentState].JournalText,
                        Tag = detail.QuestId,
                        State = quest.CurrentState,
                        Priority = 1,
                        IsQuestCompleted = true,
                        IsQuestDisplayed = true,
                        Updated = 1,
                        CalendarDay = GetCalendarDay(),
                        TimeOfDay = GetTimeHour()
                    }, true);
                }
            }

            _questEncounter.RefreshVisibilityForPlayer(player);
            _gui.PublishRefreshEvent(player, new QuestCompletedRefreshEvent(detail.QuestId));
        }

        /// <summary>
        /// Completes a quest for a player. If a reward is selected, that reward will be given to the player.
        /// Otherwise, all rewards configured for this quest will be given to the player.
        /// </summary>
        /// <param name="detail">The quest being completed.</param>
        /// <param name="player">The player completing the quest.</param>
        /// <param name="questSource">The source of the quest completion</param>
        /// <param name="selectedReward">The reward selected by the player</param>
        public void Complete(QuestDetail detail, uint player, uint questSource, IQuestReward selectedReward)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return;
            if (!CanComplete(detail, player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(detail.QuestId) ? dbPlayer.Quests[detail.QuestId] : new PlayerQuest();

            // Mark player as being on the last state of the quest.
            quest.CurrentState = detail.GetStates().Count();
            quest.TimesCompleted++;

            // Note - we must update the database before we give rewards.  Otherwise rewards that update the
            // database (e.g. key items) will be discarded when we commit this change.
            quest.ItemProgresses.Clear();
            quest.CombatProgresses.Clear();
            quest.KillProgresses.Clear();
            quest.DateLastCompleted = DateTime.UtcNow;
            dbPlayer.Quests[detail.QuestId] = quest;

            // No selected reward: every reward is given. A selected reward: it and every reward that is not selectable (gold, GP, etc).
            var given = selectedReward == null
                ? detail.Rewards.ToList()
                : detail.Rewards.Where(x => !x.IsSelectable).Append(selectedReward).ToList();

            // Rewards that record what they owe do it in the completion's own save, so a stop before they are given cannot lose them.
            foreach (var reward in given.OfType<IQuestRewardSavedWithCompletion>())
            {
                _questReward.SaveWithCompletion(reward, player, dbPlayer);
            }

            _db.Set(dbPlayer);

            foreach (var reward in given)
            {
                _questReward.GiveReward(reward, player);
            }

            foreach (var action in detail.OnCompleteActions)
            {
                action.Invoke(player, questSource);
            }

            foreach (var keyItem in detail.KeyItemsRemovedOnComplete)
            {
                _keyItem.RemoveKeyItem(player, keyItem);
            }

            SendMessageToPC(player, "Quest '" + detail.Name + "' complete!");
            RemoveJournalQuestEntry(detail.QuestId, player, false);

            // Custom journal entries cannot be removed by RemoveJournalQuestEntry, so the entry is
            // re-added flagged as completed. This updates the player's journal immediately; the entry
            // drops off entirely at their next login since only active quests are re-applied then.
            PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
            {
                Name = detail.Name,
                Text = detail.States[quest.CurrentState].JournalText,
                Tag = detail.QuestId,
                State = quest.CurrentState,
                Priority = 1,
                IsQuestCompleted = true,
                IsQuestDisplayed = true,
                Updated = 1,
                CalendarDay = GetCalendarDay(),
                TimeOfDay = GetTimeHour()
            }, true);

            _questEncounter.RefreshVisibilityForPlayer(player);

            if (detail.CountsTowardAchievements)
                EventsPlugin.SignalEvent("SWLOR_COMPLETE_QUEST", player);

            _gui.PublishRefreshEvent(player, new QuestCompletedRefreshEvent(detail.QuestId));
        }
    }
}
