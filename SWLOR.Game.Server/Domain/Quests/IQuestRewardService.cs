using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the quest rewards do (a part of the quest service): the bodies that were the members of the reward types, moved here with the
    /// reward as the first parameter. The types keep only their values (<see cref="IQuestReward"/>). The guild rewards reach the Economy
    /// domain through the <see cref="IQuestRewardGiver"/> the guild service registers. Static callers reach the container's instance
    /// through <c>GameServices.QuestReward</c>.
    /// </summary>
    public interface IQuestRewardService
    {
        /// <summary>
        /// Gives the reward to the player. Throws <see cref="System.ArgumentOutOfRangeException"/> for a reward type no case handles.
        /// </summary>
        void GiveReward(IQuestReward reward, uint player);

        /// <summary>
        /// The name of the reward as it shows in the 'Select a Reward' menu (used only when the quest allows reward selection): the type's own
        /// <c>MenuName</c> where it reads no service, otherwise the text the type built from a service.
        /// </summary>
        string GetMenuName(IQuestReward reward);

        /// <summary>The XP the player would get now for a guild task's hand-in, or 0 when the guild gives none or the task's level is unknown.</summary>
        int PreviewGuildTaskXp(GuildTaskXpReward reward, uint player);

        /// <summary>Records what the reward owes on <paramref name="dbPlayer"/>; the caller saves it with the completion.</summary>
        void SaveWithCompletion(IQuestRewardSavedWithCompletion reward, uint player, Player dbPlayer);

        /// <summary>Gives the guild rewards the Economy domain's guild service answers for; it registers itself from a boot handler.</summary>
        void RegisterRewardGiver(IQuestRewardGiver giver);
    }
}
