namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// A contract may only be accepted while it is still published with completions remaining, and only by a player who isn't the author
    /// (including alts on the author's account); <see cref="IQuestPrerequisiteService"/> checks it.
    /// </summary>
    public class QuestContractPrerequisite : IQuestPrerequisite
    {
        public string ContractId { get; }

        public QuestContractPrerequisite(string contractId)
        {
            ContractId = contractId;
        }
    }
}
