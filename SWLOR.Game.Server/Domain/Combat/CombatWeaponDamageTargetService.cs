using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using SWLOR.NWN.API.NWNX;
using ObjectType = NWN.Native.API.ObjectType;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The damage of a native weapon swing against its target, moved from <c>Native/GetDamageRoll</c>: the target specific
    /// formula (a creature, a placeable, a door), the adjustments for a non-creature target, the pre-damage effects of a landed
    /// hit, and where the damage goes. The bodies are the originals with the services they reached through
    /// <c>GameServices</c> injected.
    /// </summary>
    public unsafe class CombatWeaponDamageTargetService : ICombatWeaponDamageTargetService
    {
        private readonly ICombatAutoAttackEffectsService _autoAttackEffects;
        private readonly IStatService _stat;
        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly ICombatDamageReflectionService _damageReflection;
        private readonly ICombatDamageRollService _damageRoll;
        private readonly ICombatCreatureWeaponDamageService _creatureWeaponDamage;
        private readonly ICombatAttackWeaponService _attackWeapon;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatWeaponDamageTargetService(
            ICombatAutoAttackEffectsService autoAttackEffects,
            IStatService stat,
            IStatusEffectCombatEventService statusEffectCombatEvent,
            ICombatDamageReflectionService damageReflection,
            ICombatDamageRollService damageRoll,
            ICombatCreatureWeaponDamageService creatureWeaponDamage,
            ICombatAttackWeaponService attackWeapon,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _autoAttackEffects = autoAttackEffects;
            _stat = stat;
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _damageReflection = damageReflection;
            _damageRoll = damageRoll;
            _creatureWeaponDamage = creatureWeaponDamage;
            _attackWeapon = attackWeapon;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        public int ProcessDamage(void* pTarget, CNWSCreature attacker,
            WeaponDamageProfile damageProfile, void* pAttackData, int attackerAttack,
            int attackerStat, int critical, int weaponDeltaCap, uint attackType, uint damageFlags,
            int bOffHand, CNWSObject targetObject, SkillType skillType, bool isLandedAttack,
            out int totalDamage, out int effectiveCritical, Action<Action> convertedDamageScheduler,
            Action<Action<int>> weaponImpactScheduler, Action<Func<int>> damageTakenResolverCapture)
        {
            var physicalDamage = 0;
            effectiveCritical = critical;
            totalDamage = 0;

            if (_queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, skillType, attacker.m_pcCombatRound.m_nCurrentAttack))
            {
                _autoAttackEffects.ConsumeSuppressedAutoAttackDamageBonuses(attacker.m_idSelf, skillType);
                return physicalDamage;
            }

            var damage = CalculateTargetSpecificDamage(pTarget, attacker, damageProfile,
                attackerAttack, attackerStat, critical, weaponDeltaCap, attackType, damageFlags, bOffHand, skillType,
                isLandedAttack, out effectiveCritical, convertedDamageScheduler, damageTakenResolverCapture);

            if (targetObject.m_nObjectType != (int)ObjectType.Creature)
            {
                var pairedShot = _attackWeapon.GetRoll(attacker.m_idSelf, targetObject.m_idSelf,
                    attacker.m_pcCombatRound.m_nCurrentAttack);
                damage = ApplyNonCreatureOrdinaryAttackDamage(damage,
                    pairedShot is { Ordinary: true } ? pairedShot.Bonuses.DamagePercentAdjustment : 0,
                    _stat.GetStatAdjustment(attacker.m_idSelf, StatType.OrdinaryAttackDamagePercentAdjustment));
            }

            // Plot target takes no damage
            if (targetObject.m_bPlotObject == 1)
                damage = 0;

            // Ensure damage is never negative
            if (damage < 0)
                damage = 0;

            if (isLandedAttack && damage > 0 && targetObject.m_nObjectType == (int)ObjectType.Creature)
            {
                var attackerId = attacker.m_idSelf;
                var defenderId = targetObject.m_idSelf;
                var rolledType = damageProfile.DamageType;
                void ApplyPreDamageEffects(int resolvedDamage)
                {
                    if (resolvedDamage <= 0 || !GetIsObjectValid(attackerId) || !GetIsObjectValid(defenderId)) return;
                    _statusEffectCombatEvent.NotifyPreDamageStatusEffects(attackerId, defenderId, resolvedDamage, rolledType);
                    _damageReflection.ApplyDamageReflectionEffects(attackerId, defenderId, resolvedDamage, rolledType);
                }
                if (weaponImpactScheduler == null) ApplyPreDamageEffects(damage);
                else weaponImpactScheduler(ApplyPreDamageEffects);
            }

            if (damageProfile.DamageType.IsPhysicalDamageType())
            {
                physicalDamage = damage;
            }
            else
            {
                AddDamageToAttackData(pAttackData, damageProfile.DamageType, damage);
            }

            totalDamage = damage;

            return physicalDamage;
        }

        /// <summary>Matches creature-hit bonus rounding and caps before the global ordinary-attack multiplier.</summary>
        public static int ApplyNonCreatureOrdinaryAttackDamage(int damage, int capturedDamagePercentAdjustment,
            int ordinaryDamagePercentAdjustment)
        {
            var adjustedDamage = damage;
            if (damage > 0 && capturedDamagePercentAdjustment != 0)
            {
                var adjustment = Math.Max(capturedDamagePercentAdjustment, -CombatRules.MaximumNormalDamageReductionPercent);
                adjustedDamage = Math.Max(1, damage + (int)Math.Ceiling(damage * (adjustment / 100f)));
            }
            adjustedDamage = CombatRules.CapOutgoingDamageBonus(damage, adjustedDamage, 0);
            return CombatRules.ApplyOrdinaryAttackDamageMultiplier(adjustedDamage, ordinaryDamagePercentAdjustment);
        }

        private static void AddDamageToAttackData(void* pAttackData, CombatDamageType damageType, int damage)
        {
            if (damage <= 0) return;

            var attackData = CNWSCombatAttackData.FromPointer(pAttackData);
            attackData.AddDamage((ushort)damageType.GetNativeDamageType(), damage);
        }

        private int CalculateTargetSpecificDamage(void* pTarget, CNWSCreature attacker,
            WeaponDamageProfile damageProfile, int attackerAttack,
            int attackerStat, int critical, int weaponDeltaCap, uint attackType, uint damageFlags, int bOffHand, SkillType skillType,
            bool isLandedAttack, out int effectiveCritical, Action<Action> convertedDamageScheduler,
            Action<Func<int>> damageTakenResolverCapture)
        {
            effectiveCritical = critical;
            var targetObject = CNWSObject.FromPointer(pTarget);

            switch (targetObject.m_nObjectType)
            {
                case (int)ObjectType.Creature:
                    return _creatureWeaponDamage.CalculateCreatureDamage(pTarget, attacker, damageProfile, attackerAttack,
                        attackerStat, critical, weaponDeltaCap, attackType, damageFlags, bOffHand, skillType,
                        isLandedAttack, out effectiveCritical, convertedDamageScheduler, damageTakenResolverCapture);

                case (int)ObjectType.Placeable:
                    var plc = CNWSPlaceable.FromPointer(pTarget);
                    return _damageRoll.CalculateDamage(attackerAttack, damageProfile.Damage, attackerStat,
                        plc.m_nHardness, plc.m_nHardness, critical);

                case (int)ObjectType.Door:
                    var door = CNWSDoor.FromPointer(pTarget);
                    return _damageRoll.CalculateDamage(attackerAttack, damageProfile.Damage, attackerStat,
                        door.m_nHardness, door.m_nHardness, critical);

                default:
                    return damageProfile.Damage;
            }
        }
    }
}
