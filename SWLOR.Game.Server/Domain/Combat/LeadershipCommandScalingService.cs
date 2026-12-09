using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// How far and how long a Leadership command reaches once the leader's command stats are applied. Combat reads it for
    /// the commands that fan out to the party; the Leadership abilities read it for their radius and duration. Static callers
    /// reach it through <c>GameServices.LeadershipCommandScaling</c>.
    /// </summary>
    public class LeadershipCommandScalingService : ILeadershipCommandScalingService
    {
        private const float BaseCommandRadius = 5f;

        private readonly IStatService _stat;

        public LeadershipCommandScalingService(IStatService stat)
        {
            _stat = stat;
        }

        public float GetLeadershipCommandRadius(uint activator)
        {
            return ApplyLeadershipCommandRadiusBonus(activator, BaseCommandRadius);
        }

        public float ApplyLeadershipCommandRadiusBonus(uint activator, float baseRadius)
        {
            return baseRadius + _stat.GetStatAdjustment(activator, StatType.LeadershipCommandRadiusBonusMeters);
        }

        public float ApplyLeadershipCommandDurationBonus(uint activator, float durationSeconds)
        {
            var baseBonus = _stat.GetStatAdjustment(activator, StatType.LeadershipCommandDurationBonusBaseSeconds);
            var maximumBonus = _stat.GetStatAdjustment(activator, StatType.LeadershipCommandDurationBonusMaximumSeconds);
            if (maximumBonus <= 0)
                return durationSeconds;

            var bonusSeconds = maximumBonus > baseBonus
                ? AbilityEffectScalingService.ScaleValueBySourceSocial(activator, baseBonus, maximumBonus)
                : baseBonus;

            return durationSeconds + bonusSeconds;
        }
    }
}
