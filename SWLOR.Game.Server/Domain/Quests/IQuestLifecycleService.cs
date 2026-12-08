namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What a quest does for a player (a part of the quest service): accept, advance, complete, abandon and the journal entries, the bodies
    /// that were the members of <see cref="QuestDetail"/>, moved here with the quest as the first parameter. The quest keeps only its values.
    /// The quest registry and the quest encounters reach it through <see cref="IQuestLifecycleSteps"/>; static callers reach the container's
    /// instance through <c>GameServices.QuestLifecycle</c>.
    /// </summary>
    public interface IQuestLifecycleService : IQuestLifecycleSteps
    {
        /// <summary>
        /// Returns true if player can complete the quest. Returns false otherwise.
        /// </summary>
        /// <param name="detail">The quest to check</param>
        /// <param name="player">The player to check</param>
        /// <returns>true if player can complete, false otherwise</returns>
        bool CanComplete(QuestDetail detail, uint player);

        /// <summary>
        /// Gives all rewards for the quest to the player.
        /// </summary>
        /// <param name="detail">The quest whose rewards are given.</param>
        /// <param name="player">The player receiving the rewards.</param>
        void GiveRewards(QuestDetail detail, uint player);

        /// <summary>
        /// Completes a quest for a player. If a reward is selected, that reward will be given to the player.
        /// Otherwise, all rewards configured for the quest will be given to the player.
        /// </summary>
        /// <param name="detail">The quest being completed.</param>
        /// <param name="player">The player completing the quest.</param>
        /// <param name="questSource">The source of the quest completion</param>
        /// <param name="selectedReward">The reward selected by the player</param>
        void Complete(QuestDetail detail, uint player, uint questSource, IQuestReward selectedReward);
    }
}
