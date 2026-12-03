using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The weapon's side of the native damage roll: its DMG rating and damage type, the ability that scales it, the
    /// attribute-delta cap, the combat mode and Might bonuses, and the damage of one attack before the formula. Moved from
    /// <c>Native/DamageRollWeapon</c>; <see cref="ICombatWeaponDamageRollService"/> and
    /// <see cref="ICombatCreatureWeaponDamageService"/> call it.
    /// </summary>
    public interface ICombatWeaponDamageStatsService
    {
        /// <summary>The damage type and DMG rating the weapon's item properties give, or the unarmed physical fallback when it has no DMG property.</summary>
        WeaponDamageProfile ExtractWeaponDamageProfile(CNWSItem weapon);

        /// <summary>The ability that scales the weapon's damage: its DamageStat property, else the base item's.</summary>
        AbilityType GetWeaponDamageAbilityType(uint attacker, CNWSItem weapon);

        /// <summary>The attribute-delta cap the weapon's skill requirement sets.</summary>
        int GetWeaponDeltaCap(CNWSItem weapon);

        /// <summary>Adds the power attack bonus of the attacker's combat mode to the damage profile.</summary>
        WeaponDamageProfile ApplyCombatModeBonus(CNWSCreature attacker, WeaponDamageProfile damageProfile);

        /// <summary>Adds the attacker's Might modifier, scaled by its multiplier stats, to the damage profile.</summary>
        WeaponDamageProfile ApplyMightModifierDamageBonus(CNWSCreature attacker, CNWSItem weapon, WeaponDamageProfile damageProfile);

        /// <summary>
        /// The damage of one attack against <paramref name="target"/> before the formula: the rating plus the ordinary power, the
        /// ranged adjustment and the one-shot bonuses a landed attack consumes. The guarded hit bonuses consumed come back in
        /// <paramref name="consumedGuardedHitBonuses"/>.
        /// </summary>
        int CalculateAttackDamage(CNWSCreature attacker, CNWSCreature target, WeaponDamageProfile damageProfile,
            SkillType skillType, bool isLandedAttack, out (int DMGBonus, int EnmityBonus) consumedGuardedHitBonuses);
    }
}
