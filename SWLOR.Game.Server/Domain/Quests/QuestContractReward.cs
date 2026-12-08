namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// The reward of a player-authored contract: <see cref="IQuestRewardService"/> records the winner of a single-completion contract,
    /// settles its escrow into a recoverable delivery, and attempts collection.
    /// </summary>
    public class QuestContractReward : IQuestReward
    {
        public string ContractId { get; }

        public QuestContractReward(string contractId)
        {
            ContractId = contractId;
        }

        public bool IsSelectable => false;
        public string MenuName => "Contract Reward";
    }
}
