using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Quests
{
    public class KillTargetObjective : IQuestObjective
    {
        public NPCGroupType Group { get; }
        public int Amount { get; }
        public float MaximumCreditDistance { get; }

        public KillTargetObjective(NPCGroupType group, int amount, float maximumCreditDistance = 50f)
        {
            if (!float.IsFinite(maximumCreditDistance) || maximumCreditDistance <= 0f)
                throw new ArgumentOutOfRangeException(nameof(maximumCreditDistance));

            MaximumCreditDistance = maximumCreditDistance;
            Group = group;
            Amount = amount;
        }
    }
}
