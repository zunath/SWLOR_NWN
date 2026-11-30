using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The ids of Dorra Vesk's two stablemaster quests and the list of quests whose completion adds one stable slot,
    /// which <see cref="BeastStableCapacity"/> counts. The quest definition builds the quests under these ids.
    /// </summary>
    public static class BeastStableQuestIds
    {
        public const string StableTrialOneQuestId = "stablemaster_trial_1";
        public const string StableTrialTwoQuestId = "stablemaster_trial_2";

        /// <summary>
        /// Every quest whose completion adds one stable slot. Each read builds the list, because a class of a converted
        /// domain holds no static state.
        /// </summary>
        public static IReadOnlyList<string> StableSlotQuestIds => new[]
        {
            StableTrialOneQuestId,
            StableTrialTwoQuestId,
        };
    }
}
