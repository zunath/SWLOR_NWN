using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The damage a native weapon roll deals to a creature, moved from <c>Native/DamageRollCreature</c>: the defender's defense
    /// (<see cref="ICombatWeaponDamageMitigationService"/>), the attack's DMG riders (<see cref="ICombatWeaponDamageStatsService"/>),
    /// the attack-versus-defense formula with its critical, the damage dealt modifiers, conversion and resistance. The body is
    /// the original with the services it reached through <c>GameServices</c> injected and three runs cut out into the parts.
    /// </summary>
    public unsafe class CombatCreatureWeaponDamageService : ICombatCreatureWeaponDamageService
    {
        private readonly ICombatWeaponDamageMitigationService _mitigation;
        private readonly ICombatWeaponDamageStatsService _stats;
        private readonly IMeleeTechniqueService _meleeTechnique;
        private readonly ICombatDamageModifiersService _damageModifiers;
        private readonly ICombatFeedbackService _feedback;
        private readonly ICombatQueuedAbilityBonusService _queuedAbilityBonus;
        private readonly ICombatAutoAttackEffectsService _autoAttackEffects;
        private readonly ICombatAttackWeaponService _attackWeapon;

        public CombatCreatureWeaponDamageService(
            ICombatWeaponDamageMitigationService mitigation,
            ICombatWeaponDamageStatsService stats,
            IMeleeTechniqueService meleeTechnique,
            ICombatDamageModifiersService damageModifiers,
            ICombatFeedbackService feedback,
            ICombatQueuedAbilityBonusService queuedAbilityBonus,
            ICombatAutoAttackEffectsService autoAttackEffects,
            ICombatAttackWeaponService attackWeapon)
        {
            _mitigation = mitigation;
            _stats = stats;
            _meleeTechnique = meleeTechnique;
            _damageModifiers = damageModifiers;
            _feedback = feedback;
            _queuedAbilityBonus = queuedAbilityBonus;
            _autoAttackEffects = autoAttackEffects;
            _attackWeapon = attackWeapon;
        }

        public int CalculateCreatureDamage(void* pTarget, CNWSCreature attacker, WeaponDamageProfile damageProfile,
            int attackerAttack, int attackerStat, int critical, int weaponDeltaCap,
            uint attackType, uint damageFlags, int bOffHand, SkillType skillType,
            bool isLandedAttack, out int effectiveCritical, Action<Action> convertedDamageScheduler,
            Action<Func<int>> damageTakenResolverCapture)
        {
            effectiveCritical = critical;
            var target = CNWSCreature.FromPointer(pTarget);
            var damageType = damageProfile.DamageType;
            var defense = _mitigation.ResolveCreatureDefense(attacker, target, damageType, bOffHand, skillType,
                out var defenderStat, out var damagePower);
            var attackDamage = _stats.CalculateAttackDamage(attacker, target, damageProfile, skillType, isLandedAttack,
                out var guardedHitBonuses);

            Log.Write(LogGroup.Attack, $"DAMAGE: attacker damage attribute: {damageProfile.Damage} defender defense attribute: {defense}, defender racial type {target.m_pStats.m_nRace}");

            attackerAttack = _damageModifiers.ApplyTargetStatusAttackModifiers(attacker.m_idSelf, target.m_idSelf, attackerAttack, skillType);

            var damageRoll = _damageModifiers.CalculateDamageWithCriticalMitigation(
                target.m_idSelf,
                attackerAttack,
                attackDamage,
                attackerStat,
                defense,
                defenderStat,
                critical,
                weaponDeltaCap);
            var damage = damageRoll.Damage;
            effectiveCritical = damageRoll.CriticalRating;
            if (damageRoll.WasCriticalDowngraded)
            {
                _feedback.SendIncomingCriticalHitDowngradeFeedback(attacker.m_idSelf, target.m_idSelf);
            }

            var openingCriticalDamageAdjustment = isLandedAttack
                ? _queuedAbilityBonus.ConsumeOpeningAutoAttackCriticalDamageAdjustment(attacker.m_idSelf)
                : 0;
            damage = _damageModifiers.ApplyCriticalDamageModifier(
                attacker.m_idSelf,
                damage,
                effectiveCritical,
                skillType,
                target.m_idSelf,
                openingCriticalDamageAdjustment);

            if (isLandedAttack)
            {
                damage = _autoAttackEffects.ApplyAutoAttackDamageModifiers(attacker.m_idSelf, target.m_idSelf, damage, skillType);
            }
            var canApplyRandomFlatBonusesThisDamage = damage > 0;
            var pairedShot = _attackWeapon.GetRoll(attacker.m_idSelf, target.m_idSelf,
                attacker.m_pcCombatRound.m_nCurrentAttack);

            damage = _damageModifiers.ApplyDamageDealtModifiers(
                attacker.m_idSelf,
                target.m_idSelf,
                damage,
                skillType,
                damageType,
                false,
                canApplyRandomFlatBonusesThisDamage,
                isLandedAttack,
                null,
                out var targetStatusDamageAdjustment,
                abilityDamagePercentAdjustment: pairedShot is { Ordinary: true }
                    ? pairedShot.Bonuses.DamagePercentAdjustment : 0,
                isOrdinaryWeaponAttack: pairedShot is { Ordinary: true });

            damage = _meleeTechnique.ApplyOrdinaryDamageModifiers(attacker.m_idSelf, damage, damageType);

            return _mitigation.ApplyCreatureDamageTail(attacker, target, damageType, damage, targetStatusDamageAdjustment,
                convertedDamageScheduler, damageTakenResolverCapture, damageFlags, damagePower, attackType, isLandedAttack,
                guardedHitBonuses);
        }
    }
}
