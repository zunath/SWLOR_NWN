namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// How far and how long a Leadership command reaches once the leader's command stats are applied. Static callers reach it
    /// through <c>GameServices.LeadershipCommandScaling</c>.
    /// </summary>
    public interface ILeadershipCommandScalingService
    {
        /// <summary>The radius of a Leadership command: five meters plus the leader's command radius bonus.</summary>
        float GetLeadershipCommandRadius(uint activator);

        /// <summary>A command radius grown by the leader's command radius bonus.</summary>
        float ApplyLeadershipCommandRadiusBonus(uint activator, float baseRadius);

        /// <summary>
        /// A command duration grown by the leader's duration bonus: the base bonus, scaled by Social up to the maximum bonus
        /// when the maximum is higher; unchanged without a maximum bonus.
        /// </summary>
        float ApplyLeadershipCommandDurationBonus(uint activator, float durationSeconds);
    }
}
