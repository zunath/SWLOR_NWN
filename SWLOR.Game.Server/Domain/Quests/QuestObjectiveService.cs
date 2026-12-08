using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Entity;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the quest objectives do (a part of the quest service, Readmes/MaintainabilityRefactorStaticHelpers.md, P5-12i1): the bodies that
    /// were the members of <see cref="CollectItemObjective"/>, <see cref="KillTargetObjective"/> (with the two kinds that count only some
    /// kills), <see cref="CombatObjective"/> and <see cref="TwinPistolTrialObjective"/>, moved here unchanged. The objective's own fields are
    /// read as <c>objective.</c> and the services it reached through the lookup are this class's fields. An objective type with no case throws
    /// at the first use. The quest registry and the quest encounters reach it through <see cref="IQuestRules"/>.
    /// </summary>
    public class QuestObjectiveService : IQuestObjectiveService
    {
        private readonly IDBService _db;
        private readonly ICacheService _cache;
        private readonly IItemService _item;
        private readonly IQuestService _quest;
        private readonly IQuestEncounterService _encounters;
        private readonly INPCGroupService _npcGroup;
        private readonly ICapstoneProofService _capstoneProof;
        private readonly IKeyItemService _keyItem;

        public QuestObjectiveService(
            IDBService db,
            ICacheService cache,
            IItemService item,
            IQuestService quest,
            IQuestEncounterService encounters,
            INPCGroupService npcGroup,
            ICapstoneProofService capstoneProof,
            IKeyItemService keyItem)
        {
            _db = db;
            _cache = cache;
            _item = item;
            _quest = quest;
            _encounters = encounters;
            _npcGroup = npcGroup;
            _capstoneProof = capstoneProof;
            _keyItem = keyItem;
        }

        /// <summary>
        /// Gives the quest registry and the quest encounters this checker. They cannot take it through their constructors: it reads the
        /// registry for the quest names. A reload rebuilds all three, so the handler runs again.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterQuestRules()
        {
            _quest.RegisterQuestRules(this);
            _encounters.RegisterQuestRules(this);
        }

        public void Initialize(IQuestObjective objective, uint player, string questId)
        {
            switch (objective)
            {
                case CollectItemObjective collect:
                    InitializeCollectItem(collect, player, questId);
                    break;
                case KillTargetObjective kill:
                    InitializeKillTarget(kill, player, questId);
                    break;
                case CombatObjective combat:
                    InitializeCombat(combat, player, questId);
                    break;
                case TwinPistolTrialObjective:
                    break;
                default:
                    throw NoCase(objective);
            }
        }

        public void Advance(IQuestObjective objective, uint player, string questId)
        {
            switch (objective)
            {
                case CollectItemObjective collect:
                    AdvanceCollectItem(collect, player, questId);
                    break;
                case KillTargetObjective kill:
                    AdvanceKillTarget(kill, player, questId);
                    break;
                case CombatObjective combat:
                    AdvanceCombat(combat, player, questId);
                    break;
                case TwinPistolTrialObjective:
                    break;
                default:
                    throw NoCase(objective);
            }
        }

        public bool IsComplete(IQuestObjective objective, uint player, string questId)
        {
            switch (objective)
            {
                case CollectItemObjective collect:
                    return IsCollectItemComplete(collect, player, questId);
                case KillTargetObjective kill:
                    return IsKillTargetComplete(kill, player, questId);
                case CombatObjective combat:
                    return IsCombatComplete(combat, player, questId);
                case TwinPistolTrialObjective trial:
                    return IsTwinPistolTrialComplete(trial, player);
                default:
                    throw NoCase(objective);
            }
        }

        public string GetCurrentStateText(IQuestObjective objective, uint player, string questId)
        {
            switch (objective)
            {
                case CollectItemObjective collect:
                    return GetCollectItemStateText(collect, player, questId);
                case KillTargetObjective kill:
                    return GetKillTargetStateText(kill, player, questId);
                case CombatObjective combat:
                    return GetCombatStateText(combat, player, questId);
                case TwinPistolTrialObjective trial:
                    return GetTwinPistolTrialStateText(trial, player, questId);
                default:
                    throw NoCase(objective);
            }
        }

        /// <summary>Whether this kill of the objective's group counts for this party member.</summary>
        public bool CountsKill(KillTargetObjective objective, uint player, uint creature)
        {
            switch (objective)
            {
                case BeastAssistedKillObjective:
                    return _capstoneProof.HasOwnedBeastHit(player, creature);
                case CapstoneProofKillObjective capstone:
                    return _capstoneProof.HasProof(player, creature, capstone.ProofKey);
                default:
                    if (objective.GetType() == typeof(KillTargetObjective))
                        return true;
                    throw NoCase(objective);
            }
        }

        /// <summary>
        /// When producer rules apply, checks whether an item may be turned in for this objective.
        /// </summary>
        /// <returns>
        /// <see cref="string.Empty"/> if the item passes; otherwise a message to show the player.
        /// </returns>
        public string GetCollectTurnInRejectionMessage(CollectItemObjective objective, uint player, uint item)
        {
            switch (objective.ProducerRequirement)
            {
                case CollectItemProducerRequirementType.None:
                    return string.Empty;

                case CollectItemProducerRequirementType.PlayerProduced:
                    if (!_item.IsPlayerProducedItem(item))
                    {
                        return "This quest only accepts crafted items (not plain vendor purchases).";
                    }
                    return string.Empty;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(objective.ProducerRequirement),
                        objective.ProducerRequirement,
                        "Update GetCollectTurnInRejectionMessage when adding CollectItemProducerRequirementType values.");
            }
        }

        private static ArgumentOutOfRangeException NoCase(IQuestObjective objective) =>
            new(nameof(objective), objective?.GetType().Name, "No case handles this quest objective.");

        private void InitializeCollectItem(CollectItemObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(questId) ? dbPlayer.Quests[questId] : new PlayerQuest();

            quest.ItemProgresses[objective.Resref] = objective.Quantity;
            dbPlayer.Quests[questId] = quest;
            _db.Set(dbPlayer);
        }

        private void AdvanceCollectItem(CollectItemObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(questId) ? dbPlayer.Quests[questId] : null;

            if (quest == null) return;
            if (!quest.ItemProgresses.ContainsKey(objective.Resref)) return;
            if (quest.ItemProgresses[objective.Resref] <= 0) return;

            quest.ItemProgresses[objective.Resref]--;
            _db.Set(dbPlayer);

            var questDetail = _quest.GetQuestById(questId);
            var itemName = _cache.GetItemNameByResref(objective.Resref);

            var statusMessage = $"[{questDetail.Name}] {itemName} remaining: {quest.ItemProgresses[objective.Resref]}";

            if (quest.ItemProgresses[objective.Resref] <= 0)
            {
                statusMessage += $" {ColorToken.Green("{COMPLETE}")}";
            }

            SendMessageToPC(player, statusMessage);
        }

        private bool IsCollectItemComplete(CollectItemObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(questId) ? dbPlayer.Quests[questId] : null;

            if (quest == null) return false;

            return quest.ItemProgresses.TryGetValue(objective.Resref, out var remaining) && remaining <= 0;
        }

        private string GetCollectItemStateText(CollectItemObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            if (!dbPlayer.Quests.ContainsKey(questId))
                return "N/A";
            if (!dbPlayer.Quests[questId].ItemProgresses.ContainsKey(objective.Resref))
                return "N/A";

            var numberRemaining = dbPlayer.Quests[questId].ItemProgresses[objective.Resref];
            var itemName = _cache.GetItemNameByResref(objective.Resref);
            return $"{objective.Quantity - numberRemaining} / {objective.Quantity} {itemName}";
        }

        private void InitializeKillTarget(KillTargetObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(questId) ? dbPlayer.Quests[questId] : new PlayerQuest();

            quest.KillProgresses[objective.Group] = objective.Amount;
            dbPlayer.Quests[questId] = quest;
            _db.Set(dbPlayer);
        }

        private void AdvanceKillTarget(KillTargetObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(questId) ? dbPlayer.Quests[questId] : null;

            if (quest == null) return;
            if (!quest.KillProgresses.ContainsKey(objective.Group)) return;
            if (quest.KillProgresses[objective.Group] <= 0) return;

            quest.KillProgresses[objective.Group]--;
            _db.Set(dbPlayer);

            var npcGroup = _npcGroup.GetNPCGroup(objective.Group);
            var questDetail = _quest.GetQuestById(questId);

            var statusMessage = $"[{questDetail.Name}] {npcGroup.Name} remaining: {quest.KillProgresses[objective.Group]}";

            if (quest.KillProgresses[objective.Group] <= 0)
            {
                statusMessage += $" {ColorToken.Green("{COMPLETE}")}";
            }

            SendMessageToPC(player, statusMessage);
        }

        private bool IsKillTargetComplete(KillTargetObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var quest = dbPlayer.Quests.ContainsKey(questId) ? dbPlayer.Quests[questId] : null;

            if (quest == null) return false;

            return quest.KillProgresses.TryGetValue(objective.Group, out var remaining) && remaining <= 0;
        }

        private string GetKillTargetStateText(KillTargetObjective objective, uint player, string questId)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            if (!dbPlayer.Quests.ContainsKey(questId))
                return "N/A";

            var npcGroup = _npcGroup.GetNPCGroup(objective.Group);
            var numberRemaining = dbPlayer.Quests[questId].KillProgresses[objective.Group];

            return $"{objective.Amount - numberRemaining} / {objective.Amount} {npcGroup.Name}";
        }

        private void InitializeCombat(CombatObjective objective, uint player, string questId)
        {
            var record = _db.Get<Player>(GetObjectUUID(player));
            if (!record.Quests.TryGetValue(questId, out var progress))
                record.Quests[questId] = progress = new PlayerQuest();
            objective.Initialize(progress);
            _db.Set(record);
        }

        private void AdvanceCombat(CombatObjective objective, uint player, string questId)
        {
            var record = _db.Get<Player>(GetObjectUUID(player));
            if (!record.Quests.TryGetValue(questId, out var progress) || !objective.TryAdvance(progress))
                return;
            _db.Set(record);
            SendMessageToPC(player, $"[{_quest.GetQuestById(questId).Name}] {objective.Description}: {objective.Amount - progress.CombatProgresses[objective.Key]} / {objective.Amount}");
        }

        private bool IsCombatComplete(CombatObjective objective, uint player, string questId)
        {
            var record = _db.Get<Player>(GetObjectUUID(player));
            return record.Quests.TryGetValue(questId, out var progress) && objective.IsComplete(progress);
        }

        private string GetCombatStateText(CombatObjective objective, uint player, string questId)
        {
            var record = _db.Get<Player>(GetObjectUUID(player));
            return record.Quests.TryGetValue(questId, out var progress) && progress.CombatProgresses.TryGetValue(objective.Key, out var remaining)
                ? $"{objective.Amount - remaining} / {objective.Amount} {objective.Description}"
                : "N/A";
        }

        private bool IsTwinPistolTrialComplete(TwinPistolTrialObjective objective, uint player) =>
            _keyItem.HasKeyItem(player, objective.Proof);

        private string GetTwinPistolTrialStateText(TwinPistolTrialObjective objective, uint player, string questId) =>
            IsTwinPistolTrialComplete(objective, player) ? $"{objective.Description} {{COMPLETE}}" : objective.Description;
    }
}
