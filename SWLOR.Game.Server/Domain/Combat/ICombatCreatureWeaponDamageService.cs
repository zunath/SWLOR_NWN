using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The damage a native weapon roll deals to a creature: the defender's defense, the attack's DMG riders, the
    /// attack-versus-defense formula with its critical, the damage dealt modifiers, conversion and resistance. Moved from
    /// <c>Native/DamageRollCreature</c>; <see cref="ICombatWeaponDamageTargetService"/> calls it.
    /// </summary>
    public unsafe interface ICombatCreatureWeaponDamageService
    {
        /// <summary>Computes the damage of the swing against the creature at <paramref name="pTarget"/>, now or, with <paramref name="damageTakenResolverCapture"/>, captured for a projectile's impact.</summary>
        int CalculateCreatureDamage(void* pTarget, CNWSCreature attacker, WeaponDamageProfile damageProfile,
            int attackerAttack, int attackerStat, int critical, int weaponDeltaCap,
            uint attackType, uint damageFlags, int bOffHand, SkillType skillType,
            bool isLandedAttack, out int effectiveCritical, Action<Action> convertedDamageScheduler,
            Action<Func<int>> damageTakenResolverCapture);
    }
}
