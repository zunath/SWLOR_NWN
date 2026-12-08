namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the quest registry and the quest encounters ask of the quest lifecycle while a player takes and progresses a quest. They cannot
    /// take the lifecycle through their constructors (it reads the registry and refreshes the encounters), so it registers itself with both
    /// from a boot handler (supply rule 3, Readmes/MaintainabilityRefactorStaticHelpers.md, "Cycles"). A reload builds new instances, so the
    /// handler runs again.
    /// </summary>
    public interface IQuestLifecycleSteps
    {
        /// <summary>
        /// Returns true if player can accept the quest. Returns false otherwise.
        /// </summary>
        /// <param name="detail">The quest to check</param>
        /// <param name="player">The player to check</param>
        /// <param name="sendFeedback">Whether the player is told why they cannot accept it</param>
        /// <returns>true if player can accept, false otherwise</returns>
        bool CanAccept(QuestDetail detail, uint player, bool sendFeedback = true);

        /// <summary>
        /// Abandons a quest.
        /// </summary>
        /// <param name="detail">The quest being abandoned.</param>
        /// <param name="player">The player abandoning a quest.</param>
        void Abandon(QuestDetail detail, uint player);

        /// <summary>
        /// Accepts a quest using the configured settings.
        /// </summary>
        /// <param name="detail">The quest being accepted.</param>
        /// <param name="player">The player accepting the quest.</param>
        /// <param name="questSource">The source of the quest giver</param>
        bool Accept(QuestDetail detail, uint player, uint questSource);

        /// <summary>
        /// Advances the player to the next quest state, or completes the quest when the player is on its last state.
        /// </summary>
        /// <param name="detail">The quest being advanced.</param>
        /// <param name="player">The player advancing to the next quest state</param>
        /// <param name="questSource">The source of quest advancement</param>
        bool Advance(QuestDetail detail, uint player, uint questSource);

        /// <summary>
        /// Marks the quest as completed for a player without granting rewards, running completion
        /// actions, or requiring objectives to be met. Used by DM tooling to open quest-gated
        /// content such as capstone perk unlocks.
        /// </summary>
        /// <param name="detail">The quest being marked complete.</param>
        /// <param name="player">The player whose quest record is marked complete.</param>
        void ForceComplete(QuestDetail detail, uint player);
    }
}
