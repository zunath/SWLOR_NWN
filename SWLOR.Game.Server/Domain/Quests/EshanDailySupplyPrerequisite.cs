using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Quests
{
    public class EshanDailySupplyPrerequisite : IQuestPrerequisite
    {
        public string QuestId { get; }
        public static TimeSpan RepeatDelay { get; } = TimeSpan.FromHours(24);

        public EshanDailySupplyPrerequisite(string questId)
        {
            QuestId = questId;
        }

        public static bool IsEligible(PlayerQuest quest, DateTime utcNow)
        {
            if (quest == null)
                return true;

            // Accepting clears the completion date. A null date means the current supply
            // order is active, even when the player has completed earlier orders.
            if (!quest.DateLastCompleted.HasValue)
                return false;

            // The quest lifecycle also stamps this date when a repeated order is abandoned.
            // Reusing the persisted date keeps cancellation and server restarts from opening
            // another order early.
            return utcNow - quest.DateLastCompleted.Value >= RepeatDelay;
        }
    }
}
