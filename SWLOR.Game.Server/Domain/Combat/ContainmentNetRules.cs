using System;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The numbers Containment Net follows, moved from its status effect so the suppression logic does not name the class.</summary>
    public static class ContainmentNetRules
    {
        public const int MaximumDamagePenaltyPercent = 10;

        // Kept as a small deterministic seam for unit tests and for status reconciliation.
        public static bool ShouldRemainActive(int stackCount, int requiredStacks, int damageAdjustment)
        {
            return requiredStacks > 0 && damageAdjustment != 0 && stackCount >= requiredStacks;
        }

        public static int GetCappedDamageAdjustment(int adjustment, int remainingPenaltyPercent)
        {
            if (adjustment >= 0)
                return adjustment;
            if (remainingPenaltyPercent <= 0)
                return 0;

            return -Math.Min(-adjustment, remainingPenaltyPercent);
        }
    }
}
