using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using ImmunityType = NWN.Native.API.ImmunityType;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;
using static SWLOR.Game.Server.Native.ResolveAttackRoll;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The result of a native weapon roll that hit, moved from <c>Native/AttackRollCritical.ResolveHitResult</c>: a queued
    /// weapon ability's regular hit, or the critical roll with its rate, the defender's downgrade and critical-hit immunity.
    /// The body is the original with the services it reached through <c>GameServices</c> injected.
    /// </summary>
    public class CombatAttackCriticalService : ICombatAttackCriticalService
    {
        private readonly ICombatAbilityBonusService _abilityBonus;
        private readonly ICombatAttackTimingService _attackTiming;
        private readonly ICombatQueuedAbilityBonusService _queuedAbilityBonus;
        private readonly ICombatRateModifiersService _rateModifiers;
        private readonly ICombatDamageModifiersService _damageModifiers;
        private readonly ITemporaryStatModifierService _temporaryStatModifier;
        private readonly IPlayerNameService _playerName;
        private readonly ICombatAttackCriticalRateService _criticalRate;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatAttackCriticalService(
            ICombatAbilityBonusService abilityBonus,
            ICombatAttackTimingService attackTiming,
            ICombatQueuedAbilityBonusService queuedAbilityBonus,
            ICombatRateModifiersService rateModifiers,
            ICombatDamageModifiersService damageModifiers,
            ITemporaryStatModifierService temporaryStatModifier,
            IPlayerNameService playerName,
            ICombatAttackCriticalRateService criticalRate,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _abilityBonus = abilityBonus;
            _attackTiming = attackTiming;
            _queuedAbilityBonus = queuedAbilityBonus;
            _rateModifiers = rateModifiers;
            _damageModifiers = damageModifiers;
            _temporaryStatModifier = temporaryStatModifier;
            _playerName = playerName;
            _criticalRate = criticalRate;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        public void ResolveHitResult(CNWSCreature attacker, CNWSCreature defender,
            CNWSCreatureStats attackerStats, CNWSCombatAttackData pAttackData, CNWSItem weapon,
            SkillType weaponSkillType, int autoAttackCycleCriticalRate)
        {
            if (_queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, attacker.m_pcCombatRound.m_nCurrentAttack))
            {
                Log.Write(LogGroup.Attack, $"Queued weapon ability hit - attack result 1");
                pAttackData.m_nAttackResult = AttackResultRegularHit;
            }
            else
            {
                var criticalStat = attackerStats.GetDEXStat();
                var criticalRoll = Random.D100(1);
                var criticalModifier = _criticalRate.CalculateCriticalRateModifier(attacker, defender, weaponSkillType);
                criticalModifier += _abilityBonus.ConsumeNextAttackGuardedHitCriticalRateBonus(attacker.m_idSelf);
                criticalModifier += _attackTiming.ConsumeNextAutoAttackCriticalRateBonus(attacker.m_idSelf, weaponSkillType);
                criticalModifier += _queuedAbilityBonus.PrepareOpeningAutoAttack(attacker.m_idSelf, weaponSkillType);
                criticalModifier += _rateModifiers.GetAutoAttackCriticalRateAdjustment(
                    attacker.m_idSelf,
                    defender.m_idSelf,
                    autoAttackCycleCriticalRate);
                criticalModifier += _rateModifiers.GetSideAttackCriticalRateAdjustment(attacker.m_idSelf, defender.m_idSelf, weaponSkillType);
                criticalModifier += _rateModifiers.GetBackAttackCriticalRateAdjustment(attacker.m_idSelf, defender.m_idSelf, weaponSkillType);
                var criticalSkillRank = _criticalRate.GetCriticalSkillRank(attacker, weapon);
                var criticalRate = CombatRules.CalculateCriticalRate(
                    criticalStat,
                    defender.m_pStats.GetCONStat(),
                    criticalSkillRank,
                    criticalModifier);

                // Critical
                if (criticalRoll <= criticalRate)
                {
                    Log.Write(LogGroup.Attack, $"Critical hit");

                    // Critical Hit - populate variables for feedback
                    pAttackData.m_bCriticalThreat = 1;
                    pAttackData.m_nThreatRoll = 1;

                    if (_damageModifiers.TryUseIncomingCriticalHitDowngrade(defender.m_idSelf, 1))
                    {
                        Log.Write(LogGroup.Attack, $"Critical hit downgraded by defender stats");
                        _temporaryStatModifier.Replace(
                            defender.m_idSelf,
                            StatType.CurrentIncomingAttackMinimumDamage,
                            1,
                            6,
                            StatType.CurrentIncomingAttackMinimumDamage);
                        pAttackData.m_nAttackResult = AttackResultRegularHit;
                    }
                    else if (defender.m_pStats.GetEffectImmunity((byte)ImmunityType.CriticalHit, attacker) == 1)
                    {
                        Log.Write(LogGroup.Attack, $"Immune to critical hits");
                        // Immune!
                        var defenderName = _playerName.GetDisplayName(attacker.m_idSelf, defender.m_idSelf);
                        attacker.SendFeedbackString(new CExoString($"{defenderName} is immune to critical hits!"));
                        pAttackData.m_nAttackResult = AttackResultRegularHit;
                    }
                    else
                    {
                        Log.Write(LogGroup.Attack, $"Not immune to critical hits - dealing crit damage");
                        pAttackData.m_nAttackResult = AttackResultCriticalHit;
                    }
                }
                // Regular Hit
                else
                {
                    Log.Write(LogGroup.Attack, $"Regular hit - attack result 1");
                    pAttackData.m_nAttackResult = AttackResultRegularHit;
                }
            }
        }
    }
}
