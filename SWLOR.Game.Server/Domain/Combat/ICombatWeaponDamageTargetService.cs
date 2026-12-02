using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The damage a native weapon swing deals to its target: the target specific formula, the adjustments for a non-creature
    /// target, the pre-damage effects of a landed hit, and where the damage goes (the return value for physical damage, the
    /// attack data otherwise). Moved from <c>Native/GetDamageRoll</c>; <see cref="ICombatWeaponDamageRollService"/> calls it.
    /// </summary>
    public unsafe interface ICombatWeaponDamageTargetService
    {
        /// <summary>Computes the damage of the swing against the object at <paramref name="pTarget"/> and returns its physical share, adding the other damage types to the attack data.</summary>
        int ProcessDamage(void* pTarget, CNWSCreature attacker,
            WeaponDamageProfile damageProfile, void* pAttackData, int attackerAttack,
            int attackerStat, int critical, int weaponDeltaCap, uint attackType, uint damageFlags,
            int bOffHand, CNWSObject targetObject, SkillType skillType, bool isLandedAttack,
            out int totalDamage, out int effectiveCritical, Action<Action> convertedDamageScheduler,
            Action<Action<int>> weaponImpactScheduler, Action<Func<int>> damageTakenResolverCapture);
    }
}
