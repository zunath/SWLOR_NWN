namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// The names of the conversation menus the quest logic starts. Each equals the type name of the dialog that
    /// defines the menu, so the logic starts it without naming the content type.
    /// </summary>
    public static class QuestMenuNames
    {
        /// <summary>The menu where a player picks one of a quest's reward items (<c>QuestRewardSelectionDialog</c>).</summary>
        public const string QuestRewardSelection = "QuestRewardSelectionDialog";
    }
}
