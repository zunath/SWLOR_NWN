using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What a landed native weapon roll triggers: the ordinary-hit traits of its shot, the combat point, the on-hit effects and
    /// the damage-dealt event, now or at a projectile's impact. Moved from <c>Native/DamageRollHitEffects</c>;
    /// <see cref="ICombatWeaponDamageRollService"/> calls it.
    /// </summary>
    public interface ICombatWeaponHitEffectsService
    {
        /// <summary>Records the damage on the shot and, for a landed ordinary shot, its ordinary-hit traits, now or at impact through <paramref name="weaponImpactScheduler"/>.</summary>
        void CompleteShot(CNWSCreature attacker, CNWSObject defender, RangedWeaponAttackContext.Roll shot,
            WeaponDamageProfile damageProfile, SkillType weaponSkillType, bool isLandedAttack, int totalDamage,
            Action<Action<int>> weaponImpactScheduler);

        /// <summary>Applies the on-hit effects of a landed hit and publishes its damage-dealt event, now or at impact through <paramref name="weaponImpactScheduler"/>.</summary>
        void ApplyLandedHitEffects(CNWSCreature attacker, CNWSObject defender, CNWSItem weapon,
            CNWSCombatAttackData pAttackData, WeaponDamageProfile damageProfile, SkillType weaponSkillType,
            int effectiveCritical, int totalDamage, Action<Action<int>> weaponImpactScheduler);
    }
}
