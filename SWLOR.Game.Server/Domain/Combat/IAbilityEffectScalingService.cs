using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// How heals, shields and direct ability effects scale with the healer's stat and the source's active Force affinity, and the scaled
    /// heals and shields themselves. The constants and the Social scaling are static on <see cref="AbilityEffectScalingService"/>; static
    /// callers reach the container's instance of this interface through <c>GameServices.AbilityEffectScaling</c>.
    /// </summary>
    public interface IAbilityEffectScalingService
    {
        /// <summary>
        /// Adds up to <paramref name="maximumBonusPercent"/> of a direct effect as the stat rises from 10 to 26, then applies the source's
        /// active Force affinity.
        /// </summary>
        int ScaleDirectEffect(
            int baseAmount,
            int stat,
            float maximumBonusPercent = AbilityEffectScalingService.DirectEffectMaximumStatBonus,
            uint source = OBJECT_INVALID);

        /// <summary>
        /// Scales a heal or shield by the healer's stat (see <see cref="AbilityEffectScalingService.RestorativeMultiplierAtBaseline"/>),
        /// then by the source's active Force affinity, which adds at most 25% to restorative effects.
        /// </summary>
        int ScaleRestorativeEffect(int baseAmount, int stat, uint source = OBJECT_INVALID);

        /// <summary>The source's active Force affinity applied to a restorative amount.</summary>
        int ApplyActiveForceAffinityRestorativeMagnitude(uint source, int amount);

        /// <summary>The source's active Force affinity applied to an amount.</summary>
        int ApplyActiveForceAffinityMagnitude(uint source, int amount);

        /// <summary>The source's active Force affinity applied to an amount.</summary>
        float ApplyActiveForceAffinityMagnitude(uint source, float amount);

        /// <summary>Heals the target by the scaled amount after the outgoing and received healing adjustments.</summary>
        void ApplyScaledHeal(
            uint source,
            uint target,
            HealAmount heal,
            AbilityType scalingAbility = AbilityType.Willpower,
            float multiplier = 1f);

        /// <summary>Heals the target by the scaled amount of an activated ability, with combat readiness and the instant heal adjustment.</summary>
        void ApplyActivatedScaledHeal(
            uint source,
            uint target,
            HealAmount heal,
            AbilityType scalingAbility = AbilityType.Willpower,
            float multiplier = 1f);

        /// <summary>The heal's amount for the target's maximum HP, scaled by the source's stat (the target's when the source is gone).</summary>
        int CalculateScaledHeal(
            uint source,
            uint target,
            HealAmount heal,
            AbilityType scalingAbility = AbilityType.Willpower,
            float multiplier = 1f);

        /// <summary>Grants a keyed temporary HP pool of the scaled shield, with the source's combat readiness, credited to the source.</summary>
        void ApplyTemporaryHP(
            uint source,
            uint target,
            string effectKey,
            HealAmount shield,
            float durationSeconds,
            AbilityType scalingAbility = AbilityType.Willpower,
            float multiplier = 1f);
    }
}
