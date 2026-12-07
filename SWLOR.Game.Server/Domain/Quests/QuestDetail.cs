using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.NWN.API.NWNX;
using Player = SWLOR.Game.Server.Entity.Player;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Domain.Quests
{
    public delegate void AcceptQuestDelegate(uint player, uint questSourceObject);

    public delegate void AbandonQuestDelegate(uint player);
    public delegate void AdvanceQuestDelegate(uint player, uint questSourceObject, int questState);
    public delegate void CompleteQuestDelegate(uint player, uint questSourceObject);

    public class QuestDetail
    {
        public string QuestId { get; set; }
        public string Name { get; set; }
        public bool IsRepeatable { get; set; }
        public GuildType GuildType { get; set; } = GuildType.Invalid;
        public int GuildRank { get; set; } = -1;
        public bool AllowRewardSelection { get; set; }

        /// <summary>
        /// Whether completing this quest counts toward quest-completion achievements.
        /// Player-authored content (e.g. quest contracts) should not.
        /// </summary>
        public bool CountsTowardAchievements { get; set; } = true;

        /// <summary>
        /// When set, invoked with the player and the item just before a turned-in collect-item objective item
        /// is consumed/destroyed. Null for all static quests. Used by systems (such as quest contracts) which
        /// need to reroute turned-in items instead of letting them be destroyed outright.
        /// </summary>
        public Action<uint, uint> CollectedItemHandler { get; set; }

        public List<IQuestReward> Rewards { get; } = new List<IQuestReward>();
        public List<IQuestPrerequisite> Prerequisites { get; } = new List<IQuestPrerequisite>();
        public List<KeyItemType> KeyItemsRemovedOnAbandon { get; } = new();
        public List<KeyItemType> KeyItemsRemovedOnComplete { get; } = new();

        public Dictionary<int, QuestStateDetail> States { get; } = new Dictionary<int, QuestStateDetail>();
        public List<AcceptQuestDelegate> OnAcceptActions { get; } = new List<AcceptQuestDelegate>();
        public List<AbandonQuestDelegate> OnAbandonActions { get; } = new List<AbandonQuestDelegate>();
        public List<AdvanceQuestDelegate> OnAdvanceActions { get; } = new List<AdvanceQuestDelegate>();
        public List<CompleteQuestDelegate> OnCompleteActions { get; } = new List<CompleteQuestDelegate>();

        /// <summary>
        /// Adds a quest state to this quest.
        /// </summary>
        /// <returns>The newly created quest state.</returns>
        protected QuestStateDetail AddState()
        {
            int index = States.Count;
            States[index] = new QuestStateDetail();
            return States[index];
        }

        /// <summary>
        /// Retrieves a state by its index.
        /// </summary>
        /// <param name="state">The index of the state.</param>
        /// <returns>The quest state at a specified index</returns>
        protected QuestStateDetail GetState(int state)
        {
            return States[state];
        }

        /// <summary>
        /// Retrieves the list of quest states ordered by their sequence.
        /// </summary>
        /// <returns>A list of quest states ordered by their sequence</returns>
        protected Dictionary<int, QuestStateDetail> GetStates()
        {
            return States.OrderBy(o => o.Key).ToDictionary(x => x.Key, y => y.Value);
        }

        /// <summary>
        /// Returns true if player can accept this quest. Returns false otherwise.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <returns>true if player can accept, false otherwise</returns>
        public bool CanAccept(uint player, bool sendFeedback = true)
        {
            // Retrieve the player's current quest status for this quest.
            // If they haven't accepted it yet, this will be null.
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            if (dbPlayer == null)
                return false;

            dbPlayer.Quests.TryGetValue(QuestId, out var quest);

            // If the status is null, it's assumed that the player hasn't accepted it yet.
            if (quest != null)
            {
                // If the quest isn't repeatable, prevent the player from accepting it after it's already been completed.
                if (quest.TimesCompleted > 0)
                {
                    // If it's repeatable, then we don't care if they've already completed it.
                    if (!IsRepeatable)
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
            foreach (var prereq in Prerequisites)
            {
                if (!QuestPrerequisite.MeetsPrerequisite(prereq, player))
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
        /// <param name="player">The player to check</param>
        /// <returns>true if player can complete, false otherwise</returns>
        public bool CanComplete(uint player)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return false;

            // Has the player even accepted this quest?
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var quest = dbPlayer != null && dbPlayer.Quests.ContainsKey(QuestId) ? dbPlayer.Quests[QuestId] : null;

            if (quest == null || quest.DateLastCompleted != null) return false;

            // Is the player on the final state of this quest?
            if (quest.CurrentState != GetStates().Count()) return false;

            var state = GetState(quest.CurrentState);
            // Are all objectives complete?
            foreach (var objective in state.GetObjectives())
            {
                if (!QuestObjective.IsComplete(objective, player, QuestId))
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
        /// <param name="player">The player to request a reward from</param>
        /// <param name="questSource">The source of the quest reward giver</param>
        private bool RequestRewardSelectionFromPC(uint player, uint questSource)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return false;

            if (AllowRewardSelection)
            {
                SetLocalString(player, "QST_REWARD_SELECTION_QUEST_ID", QuestId);
                ConversationMenu.Start(player, player, QuestMenuNames.QuestRewardSelection);
            }
            else
            {
                Complete(player, questSource, null);
            }

            return true;
        }

        /// <summary>
        /// Returns the rewards given for completing this quest.
        /// </summary>
        /// <returns></returns>
        public IEnumerable<IQuestReward> GetRewards()
        {
            return Rewards;
        }

        /// <summary>
        /// Gives all rewards for this quest to the player.
        /// </summary>
        /// <param name="player">The player receiving the rewards.</param>
        public void GiveRewards(uint player)
        {
            foreach (var reward in Rewards)
            {
                QuestReward.GiveReward(reward, player);
            }
        }

        /// <summary>
        /// Abandons a quest.
        /// </summary>
        /// <param name="player">The player abandoning a quest.</param>
        public void Abandon(uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            // DM-possessed creatures have no player record.
            if (dbPlayer == null || !dbPlayer.Quests.ContainsKey(QuestId))
                return;

            // This is a repeatable quest. Mark the completion date to now
            // so that we don't lose how many times it's been completed.
            if (dbPlayer.Quests[QuestId].TimesCompleted > 0)
            {
                dbPlayer.Quests[QuestId].DateLastCompleted = DateTime.UtcNow;
            }
            // This quest hasn't been completed yet. It's safe to remove it completely.
            else
            {
                dbPlayer.Quests.Remove(QuestId);
            }

            DB.Set(dbPlayer);
            SendMessageToPC(player, $"Quest '{Name}' has been abandoned!");

            foreach (var action in OnAbandonActions)
            {
                action.Invoke(player);
            }

            foreach (var keyItem in KeyItemsRemovedOnAbandon)
            {
                KeyItem.RemoveKeyItem(player, keyItem);
            }

            QuestEncounter.RefreshVisibilityForPlayer(player);
            Gui.PublishRefreshEvent(player, new QuestAbandonedRefreshEvent(QuestId));
        }

        /// <summary>
        /// Accepts a quest using the configured settings.
        /// </summary>
        /// <param name="player">The player accepting the quest.</param>
        /// <param name="questSource">The source of the quest giver</param>
        public bool Accept(uint player, uint questSource)
        {
            if (!GetIsPC(player) || GetIsDM(player)) return false;

            if (!CanAccept(player))
            {
                return false;
            }

            // By this point, it's assumed the player will accept the quest.
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var quest = Quest.GetQuestById(QuestId);
            var playerQuest = dbPlayer.Quests.ContainsKey(QuestId) ? dbPlayer.Quests[QuestId] : new PlayerQuest();

            // Retrieve the first quest state for this quest.
            playerQuest.CurrentState = 1;
            playerQuest.DateLastCompleted = null;
            playerQuest.ItemProgresses.Clear();
            playerQuest.CombatProgresses.Clear();
            playerQuest.KillProgresses.Clear();
            dbPlayer.Quests[QuestId] = playerQuest;
            DB.Set(dbPlayer);

            var state = GetState(1);
            foreach (var objective in state.GetObjectives())
            {
                QuestObjective.Initialize(objective, player, QuestId);
            }

            // Add the journal entry to the player.
            PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
            {
                Name = quest.Name,
                Text = state.JournalText,
                Tag = QuestId,
                State = playerQuest.CurrentState,
                Priority = 1,
                IsQuestCompleted = false,
                IsQuestDisplayed = true,
                Updated = 0,
                CalendarDay = GetCalendarDay(),
                TimeOfDay = GetTimeHour()
            });

            // Notify them that they've accepted a quest.
            SendMessageToPC(player, "Quest '" + Name + "' accepted. Refer to your journal for more information on this quest.");

            // Run any quest-specific code.
            foreach (var action in OnAcceptActions)
            {
                action.Invoke(player, questSource);
            }

            QuestEncounter.RefreshVisibilityForPlayer(player);
            Gui.PublishRefreshEvent(player, new QuestAcquiredRefreshEvent(QuestId));
            return true;
        }

        /// <summary>
        /// Advances the player to the next quest state.
        /// </summary>
        /// <param name="player">The player advancing to the next quest state</param>
        /// <param name="questSource">The source of quest advancement</param>
        public bool Advance(uint player, uint questSource)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return false;

            // Retrieve the player's current quest state.
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var quest = Quest.GetQuestById(QuestId);
            var playerQuest = dbPlayer.Quests.ContainsKey(QuestId) ? dbPlayer.Quests[QuestId] : new PlayerQuest();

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
                (playerQuest.TimesCompleted > 0 && !IsRepeatable)) return false;

            var currentState = GetState(playerQuest.CurrentState);

            // Check quest objectives. If not complete, exit early.
            foreach (var objective in currentState.GetObjectives())
            {
                if (!QuestObjective.IsComplete(objective, player, QuestId))
                    return false;
            }

            var lastState = GetStates().Last();

            // If this is the last state, the assumption is that it's time to complete the quest.
            if (playerQuest.CurrentState == lastState.Key)
            {
                return RequestRewardSelectionFromPC(player, questSource);
            }
            else
            {
                // Progress player's quest status to the next state.
                playerQuest.CurrentState++;
                playerQuest.ItemProgresses.Clear();
                playerQuest.CombatProgresses.Clear();
                playerQuest.KillProgresses.Clear();
                var nextState = GetState(playerQuest.CurrentState);

                // Update the player's journal
                PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
                {
                    Name = quest.Name,
                    Text = nextState.JournalText,
                    Tag = QuestId,
                    State = playerQuest.CurrentState,
                    Priority = 1,
                    IsQuestCompleted = false,
                    IsQuestDisplayed = true,
                    Updated = 0,
                    CalendarDay = GetCalendarDay(),
                    TimeOfDay = GetTimeHour()
                });

                // Notify the player they've progressed.
                SendMessageToPC(player, "Objective for quest '" + Name + "' complete! Check your journal for information on the next objective.");

                // Save changes
                dbPlayer.Quests[QuestId] = playerQuest;
                DB.Set(dbPlayer);

                // Create any extended data entries for the next state of the quest.
                foreach (var objective in nextState.GetObjectives())
                {
                    QuestObjective.Initialize(objective, player, QuestId);
                }

                foreach (var keyItem in currentState.KeyItemsGrantedOnAdvance)
                {
                    KeyItem.GiveKeyItem(player, keyItem);
                }

                // Run any quest-specific code.
                foreach (var action in OnAdvanceActions)
                {
                    action.Invoke(player, questSource, playerQuest.CurrentState);
                }

                QuestEncounter.RefreshVisibilityForPlayer(player);
                Gui.PublishRefreshEvent(player, new QuestProgressedRefreshEvent(QuestId));
                return true;
            }
        }

        /// <summary>
        /// Marks this quest as completed for a player without granting rewards, running completion
        /// actions, or requiring objectives to be met. Used by DM tooling to open quest-gated
        /// content such as capstone perk unlocks.
        /// </summary>
        /// <param name="player">The player whose quest record is marked complete.</param>
        public void ForceComplete(uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(QuestId) ? dbPlayer.Quests[QuestId] : new PlayerQuest();
            var hadActiveJournalEntry = quest.CurrentState > 0 && quest.TimesCompleted <= 0;

            if (quest.TimesCompleted <= 0)
            {
                quest.TimesCompleted = 1;
                quest.DateLastCompleted = DateTime.UtcNow;
            }

            quest.CurrentState = GetStates().Count();
            quest.ItemProgresses.Clear();
            quest.CombatProgresses.Clear();
            quest.KillProgresses.Clear();
            dbPlayer.Quests[QuestId] = quest;
            DB.Set(dbPlayer);

            if (hadActiveJournalEntry)
            {
                // The quest was in the player's journal as active. Mirror Complete()'s journal
                // handling: custom entries cannot be removed outright, so the entry is re-added
                // flagged as completed and drops off entirely at the player's next login.
                RemoveJournalQuestEntry(QuestId, player, false);

                if (States.ContainsKey(quest.CurrentState))
                {
                    PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
                    {
                        Name = Name,
                        Text = States[quest.CurrentState].JournalText,
                        Tag = QuestId,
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

            QuestEncounter.RefreshVisibilityForPlayer(player);
            Gui.PublishRefreshEvent(player, new QuestCompletedRefreshEvent(QuestId));
        }

        /// <summary>
        /// Completes a quest for a player. If a reward is selected, that reward will be given to the player.
        /// Otherwise, all rewards configured for this quest will be given to the player.
        /// </summary>
        /// <param name="player">The player completing the quest.</param>
        /// <param name="questSource">The source of the quest completion</param>
        /// <param name="selectedReward">The reward selected by the player</param>
        public void Complete(uint player, uint questSource, IQuestReward selectedReward)
        {
            if (!GetIsPC(player) ||
                GetIsDM(player) ||
                GetIsDead(player) ||
                GetCurrentHitPoints(player) <= 0)
                return;
            if (!CanComplete(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(QuestId) ? dbPlayer.Quests[QuestId] : new PlayerQuest();

            // Mark player as being on the last state of the quest.
            quest.CurrentState = GetStates().Count();
            quest.TimesCompleted++;

            // Note - we must update the database before we give rewards.  Otherwise rewards that update the
            // database (e.g. key items) will be discarded when we commit this change.
            quest.ItemProgresses.Clear();
            quest.CombatProgresses.Clear();
            quest.KillProgresses.Clear();
            quest.DateLastCompleted = DateTime.UtcNow;
            dbPlayer.Quests[QuestId] = quest;

            // No selected reward: every reward is given. A selected reward: it and every reward that is not selectable (gold, GP, etc).
            var given = selectedReward == null
                ? Rewards.ToList()
                : Rewards.Where(x => !x.IsSelectable).Append(selectedReward).ToList();

            // Rewards that record what they owe do it in the completion's own save, so a stop before they are given cannot lose them.
            foreach (var reward in given.OfType<IQuestRewardSavedWithCompletion>())
            {
                QuestReward.SaveWithCompletion(reward, player, dbPlayer);
            }

            DB.Set(dbPlayer);

            foreach (var reward in given)
            {
                QuestReward.GiveReward(reward, player);
            }

            foreach (var action in OnCompleteActions)
            {
                action.Invoke(player, questSource);
            }

            foreach (var keyItem in KeyItemsRemovedOnComplete)
            {
                KeyItem.RemoveKeyItem(player, keyItem);
            }

            SendMessageToPC(player, "Quest '" + Name + "' complete!");
            RemoveJournalQuestEntry(QuestId, player, false);

            // Custom journal entries cannot be removed by RemoveJournalQuestEntry, so the entry is
            // re-added flagged as completed. This updates the player's journal immediately; the entry
            // drops off entirely at their next login since only active quests are re-applied then.
            PlayerPlugin.AddCustomJournalEntry(player, new JournalEntry
            {
                Name = Name,
                Text = States[quest.CurrentState].JournalText,
                Tag = QuestId,
                State = quest.CurrentState,
                Priority = 1,
                IsQuestCompleted = true,
                IsQuestDisplayed = true,
                Updated = 1,
                CalendarDay = GetCalendarDay(),
                TimeOfDay = GetTimeHour()
            }, true);

            QuestEncounter.RefreshVisibilityForPlayer(player);

            if (CountsTowardAchievements)
                EventsPlugin.SignalEvent("SWLOR_COMPLETE_QUEST", player);

            Gui.PublishRefreshEvent(player, new QuestCompletedRefreshEvent(QuestId));
        }
    }
}
