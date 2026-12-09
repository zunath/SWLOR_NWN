using SWLOR.Game.Server.Domain.Character;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// How far and how long a Leadership command reaches once the leader's command stats are applied. Combat reads it for
    /// the commands that fan out to the party; the Leadership abilities read it for their radius and duration.
    /// </summary>
    public static class LeadershipCommandScaling
    {
        private const float BaseCommandRadius = 5f;

        public static float GetLeadershipCommandRadius(uint activator)
        {
            return ApplyLeadershipCommandRadiusBonus(activator, BaseCommandRadius);
        }

        public static float ApplyLeadershipCommandRadiusBonus(uint activator, float baseRadius)
        {
            return baseRadius + Stat.GetStatAdjustment(activator, StatType.LeadershipCommandRadiusBonusMeters);
        }

        public static float ApplyLeadershipCommandDurationBonus(uint activator, float durationSeconds)
        {
            var baseBonus = Stat.GetStatAdjustment(activator, StatType.LeadershipCommandDurationBonusBaseSeconds);
            var maximumBonus = Stat.GetStatAdjustment(activator, StatType.LeadershipCommandDurationBonusMaximumSeconds);
            if (maximumBonus <= 0)
                return durationSeconds;

            var bonusSeconds = maximumBonus > baseBonus
                ? AbilityEffectScalingService.ScaleValueBySourceSocial(activator, baseBonus, maximumBonus)
                : baseBonus;

            return durationSeconds + bonusSeconds;
        }
    }
}
