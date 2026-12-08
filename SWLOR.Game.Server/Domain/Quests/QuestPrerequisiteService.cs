using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Entity;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// Whether a player meets a quest prerequisite (a part of the quest service, Readmes/MaintainabilityRefactorStaticHelpers.md,
    /// P5-12i1): the bodies that were the members of the prerequisite types, moved here unchanged. The prerequisite's own fields are read as
    /// <c>prerequisite.</c> and the services it reached through the lookup are this class's fields. A prerequisite type with no case throws
    /// at the first check.
    /// </summary>
    public class QuestPrerequisiteService : IQuestPrerequisiteService
    {
        private readonly IDBService _db;
        private readonly IKeyItemService _keyItem;

        public QuestPrerequisiteService(IDBService db, IKeyItemService keyItem)
        {
            _db = db;
            _keyItem = keyItem;
        }

        public bool MeetsPrerequisite(IQuestPrerequisite prerequisite, uint player)
        {
            switch (prerequisite)
            {
                case RequiredQuestPrerequisite quest:
                    return MeetsRequiredQuest(quest, player);
                case RequiredKeyItemPrerequisite keyItem:
                    return MeetsRequiredKeyItem(keyItem, player);
                case RequiredSkillRankPrerequisite skillRank:
                    return MeetsRequiredSkillRank(skillRank, player);
                case RequiredFactionStandingPrerequisite factionStanding:
                    return MeetsRequiredFactionStanding(factionStanding, player);
                case QuestContractPrerequisite contract:
                    return MeetsQuestContract(contract, player);
                case EshanDailySupplyPrerequisite eshan:
                    return MeetsEshanDailySupply(eshan, player);
                default:
                    throw new ArgumentOutOfRangeException(nameof(prerequisite), prerequisite?.GetType().Name, "No case handles this quest prerequisite.");
            }
        }

        private bool MeetsRequiredQuest(RequiredQuestPrerequisite prerequisite, uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var timesCompleted = dbPlayer.Quests.ContainsKey(prerequisite.QuestId) ? dbPlayer.Quests[prerequisite.QuestId].TimesCompleted : 0;
            return timesCompleted > 0;
        }

        private bool MeetsRequiredKeyItem(RequiredKeyItemPrerequisite prerequisite, uint player)
        {
            return _keyItem.HasKeyItem(player, prerequisite.KeyItemType);
        }

        private bool MeetsRequiredSkillRank(RequiredSkillRankPrerequisite prerequisite, uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);

            if (!dbPlayer.Skills.ContainsKey(prerequisite.SkillType))
                return false;

            return dbPlayer.Skills[prerequisite.SkillType].Rank >= prerequisite.RequiredRank;
        }

        private bool MeetsRequiredFactionStanding(RequiredFactionStandingPrerequisite prerequisite, uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var standing = dbPlayer.Factions.ContainsKey(prerequisite.FactionType) ? dbPlayer.Factions[prerequisite.FactionType].Standing : 0;

            return standing >= prerequisite.RequiredAmount;
        }

        /// <summary>
        /// A contract may only be accepted while it is still published with completions remaining,
        /// and only by a player who isn't the author (including alts on the author's account).
        /// </summary>
        private bool MeetsQuestContract(QuestContractPrerequisite prerequisite, uint player)
        {
            var contract = _db.Get<QuestContract>(prerequisite.ContractId);
            if (contract == null)
                return false;

            if (contract.Status != QuestContractStatus.Published)
                return false;

            if (contract.CompletionsRemaining <= 0)
                return false;

            var playerId = GetObjectUUID(player);
            if (playerId == contract.AuthorPlayerId)
                return false;

            var cdKey = GetPCPublicCDKey(player);
            if (!string.IsNullOrWhiteSpace(contract.AuthorCDKey) && cdKey == contract.AuthorCDKey)
                return false;

            return true;
        }

        private bool MeetsEshanDailySupply(EshanDailySupplyPrerequisite prerequisite, uint player)
        {
            var dbPlayer = _db.Get<Player>(GetObjectUUID(player));
            dbPlayer.Quests.TryGetValue(prerequisite.QuestId, out var quest);
            return EshanDailySupplyPrerequisite.IsEligible(quest, DateTime.UtcNow);
        }
    }
}
