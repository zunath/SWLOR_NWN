using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Quests
{
    public delegate void AcceptQuestDelegate(uint player, uint questSourceObject);

    public delegate void AbandonQuestDelegate(uint player);
    public delegate void AdvanceQuestDelegate(uint player, uint questSourceObject, int questState);
    public delegate void CompleteQuestDelegate(uint player, uint questSourceObject);

    /// <summary>
    /// A quest's values: its states, prerequisites, rewards and the actions its definition runs. What a quest does for a player (accept,
    /// advance, complete, abandon and the journal) is <see cref="QuestLifecycleService"/>'s, which takes the quest first.
    /// </summary>
    public class QuestDetail
    {
        public string QuestId { get; set; }
        public string Name { get; set; }
        public bool IsRepeatable { get; set; }
        public GuildType GuildType { get; set; } = GuildType.Invalid;
        public int GuildRank { get; set; } = -1;
        public bool AllowRewardSelection { get; set; }

        /// <summary>
        /// Whether completing this quest counts toward quest-completion achievements.
        /// Player-authored content (e.g. quest contracts) should not.
        /// </summary>
        public bool CountsTowardAchievements { get; set; } = true;

        /// <summary>
        /// When set, invoked with the player and the item just before a turned-in collect-item objective item
        /// is consumed/destroyed. Null for all static quests. Used by systems (such as quest contracts) which
        /// need to reroute turned-in items instead of letting them be destroyed outright.
        /// </summary>
        public Action<uint, uint> CollectedItemHandler { get; set; }

        public List<IQuestReward> Rewards { get; } = new List<IQuestReward>();
        public List<IQuestPrerequisite> Prerequisites { get; } = new List<IQuestPrerequisite>();
        public List<KeyItemType> KeyItemsRemovedOnAbandon { get; } = new();
        public List<KeyItemType> KeyItemsRemovedOnComplete { get; } = new();

        public Dictionary<int, QuestStateDetail> States { get; } = new Dictionary<int, QuestStateDetail>();
        public List<AcceptQuestDelegate> OnAcceptActions { get; } = new List<AcceptQuestDelegate>();
        public List<AbandonQuestDelegate> OnAbandonActions { get; } = new List<AbandonQuestDelegate>();
        public List<AdvanceQuestDelegate> OnAdvanceActions { get; } = new List<AdvanceQuestDelegate>();
        public List<CompleteQuestDelegate> OnCompleteActions { get; } = new List<CompleteQuestDelegate>();

        /// <summary>
        /// Adds a quest state to this quest.
        /// </summary>
        /// <returns>The newly created quest state.</returns>
        protected QuestStateDetail AddState()
        {
            int index = States.Count;
            States[index] = new QuestStateDetail();
            return States[index];
        }

        /// <summary>
        /// Retrieves a state by its index.
        /// </summary>
        /// <param name="state">The index of the state.</param>
        /// <returns>The quest state at a specified index</returns>
        public QuestStateDetail GetState(int state)
        {
            return States[state];
        }

        /// <summary>
        /// Retrieves the list of quest states ordered by their sequence.
        /// </summary>
        /// <returns>A list of quest states ordered by their sequence</returns>
        public Dictionary<int, QuestStateDetail> GetStates()
        {
            return States.OrderBy(o => o.Key).ToDictionary(x => x.Key, y => y.Value);
        }

        /// <summary>
        /// Returns the rewards given for completing this quest.
        /// </summary>
        /// <returns></returns>
        public IEnumerable<IQuestReward> GetRewards()
        {
            return Rewards;
        }
    }
}
