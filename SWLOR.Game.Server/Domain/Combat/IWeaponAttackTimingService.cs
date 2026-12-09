using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The skill whose timing drives a swing and the limited attack timing budgets it spends. Static callers reach the container's
    /// instance through <c>GameServices.WeaponAttackTiming</c>.
    /// </summary>
    public interface IWeaponAttackTimingService
    {
        /// <summary>The skill whose timing effects drive the attacker's next swing: either hand's, for a melee dual wield.</summary>
        SkillType GetTimingSkill(uint attacker);

        /// <summary>The hand whose skill has a next no-delay attack, or else the larger limited delay reduction.</summary>
        SkillType SelectTimingSkill(uint attacker, SkillType mainSkill, SkillType offSkill);

        /// <summary>The smallest limited delay reduction or no-delay budget that applies to the timing skill.</summary>
        LimitedAttackTimingBudget GetLimitedBudget(uint attacker, SkillType timingSkill, SkillType mainSkill, SkillType offSkill, bool noDelay);

        /// <summary>The one-swing budget of a temporary next no-delay attack.</summary>
        LimitedAttackTimingBudget GetTemporaryNoDelayBudget(uint attacker, SkillType timingSkill, SkillType mainSkill, SkillType offSkill);
    }
}
