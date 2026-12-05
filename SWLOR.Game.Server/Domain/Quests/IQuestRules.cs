namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the quest registry and the quest encounters ask of the rule checkers while a player is progressing a quest. They cannot take the
    /// checker through their constructors (it reads the registry for the quest names), so it registers itself with both from a boot handler
    /// (supply rule 3, Readmes/MaintainabilityRefactorStaticHelpers.md, "Cycles"). Each member answers for the rule types of
    /// <see cref="IQuestObjective"/>; a reload builds new instances, so the handler runs again.
    /// </summary>
    public interface IQuestRules
    {
        /// <summary>Whether the objective is done for the player on the quest.</summary>
        bool IsComplete(IQuestObjective objective, uint player, string questId);

        /// <summary>Counts one step of the objective for the player and tells them how many remain.</summary>
        void Advance(IQuestObjective objective, uint player, string questId);

        /// <summary>Whether the kill of <paramref name="creature"/> counts toward the kill objective for the player.</summary>
        bool CountsKill(KillTargetObjective objective, uint player, uint creature);

        /// <summary>
        /// When producer rules apply, checks whether an item may be turned in for the collect objective. Returns <see cref="string.Empty"/>
        /// if the item passes; otherwise a message to show the player.
        /// </summary>
        string GetCollectTurnInRejectionMessage(CollectItemObjective objective, uint player, uint item);
    }
}
