using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// The skill XP a crafting guild hand-in gives (<see cref="Domain.Economy.GuildTaskXpService"/>): a share of the XP chart's pay for the task's level against
    /// the player's rank in the guild's skill, for every item handed in. It goes through the same XP path as crafting, so Social and food bonuses apply.
    /// The XP is recorded as waiting craft XP (<see cref="Entity.Player.PendingCraftXp"/>) in the save that completes the task, then given from there,
    /// so a stop between the hand-in and the award cannot lose it (<see cref="IQuestRewardService"/>).
    /// </summary>
    public class GuildTaskXpReward : IQuestRewardSavedWithCompletion
    {
        public bool IsSelectable => false;
        public string MenuName => "Skill XP";
        public GuildType Guild { get; }
        public string Resref { get; }
        public int Quantity { get; }
        public bool PlayerProduced { get; }

        public GuildTaskXpReward(GuildType guild, string resref, int quantity, bool playerProduced)
        {
            Guild = guild;
            Resref = resref;
            Quantity = quantity;
            PlayerProduced = playerProduced;
        }
    }
}
