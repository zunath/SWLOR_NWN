namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// A quest reward that records what it owes on the player record in the same save that completes the quest, so a server stop between
    /// the completion and the award cannot lose it. <see cref="IQuestRewardService.SaveWithCompletion"/> records it, and
    /// <see cref="IQuestRewardService.GiveReward"/> then gives what was recorded.
    /// </summary>
    public interface IQuestRewardSavedWithCompletion : IQuestReward
    {
    }
}
