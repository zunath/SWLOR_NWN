using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// A native weapon hit landing on a creature: the engine's damage immunity, resistance and reduction, Guard and the shared
    /// damage-taken pipeline, the defender's defense, and the damage steps after the formula. Moved from
    /// <c>Native/DamageRollMitigation</c>; <see cref="ICombatCreatureWeaponDamageService"/> calls it.
    /// </summary>
    public interface ICombatWeaponDamageMitigationService
    {
        /// <summary>Captures the damage taken resolution of a projectile's hit: a function that applies it once, at impact, to the creatures it finds then.</summary>
        Func<int> CaptureDamageTakenResolution(uint attackerId, uint defenderId,
            int damage, CombatDamageType damageType, uint damageFlags, byte damagePower, uint attackType,
            bool isLandedAttack, int targetStatusDamageAdjustment, int guardedHitEnmityBonus);

        /// <summary>Applies the engine's immunity, resistance and reduction, Guard and the damage-taken pipeline to the hit and returns the damage dealt.</summary>
        int ApplyCreatureDamageTaken(CNWSCreature attacker, CNWSCreature target,
            int damage, CombatDamageType damageType, uint damageFlags, byte damagePower, uint attackType,
            bool isLandedAttack, int targetStatusDamageAdjustment, int guardedHitEnmityBonus);

        /// <summary>
        /// The defense <paramref name="target"/> mitigates the damage against. The defender's stat and the damage power of the
        /// swing come back in <paramref name="resolvedDefenderStat"/> and <paramref name="resolvedDamagePower"/>.
        /// </summary>
        int ResolveCreatureDefense(CNWSCreature attacker, CNWSCreature target, CombatDamageType damageType,
            int bOffHand, SkillType skillType, out int resolvedDefenderStat, out byte resolvedDamagePower);

        /// <summary>
        /// The damage steps after the formula: the Force share of the hit, the typed Leadership reduction, resistance, the droid
        /// electrical bonus, and the damage taken now or captured through <paramref name="damageTakenResolverCapture"/>.
        /// </summary>
        int ApplyCreatureDamageTail(CNWSCreature attacker, CNWSCreature target, CombatDamageType damageType,
            int damage, int targetStatusDamageAdjustment, Action<Action> convertedDamageScheduler,
            Action<Func<int>> damageTakenResolverCapture, uint damageFlags, byte damagePower, uint attackType,
            bool isLandedAttack, (int DMGBonus, int EnmityBonus) guardedHitBonuses);
    }
}
