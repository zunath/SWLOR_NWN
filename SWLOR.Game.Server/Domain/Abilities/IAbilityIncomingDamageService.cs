using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The late damage stages of an ability hit (a part of the ability split, Readmes/MaintainabilityRefactorAbilitySplit.md):
    /// the stages the player and NPC damage formulas (<see cref="IAbilityDamageStageService"/>) share after the damage-dealt
    /// modifiers, and the unscaled damage formula, which runs the same stages without the volley partition.
    /// </summary>
    public interface IAbilityIncomingDamageService
    {
        /// <summary>
        /// The damage of an impact that skips the attack and defense formula: its base damage and captured bonus, through the
        /// damage-dealt modifiers, combat readiness, the physical-to-Force conversion, typed Leadership, resistance and the
        /// damage-taken modifiers. 0 when the impact has no damage.
        /// </summary>
        int CalculateUnscaledCombatImpactDamage(
            uint activator,
            uint target,
            SkillType skillType,
            int baseDamage,
            CombatDamageType damageType,
            int abilityDamagePercentAdjustment = 0,
            int lowHPAbilityDamagePercentAdjustment = 0);

        /// <summary>
        /// The stages of the player and NPC damage formulas after the damage-dealt modifiers, in order: combat readiness, the
        /// volley partition of an explicit weapon impact profile, the physical-to-Force conversion, typed Leadership,
        /// resistance and the damage-taken modifiers. Returns the damage the hit deals.
        /// </summary>
        int ApplyIncomingDamageStages(
            uint activator,
            uint target,
            CombatDamageType damageType,
            int calculatedDamage,
            int targetStatusDamageAdjustment);
    }
}
