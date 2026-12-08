using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Whether a creature's stealth window was granted by another player, and whether an observer cannot spot stealth. A part of
    /// stealth with no state.
    /// </summary>
    public class StealthEspionageQueryService : IStealthEspionageQueryService
    {
        private readonly IStatService _stat;

        public StealthEspionageQueryService(IStatService stat)
        {
            _stat = stat;
        }

        /// <summary>
        /// Returns whether the creature's current stealth window was granted by another player.
        /// </summary>
        public bool HasGrantedStealth(uint creature)
        {
            return GetLocalInt(creature, StealthService.GrantedStealthVariable) != 0;
        }

        /// <summary>
        /// Returns whether the observer cannot spot stealth (for example under Cloud Mind).
        /// </summary>
        public bool IsStealthDetectionBlocked(uint observer)
        {
            return GetStealthDetectionBlockedAdjustment(observer) > 0;
        }

        protected virtual int GetStealthDetectionBlockedAdjustment(uint observer) =>
            _stat.GetStatAdjustment(observer, StatType.StealthDetectionBlocked);
    }
}
