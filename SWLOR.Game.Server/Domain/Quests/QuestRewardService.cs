using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the quest rewards do (a part of the quest service, Readmes/MaintainabilityRefactorStaticHelpers.md, P5-12i1): the bodies that
    /// were the members of the reward types, moved here unchanged, and the menu text of the types whose text reads a service (the others keep
    /// their <c>MenuName</c>, which the menu reads through here). The reward's own fields are read as <c>reward.</c> and the services it
    /// reached through the lookup are this class's fields. The guild rewards reach the Economy domain through the giver its guild service
    /// registers. A reward type with no case throws at the first use.
    /// </summary>
    public class QuestRewardService : IQuestRewardService
    {
        private readonly IDBService _db;
        private readonly ICacheService _cache;
        private readonly IKeyItemService _keyItem;
        private readonly IQuestService _quest;
        private readonly IFactionService _faction;
        private readonly ICraftSessionsService _craftSessions;
        private readonly IQuestContractBoardService _questContractBoard;
        private readonly IGuiService _gui;

        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<IQuestRewardGiver> _givers = new();

        public QuestRewardService(
            IDBService db,
            ICacheService cache,
            IKeyItemService keyItem,
            IQuestService quest,
            IFactionService faction,
            ICraftSessionsService craftSessions,
            IQuestContractBoardService questContractBoard,
            IGuiService gui)
        {
            _db = db;
            _cache = cache;
            _keyItem = keyItem;
            _quest = quest;
            _faction = faction;
            _craftSessions = craftSessions;
            _questContractBoard = questContractBoard;
            _gui = gui;
        }

        public void RegisterRewardGiver(IQuestRewardGiver giver)
        {
            if (!_givers.Contains(giver))
                _givers.Add(giver);
        }

        private IQuestRewardGiver RequireGiver()
        {
            if (_givers.Count == 0)
                throw new InvalidOperationException("No guild reward giver is registered; its boot handler has not run.");

            return _givers[0];
        }

        public void GiveReward(IQuestReward reward, uint player)
        {
            switch (reward)
            {
                case GoldReward gold:
                    GiveGold(gold, player);
                    break;
                case XPReward xp:
                    GiveXP(xp, player);
                    break;
                case ItemReward item:
                    GiveItem(item, player);
                    break;
                case KeyItemReward keyItem:
                    GiveKeyItem(keyItem, player);
                    break;
                case GPReward gp:
                    GiveGP(gp, player);
                    break;
                case FactionStandingReward standing:
                    GiveFactionStanding(standing, player);
                    break;
                case FactionPointsReward points:
                    GiveFactionPoints(points, player);
                    break;
                case GuildTaskXpReward guildTaskXp:
                    GiveGuildTaskXp(guildTaskXp, player);
                    break;
                case QuestContractReward contract:
                    GiveContract(contract, player);
                    break;
                default:
                    throw NoCase(reward);
            }
        }

        public string GetMenuName(IQuestReward reward)
        {
            switch (reward)
            {
                case GoldReward gold:
                    return gold.MenuName;
                case XPReward xp:
                    return xp.MenuName;
                case ItemReward item:
                    return GetItemMenuName(item);
                case KeyItemReward keyItem:
                    return GetKeyItemMenuName(keyItem);
                case GPReward gp:
                    return GetGPMenuName(gp);
                case FactionStandingReward standing:
                    return GetFactionStandingMenuName(standing);
                case FactionPointsReward points:
                    return GetFactionPointsMenuName(points);
                case GuildTaskXpReward guildTaskXp:
                    return guildTaskXp.MenuName;
                case QuestContractReward contract:
                    return contract.MenuName;
                default:
                    throw NoCase(reward);
            }
        }

        /// <summary>The XP the player would get now, or 0 when the guild gives none or the task's level is unknown.</summary>
        public int PreviewGuildTaskXp(GuildTaskXpReward reward, uint player) =>
            RequireGiver().CalculateGuildTaskXp(player, reward.Guild, reward.Resref, reward.Quantity, reward.PlayerProduced);

        public void SaveWithCompletion(IQuestRewardSavedWithCompletion reward, uint player, Player dbPlayer)
        {
            switch (reward)
            {
                case GuildTaskXpReward guildTaskXp:
                    SaveGuildTaskXpWithCompletion(guildTaskXp, player, dbPlayer);
                    break;
                default:
                    throw NoCase(reward);
            }
        }

        private static ArgumentOutOfRangeException NoCase(IQuestReward reward) =>
            new(nameof(reward), reward?.GetType().Name, "No case handles this quest reward.");

        private void GiveGold(GoldReward reward, uint player)
        {
            var amount = _quest.CalculateQuestGoldReward(player, reward.IsGuildQuest, reward.Amount);
            GiveGoldToCreature(player, amount);
        }

        private void GiveXP(XPReward reward, uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            dbPlayer.UnallocatedXP += reward.Amount;

            _db.Set(dbPlayer);
            SendMessageToPC(player, $"You earned {reward.Amount} XP!");
        }

        private void GiveItem(ItemReward reward, uint player)
        {
            CreateItemOnObject(reward.Resref, player, reward.Quantity);
        }

        private string GetItemMenuName(ItemReward reward)
        {
            var itemName = _cache.GetItemNameByResref(reward.Resref);

            if (reward.Quantity > 1)
                return reward.Quantity + "x " + itemName;
            else
                return itemName;
        }

        private void GiveKeyItem(KeyItemReward reward, uint player)
        {
            _keyItem.GiveKeyItem(player, reward.KeyItemType);
        }

        private string GetKeyItemMenuName(KeyItemReward reward)
        {
            var detail = _keyItem.GetKeyItem(reward.KeyItemType);
            return detail.Name;
        }

        private void GiveGP(GPReward reward, uint player)
        {
            var points = RequireGiver().CalculateGPReward(player, reward.Guild, reward.Amount);
            RequireGiver().GiveGuildPoints(player, reward.Guild, points);
        }

        private string GetGPMenuName(GPReward reward)
        {
            var guildDetail = RequireGiver().GetGuild(reward.Guild);
            return reward.Amount + " " + guildDetail.Name + " GP";
        }

        private void GiveFactionStanding(FactionStandingReward reward, uint player)
        {
            _faction.AdjustPlayerFactionStanding(player, reward.Faction, reward.Amount);
        }

        private string GetFactionStandingMenuName(FactionStandingReward reward)
        {
            var factionDetail = _faction.GetFactionDetail(reward.Faction);
            return $"{factionDetail.Name} standing";
        }

        private void GiveFactionPoints(FactionPointsReward reward, uint player)
        {
            _faction.AdjustPlayerFactionPoints(player, reward.Faction, reward.Amount);
        }

        private string GetFactionPointsMenuName(FactionPointsReward reward)
        {
            var factionDetail = _faction.GetFactionDetail(reward.Faction);
            return $"{factionDetail.Name} points";
        }

        /// <summary>Gives the XP <see cref="SaveGuildTaskXpWithCompletion"/> recorded, once, through the craft XP path.</summary>
        private void GiveGuildTaskXp(GuildTaskXpReward reward, uint player) => _craftSessions.GrantPendingXp(player);

        private void SaveGuildTaskXpWithCompletion(GuildTaskXpReward reward, uint player, Player dbPlayer)
        {
            var xp = PreviewGuildTaskXp(reward, player);
            if (xp <= 0)
                return;

            var skill = RequireGiver().GetGuildTaskXpSkill(reward.Guild);
            dbPlayer.PendingCraftXp ??= new Dictionary<SkillType, int>();
            dbPlayer.PendingCraftXp[skill] = dbPlayer.PendingCraftXp.GetValueOrDefault(skill) + xp;
        }

        /// <summary>
        /// Records the winner of a single-completion contract, settles its escrow into a recoverable
        /// delivery, and attempts collection. Failed item transfers remain available at the board.
        /// </summary>
        private void GiveContract(QuestContractReward reward, uint player)
        {
            var contract = _db.Get<QuestContract>(reward.ContractId);
            if (contract == null)
                return;

            // Escrow may only be paid out while the contract is published with stock remaining. This is
            // unreachable through the normal flow but prevents credits from being created out of thin air
            // if a new completion path is ever added.
            if (contract.Status != QuestContractStatus.Published || contract.CompletionsRemaining <= 0)
            {
                Log.Write(LogGroup.QuestContract, $"{GetName(player)} [{GetObjectUUID(player)}] completed contract '{contract.Id}' ('{contract.Title}') but it has no escrow remaining (status: {contract.Status}, completions: {contract.CompletionsRemaining}). No reward was paid.");
                SendMessageToPC(player, $"The contract '{contract.Title}' is no longer active. No reward could be paid.");
                return;
            }

            _questContractBoard.CompleteContract(contract, GetObjectUUID(player));
            _questContractBoard.ClaimDeliveries(player);

            // Refresh the completing player's contract board (if open) so the fulfilled contract
            // disappears from the Browse list immediately.
            _gui.PublishRefreshEvent(player, new QuestContractPublishedRefreshEvent());

            SendMessageToPC(player, $"Your reward for '{contract.Title}' is ready. Any items or credits you could not receive remain claimable at any Contract Board.");
            Log.Write(LogGroup.QuestContract, $"{GetName(player)} [{GetObjectUUID(player)}] completed contract '{contract.Id}' ('{contract.Title}'); {contract.RewardCredits} credits and its reward items were assigned to their delivery.");
        }
    }
}
