namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the quest objectives do (a part of the quest service): the bodies that were the members of the objective types, moved here
    /// with the objective as the first parameter. The types keep only their values (<see cref="IQuestObjective"/>). Static callers reach
    /// the container's instance through <c>GameServices.QuestObjective</c>.
    /// </summary>
    public interface IQuestObjectiveService : IQuestRules
    {
        /// <summary>Starts the objective's counter for the player when the quest or the quest state begins.</summary>
        void Initialize(IQuestObjective objective, uint player, string questId);

        /// <summary>The objective's progress as the quest log shows it, or "N/A" when the player has no record of it.</summary>
        string GetCurrentStateText(IQuestObjective objective, uint player, string questId);
    }
}
