using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The weapon's side of the native damage roll, moved from <c>Native/DamageRollWeapon</c>: its DMG rating and damage type,
    /// the ability that scales it, the attribute-delta cap its skill requirement sets, the combat mode and Might bonuses, and
    /// the damage of one attack before the formula (<see cref="CalculateAttackDamage"/>, cut out of the creature roll). The
    /// bodies are the originals with the services they reached through <c>GameServices</c> injected.
    /// </summary>
    public class CombatWeaponDamageStatsService : ICombatWeaponDamageStatsService
    {
        private const int PowerAttackDamageBonus = 3;
        private const int ImprovedPowerAttackDamageBonus = 6;
        private const int DefaultPhysicalDamage = 1;
        private const int PowerAttackMode = 2;
        private const int ImprovedPowerAttackMode = 3;

        private readonly ICombatQueriesService _queries;
        private readonly ICombatRatingService _rating;
        private readonly IStatService _stat;
        private readonly IItemService _item;
        private readonly ICombatAbilityBonusService _abilityBonus;
        private readonly ICombatHitEffectsService _hitEffects;
        private readonly IMeleeTechniqueService _meleeTechnique;

        public CombatWeaponDamageStatsService(
            ICombatQueriesService queries,
            ICombatRatingService rating,
            IStatService stat,
            IItemService item,
            ICombatAbilityBonusService abilityBonus,
            ICombatHitEffectsService hitEffects,
            IMeleeTechniqueService meleeTechnique)
        {
            _queries = queries;
            _rating = rating;
            _stat = stat;
            _item = item;
            _abilityBonus = abilityBonus;
            _hitEffects = hitEffects;
            _meleeTechnique = meleeTechnique;
        }

        public WeaponDamageProfile ExtractWeaponDamageProfile(CNWSItem weapon)
        {
            var damageType = CombatDamageType.Physical;
            var damage = 0;
            var hasDamageProperty = false;

            if (weapon != null)
            {
                for (var index = 0; index < weapon.m_lstPassiveProperties.Count; index++)
                {
                    var ip = weapon.GetPassiveProperty(index);
                    if (ip == null)
                        continue;

                    if (ip.m_nPropertyName == (ushort)ItemPropertyType.DMG)
                    {
                        damage += ip.m_nCostTableValue;
                        hasDamageProperty = true;
                    }
                    else if (ip.m_nPropertyName == (ushort)ItemPropertyType.WeaponDamageType)
                    {
                        damageType = ResolveWeaponDamageType(damageType, ip.m_nSubType);
                    }
                }
            }

            // A damage type only selects the type of a real DMG property. Items without DMG use
            // the unarmed/default physical fallback instead of manufacturing elemental damage.
            if (!hasDamageProperty)
            {
                return new WeaponDamageProfile(CombatDamageType.Physical, DefaultPhysicalDamage, false);
            }

            return new WeaponDamageProfile(damageType, damage);
        }

        private static CombatDamageType ResolveWeaponDamageType(CombatDamageType current, int damageTypeId)
        {
            return WeaponDamageService.ResolveDamageType(current, damageTypeId);
        }

        public AbilityType GetWeaponDamageAbilityType(uint attacker, CNWSItem weapon)
        {
            if (weapon == null) return AbilityType.Might;

            for (var index = 0; index < weapon.m_lstPassiveProperties.Count; index++)
            {
                var ip = weapon.GetPassiveProperty(index);
                if (ip?.m_nPropertyName == (ushort)ItemPropertyType.DamageStat)
                {
                    return (AbilityType)ip.m_nSubType;
                }
            }

            return _queries.GetWeaponDamageAbilityType(attacker, (BaseItem)weapon.m_nBaseItem);
        }

        public int GetWeaponDeltaCap(CNWSItem weapon)
        {
            var requiredSkillRank = GetWeaponRequiredSkillRank(weapon);
            return requiredSkillRank < 0
                ? 0
                : GetWeaponDeltaCapFromRequiredSkillRank(requiredSkillRank);
        }

        private static int GetWeaponRequiredSkillRank(CNWSItem weapon)
        {
            if (weapon == null) return -1;

            var requiredSkillRank = -1;
            for (var index = 0; index < weapon.m_lstPassiveProperties.Count; index++)
            {
                var ip = weapon.GetPassiveProperty(index);
                if (ip?.m_nPropertyName == (ushort)ItemPropertyType.RequiresSkill)
                {
                    requiredSkillRank = Math.Max(requiredSkillRank, ip.m_nCostTableValue);
                }
            }

            return requiredSkillRank;
        }

        private static int GetWeaponDeltaCapFromRequiredSkillRank(int requiredSkillRank)
        {
            return requiredSkillRank <= 0
                ? 1
                : Math.Clamp((requiredSkillRank / 10) + 1, 1, 6);
        }

        public WeaponDamageProfile ApplyCombatModeBonus(CNWSCreature attacker, WeaponDamageProfile damageProfile)
        {
            switch (attacker?.m_nCombatMode)
            {
                case PowerAttackMode:
                    return new WeaponDamageProfile(damageProfile.DamageType, damageProfile.Damage + PowerAttackDamageBonus, damageProfile.HasItemDamage);
                case ImprovedPowerAttackMode:
                    return new WeaponDamageProfile(damageProfile.DamageType, damageProfile.Damage + ImprovedPowerAttackDamageBonus, damageProfile.HasItemDamage);
                default:
                    return damageProfile;
            }
        }

        public WeaponDamageProfile ApplyMightModifierDamageBonus(CNWSCreature attacker, CNWSItem weapon, WeaponDamageProfile damageProfile)
        {
            if (attacker == null)
                return damageProfile;

            var mightModifier = Math.Max(0, _rating.GetStatValueNative(attacker, AbilityType.Might));
            if (mightModifier <= 0)
                return damageProfile;

            var multiplier = _stat.GetStatAdjustment(attacker.m_idSelf, StatType.WeaponMightModifierDamageMultiplier);
            if (weapon != null && _item.StaffBaseItemTypes.Contains((BaseItem)weapon.m_nBaseItem))
            {
                multiplier += _stat.GetStatAdjustment(attacker.m_idSelf, StatType.StaffMightModifierDamageMultiplier);
            }

            if (multiplier <= 0)
                return damageProfile;

            return new WeaponDamageProfile(damageProfile.DamageType, damageProfile.Damage + mightModifier * multiplier, damageProfile.HasItemDamage);
        }

        /// <summary>
        /// The damage of one attack before the formula, cut out of the creature roll: the weapon's rating plus the ordinary
        /// power, the ranged adjustment and the one-shot bonuses the landed attack consumes. The guarded hit bonuses it consumed
        /// come back for the damage taken step.
        /// </summary>
        public int CalculateAttackDamage(CNWSCreature attacker, CNWSCreature target, WeaponDamageProfile damageProfile,
            SkillType skillType, bool isLandedAttack, out (int DMGBonus, int EnmityBonus) consumedGuardedHitBonuses)
        {
            // Discarded swings must not burn one-shot buffs or advance cycle counters — the engine
            // rolls damage for attacks it then throws away, so every consuming rider gates on the
            // attack having actually landed.
            var guardedHitBonuses = isLandedAttack
                ? _abilityBonus.ConsumeNextAttackGuardedHitAutoAttackBonuses(attacker.m_idSelf)
                : default;
            var statusAppliedNextAttackDamageBonus = isLandedAttack
                ? _abilityBonus.ConsumeStatusAppliedNextAttackDamageBonus(attacker.m_idSelf)
                : 0;
            var cycleDamageBonus = isLandedAttack
                ? _hitEffects.ConsumeAutoAttackCycleDamageBonus(attacker.m_idSelf, skillType)
                : 0;
            var attackDamage = damageProfile.Damage +
                               _meleeTechnique.TakeOrdinaryPower(attacker.m_idSelf, target.m_idSelf, skillType,
                                   attacker.m_pcCombatRound.m_nCurrentAttack, isLandedAttack) +
                               _queries.GetRangedAttackDamageFlatAdjustment(attacker.m_idSelf, skillType) +
                               cycleDamageBonus +
                               guardedHitBonuses.DMGBonus +
                               statusAppliedNextAttackDamageBonus;
            consumedGuardedHitBonuses = guardedHitBonuses;
            return attackDamage;
        }
    }
}
