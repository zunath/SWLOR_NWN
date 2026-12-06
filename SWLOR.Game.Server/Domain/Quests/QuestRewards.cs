using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What a quest gives when it is completed. The types keep only their values; what a reward does when it is given and the text it shows
    /// in the 'Select a Reward' menu are <see cref="IQuestRewardService"/>, which has a case for each concrete type.
    /// </summary>
    public interface IQuestReward
    {
        /// <summary>
        /// If true, this reward will become available for the player to select.
        /// If false, this reward will be given regardless if other rewards are selectable.
        /// Note that if the quest doesn't allow reward selection, this is given to them every time no matter what.
        /// </summary>
        bool IsSelectable { get; }
    }

    public class GoldReward : IQuestReward
    {
        public int Amount { get; }
        public bool IsSelectable { get; }
        public string MenuName => Amount + " Credits";
        public bool IsGuildQuest { get; }

        public GoldReward(int amount, bool isSelectable, bool isGuildQuest)
        {
            Amount = amount;
            IsSelectable = isSelectable;
            IsGuildQuest = isGuildQuest;
        }
    }

    public class XPReward : IQuestReward
    {
        public int Amount { get; }
        public bool IsSelectable { get; }
        public string MenuName => Amount + " XP";

        public XPReward(int amount, bool isSelectable)
        {
            Amount = amount;
            IsSelectable = isSelectable;
        }
    }


    public class ItemReward : IQuestReward
    {
        public bool IsSelectable { get; }
        public string Resref { get; }
        public int Quantity { get; }

        public ItemReward(string resref, int quantity, bool isSelectable)
        {
            Resref = resref;
            Quantity = quantity;
            IsSelectable = isSelectable;
        }
    }

    public class KeyItemReward : IQuestReward
    {
        public bool IsSelectable { get; }

        public KeyItemType KeyItemType { get; }

        public KeyItemReward(KeyItemType keyItemType, bool isSelectable)
        {
            KeyItemType = keyItemType;
            IsSelectable = isSelectable;
        }
    }

    public class GPReward: IQuestReward
    {
        public bool IsSelectable { get; }
        public GuildType Guild { get; }
        public int Amount { get; }

        public GPReward(GuildType guild, int amount, bool isSelectable)
        {
            IsSelectable = isSelectable;
            Guild = guild;
            Amount = amount;
        }
    }

    public class FactionStandingReward : IQuestReward
    {
        public bool IsSelectable { get; }
        public FactionType Faction { get; }
        public int Amount { get; }

        public FactionStandingReward(FactionType faction, int amount, bool isSelectable)
        {
            IsSelectable = isSelectable;
            Faction = faction;
            Amount = amount;
        }
    }
    public class FactionPointsReward : IQuestReward
    {
        public bool IsSelectable { get; }
        public FactionType Faction { get; }
        public int Amount { get; }

        public FactionPointsReward(FactionType faction, int amount, bool isSelectable)
        {
            IsSelectable = isSelectable;
            Faction = faction;
            Amount = Math.Abs(amount);
        }
    }
}
