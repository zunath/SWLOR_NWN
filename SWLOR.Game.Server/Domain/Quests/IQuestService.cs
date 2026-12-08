using SWLOR.Game.Server.Entity;
using System.Collections.Generic;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// The quest registry (every quest definition, plus the quests contracts register at runtime), accepting and
    /// advancing quests, the item collector placeables and the kill and trigger progression. Static callers reach
    /// the container's instance of this interface through <c>GameServices.Quest</c>; the event handlers are on <see cref="QuestService"/>.
    /// </summary>
    public interface IQuestService : IQuestAdvancer
    {
        /// <summary>
        /// When the module loads, data is cached to speed up searches later.
        /// </summary>
        void CacheData();

        /// <summary>
        /// When the module loads, all quests will be retrieved with reflection and stored into a cache.
        /// </summary>
        void RegisterQuests();

        /// <summary>
        /// Retrieves all quests associated with a guild.
        /// </summary>
        /// <param name="guild">The guild to search for</param>
        /// <param name="rank">The rank to search for</param>
        /// <returns>A list of quests associated with the guild.</returns>
        List<QuestDetail> GetQuestsByGuild(GuildType guild, int rank);

        /// <summary>
        /// When a player enters the module, load their quests.
        /// </summary>
        void LoadPlayerQuests();

        /// <summary>
        /// Retrieves a quest by its Id. If the quest has not been registered, a KeyNotFoundException will be thrown.
        /// </summary>
        /// <param name="questId">The quest Id to search for.</param>
        /// <returns>The quest detail matching this Id.</returns>
        QuestDetail GetQuestById(string questId);

        /// <summary>
        /// Retrieves a quest by its Id, or null if it has not been registered.
        /// Use this instead of <see cref="GetQuestById"/> when a missing quest is an expected, recoverable condition.
        /// </summary>
        /// <param name="questId">The quest Id to search for.</param>
        /// <returns>The quest detail matching this Id, or null if it isn't registered.</returns>
        QuestDetail GetQuestByIdOrDefault(string questId);

        /// <summary>
        /// Registers (or replaces) a quest at runtime, outside of the reflection-based <see cref="RegisterQuests"/> pass.
        /// Used by systems which build quests dynamically, such as player-authored quest contracts.
        /// </summary>
        /// <param name="quest">The quest to register.</param>
        void RegisterRuntimeQuest(QuestDetail quest);

        /// <summary>
        /// Gives the registry the rule checker it asks while a player progresses a quest (<see cref="IQuestRules"/>). The checker reads this
        /// registry, so it registers itself from a boot handler instead of being taken through the constructor.
        /// </summary>
        void RegisterQuestRules(IQuestRules rules);

        /// <summary>
        /// Gives the registry the lifecycle that accepts, advances, abandons and completes its quests (<see cref="IQuestLifecycleSteps"/>).
        /// The lifecycle reads this registry, so it registers itself from a boot handler instead of being taken through the constructor.
        /// </summary>
        void RegisterQuestLifecycle(IQuestLifecycleSteps lifecycle);

        /// <summary>
        /// Removes a runtime-registered quest so it can no longer be accepted, advanced, or completed.
        /// Players who have already accepted the quest are unaffected until <see cref="LoadPlayerQuests"/> hardens their journal.
        /// </summary>
        /// <param name="questId">The Id of the quest to remove.</param>
        void UnregisterRuntimeQuest(string questId);

        /// <summary>
        /// Retrieves the quests associated with an NPC group.
        /// If no quests are associated with this NPC group, an empty list will be returned.
        /// </summary>
        /// <param name="npcGroupType">The NPC group to search for</param>
        /// <returns>A list of quests associated with an NPC group.</returns>
        List<string> GetQuestsAssociatedWithNPCGroup(NPCGroupType npcGroupType);

        /// <summary>Credits only the reporting player's active, matching combat objectives.</summary>
        void RecordCombatObjective(uint player, string key, uint source);

        void AbandonQuest(uint player, string questId);

        /// <summary>
        /// Marks a quest as completed for a player without granting rewards or running completion
        /// actions. Used by DM tooling to open quest-gated content such as capstone perk unlocks.
        /// If the quest Id is invalid, an exception will be thrown.
        /// </summary>
        /// <param name="player">The player whose quest record is marked complete.</param>
        /// <param name="questId">The Id of the quest to mark complete.</param>
        void ForceCompleteQuest(uint player, string questId);

        /// <summary>
        /// Makes a player accept a quest by the specified Id.
        /// If the quest Id is invalid, an exception will be thrown.
        /// </summary>
        /// <param name="player">The player who is accepting the quest</param>
        /// <param name="questId">The Id of the quest to accept.</param>
        bool AcceptQuest(uint player, string questId);

        /// <summary>
        /// Makes a player accept a quest while preserving the creature or placeable that offered it.
        /// Conversation callbacks attached to the quest run against this source.
        /// </summary>
        bool AcceptQuest(uint player, uint questSource, string questId);

        /// <summary>
        /// Whether a player record has accepted a quest and not yet completed it. A missing record (a DM avatar or a
        /// DM-possessed creature) has no active quests.
        /// </summary>
        bool RecordHasActiveQuest(Player dbPlayer, string questId);

        bool CanAcceptQuest(uint player, string questId);

        /// <summary>
        /// Forces a player to open a collection placeable in which they will put items needed for the quest.
        /// </summary>
        /// <param name="player">The player who will open the collection placeable.</param>
        /// <param name="questId">The quest to collect items for.</param>
        bool RequestItemsFromPlayer(uint player, string questId);

        /// <summary>
        /// Opens the quest item collector and records the conversation object that owns the hand-in.
        /// </summary>
        bool RequestItemsFromPlayer(uint player, uint questSource, string questId);

        /// <summary>
        /// When an NPC is killed, any objectives for quests a player currently has active will be updated.
        /// </summary>
        void ProgressKillTargetObjectives();

        /// <summary>
        /// When an item collector placeable is opened,
        /// </summary>
        void OpenItemCollector();

        /// <summary>
        /// When an item collector placeable is closed, clear its inventory and destroy it.
        /// </summary>
        void CloseItemCollector();

        /// <summary>
        /// When an item collector placeable is disturbed,
        /// </summary>
        void DisturbItemCollector();

        /// <summary>
        /// When a player uses a quest placeable, handle the progression.
        /// </summary>
        void UseQuestPlaceable();

        /// <summary>
        /// When a player enters a quest trigger, handle the progression.
        /// </summary>
        void EnterQuestTrigger();

        /// <summary>
        /// Handles advancing a player's quest when they enter a trigger or click a quest placeable.
        /// Trigger or placeable must have both QUEST_ID (string) and QUEST_STATE (int) set in order for this to work, otherwise an error will be raised.
        /// </summary>
        /// <param name="player">The player who entered the trigger or clicked a placeable.</param>
        /// <param name="triggerOrPlaceable">The trigger or placeable</param>
        void TriggerAndPlaceableProgression(uint player, uint triggerOrPlaceable);

        int CalculateQuestGoldReward(uint player, bool isGuildQuest, int baseAmount);
    }
}
