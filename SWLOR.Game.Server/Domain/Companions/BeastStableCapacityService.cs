using System;
using System.Linq;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using Player = SWLOR.Game.Server.Entity.Player;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// How many beasts a player may own: one, plus one per Stabling perk level, plus one per completed part of
    /// Dorra Vesk's stablemaster quest line. The quest bonus is read from completed quest records, so it needs no
    /// stored field of its own. Static callers reach the container's instance of <see cref="IBeastStableCapacityService"/>
    /// through <c>GameServices.BeastStableCapacity</c>; the pure members stay static on this class.
    /// </summary>
    public class BeastStableCapacityService : IBeastStableCapacityService
    {
        public const int BaseCapacity = 1;

        private readonly IDBService _db;
        private readonly IPerkService _perk;

        public BeastStableCapacityService(
            IDBService db,
            IPerkService perk)
        {
            _db = db;
            _perk = perk;
        }

        /// <summary>The number of beasts this player may own, counting the active beast.</summary>
        public int GetCapacity(uint player)
        {
            var dbPlayer = _db.Get<Player>(GetObjectUUID(player));
            return Calculate(_perk.GetPerkLevel(player, PerkType.Stabling), CountCompletedStableQuests(dbPlayer));
        }

        public static int Calculate(int stablingPerkLevel, int completedStableQuests)
        {
            return BaseCapacity +
                   Math.Max(0, stablingPerkLevel) +
                   Math.Clamp(completedStableQuests, 0, BeastStableQuestIds.StableSlotQuestIds.Count);
        }

        /// <summary>How many parts of the stablemaster quest line this player has completed.</summary>
        public static int CountCompletedStableQuests(Player dbPlayer)
        {
            if (dbPlayer?.Quests == null)
                return 0;

            return BeastStableQuestIds.StableSlotQuestIds.Count(questId =>
                dbPlayer.Quests.TryGetValue(questId, out var quest) && quest.TimesCompleted > 0);
        }

        /// <summary>Whether this quest's completion changes stable capacity.</summary>
        public static bool IsStableSlotQuest(string questId) =>
            BeastStableQuestIds.StableSlotQuestIds.Contains(questId);
    }
}
