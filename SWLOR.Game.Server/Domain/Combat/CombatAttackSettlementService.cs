using System.Collections.Generic;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using static SWLOR.Game.Server.Native.ResolveAttackRoll;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What the final result of a native weapon roll settles, moved from <c>Native/AttackRollSettlement</c>: Embattled, the
    /// engine's defensive effects, the Force conversion stance's upkeep, the opening attack modifiers, the queued weapon
    /// ability or the attempt notification, and the combat recording. <see cref="ApplyRollResult"/> is the hit and miss branch
    /// of <c>ResolveAttackRoll.ResolveCreatureTargetRoll</c>, cut out unchanged. The bodies are the originals with the
    /// services they reached through <c>GameServices</c> injected.
    /// </summary>
    public class CombatAttackSettlementService : ICombatAttackSettlementService
    {
        private readonly ICombatDamageTakenEffectsService _damageTakenEffects;
        private readonly ICombatRecorderService _recorder;
        private readonly ICombatQueuedAbilityBonusService _queuedAbilityBonus;
        private readonly IPairedRangedTraitsService _pairedRangedTraits;
        private readonly IStatusEffectCombatEventService _statusEffectCombatEvent;
        private readonly ICombatAttackCriticalService _critical;
        private readonly ICombatActivityService _activity;
        private readonly ICombatForceConversionStanceService _forceConversion;
        private readonly ICombatAttackWeaponService _attackWeapon;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;
        private readonly IEmbattledPressureListener[] _embattledPressureListeners;

        public CombatAttackSettlementService(
            ICombatDamageTakenEffectsService damageTakenEffects,
            ICombatRecorderService recorder,
            ICombatQueuedAbilityBonusService queuedAbilityBonus,
            IPairedRangedTraitsService pairedRangedTraits,
            IStatusEffectCombatEventService statusEffectCombatEvent,
            ICombatAttackCriticalService critical,
            ICombatActivityService activity,
            ICombatForceConversionStanceService forceConversion,
            ICombatAttackWeaponService attackWeapon,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility,
            IEnumerable<IEmbattledPressureListener> embattledPressureListeners)
        {
            _damageTakenEffects = damageTakenEffects;
            _recorder = recorder;
            _queuedAbilityBonus = queuedAbilityBonus;
            _pairedRangedTraits = pairedRangedTraits;
            _statusEffectCombatEvent = statusEffectCombatEvent;
            _critical = critical;
            _activity = activity;
            _forceConversion = forceConversion;
            _attackWeapon = attackWeapon;
            _queuedWeaponAbility = queuedWeaponAbility;
            _embattledPressureListeners = embattledPressureListeners.ToArray();
        }

        public void ApplyRollResult(CNWSCreature attacker, CNWSCreature defender, CNWSCreatureStats attackerStats,
            CNWSCombatAttackData pAttackData, CNWSItem weapon, SkillType weaponSkillType,
            int autoAttackCycleCriticalRate, bool isHit, bool accuracyEvasionMiss, bool deflected)
        {
            // Hit
            if (isHit)
            {
                _critical.ResolveHitResult(attacker, defender, attackerStats, pAttackData, weapon,
                    weaponSkillType, autoAttackCycleCriticalRate);

                _activity.TrackAttackActivity(attacker.m_idSelf);
            }
            // Miss
            else
            {
                _damageTakenEffects.TrackAvoidedAttack(defender.m_idSelf, attacker.m_idSelf);
                if (accuracyEvasionMiss && GetIsReactionTypeHostile(attacker.m_idSelf, defender.m_idSelf))
                    _pairedRangedTraits.RecordAccuracyEvasionMiss(defender.m_idSelf);
                _activity.TrackAttackActivity(attacker.m_idSelf);

                if (deflected)
                {
                    Log.Write(LogGroup.Attack, $"Deflected - setting attack result to 2");
                    pAttackData.m_nAttackResult = AttackResultDeflect;
                }
                else
                {
                    Log.Write(LogGroup.Attack, $"Miss - setting attack result to 4, missed by 0");
                    pAttackData.m_nAttackResult = AttackResultMiss;
                }
                pAttackData.m_nMissedBy = DefaultMissedBy;
            }
        }

        public void SettleAttackRoll(CNWSCreature attacker, CNWSCreature defender, CNWSObject targetObject,
            CNWSCombatAttackData pAttackData, CNWSCombatRound pCombatRound, CNWSItem weapon, SkillType weaponSkillType,
            SkillType abilitySkillType, AbilityDetail queuedAbility, WeaponRollShot shot, bool isHit,
            int hitRate, int autoAttackCycleCriticalRate)
        {
            // Embattled ramps from every attempted hostile attack (hit, miss, or deflect), not only
            // landed hits. Refresh no-ops unless the defender owns the trait.
            if (GetIsReactionTypeHostile(attacker.m_idSelf, defender.m_idSelf))
            {
                foreach (var listener in _embattledPressureListeners)
                    listener.RefreshEmbattled(defender.m_idSelf, attacker.m_idSelf);
            }

            Log.Write(LogGroup.Attack, $"Resolving NWN defensive effects");
            // Resolve any defensive effects (like concealment).  Do this after all the above so that the attack data is
            // accurate.
            var wasSuccessfulBeforeDefensiveEffects = IsSuccessfulAttackResult(pAttackData.m_nAttackResult);
            attacker.ResolveDefensiveEffects(defender, isHit ? 1 : 0);
            if (wasSuccessfulBeforeDefensiveEffects &&
                !IsSuccessfulAttackResult(pAttackData.m_nAttackResult))
            {
                _damageTakenEffects.TrackAvoidedAttack(defender.m_idSelf, attacker.m_idSelf);
            }

            using (_recorder.BeginStatTriggerAttribution(attacker.m_idSelf, StatType.StanceHostileAutoAttackFPCost))
                _forceConversion.SettleForceConversionStanceAttack(
                    attacker, targetObject, IsSuccessfulAttackResult(pAttackData.m_nAttackResult));

            if (!IsSuccessfulAttackResult(pAttackData.m_nAttackResult))
                _queuedAbilityBonus.ClearOpeningAutoAttackModifiers(attacker.m_idSelf);

            // A landed queued weapon ability is finalized through AbilityImpactLifecycle.EndAbilityImpact,
            // which sends the single attempt notification for that originating swing. A miss
            // or deflection never starts the queued ability, so notify it here instead.
            var queuedWeaponAbilityWillResolve =
                IsSuccessfulAttackResult(pAttackData.m_nAttackResult) &&
                _queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, attacker.m_pcCombatRound.m_nCurrentAttack);
            if (!queuedWeaponAbilityWillResolve && !shot.Ordinary)
            {
                // An avoided roll did not consume the readied ability. It still
                // consumes an ordinary attempted-shot charge, including Twin Suns.
                shot.Ordinary = true;
                shot.Bonuses = _pairedRangedTraits.RecordOrdinaryAttempt(attacker.m_idSelf, targetObject.m_idSelf, shot.Id);
            }
            if (queuedWeaponAbilityWillResolve)
            {
                _queuedWeaponAbility.ReserveQueuedWeaponAbilityAttack(
                    attacker.m_idSelf, pCombatRound.m_nCurrentAttack, weapon?.m_idSelf ?? OBJECT_INVALID);
                _queuedAbilityBonus.StoreQueuedWeaponAbilityCriticalRateBonus(
                    attacker.m_idSelf,
                    abilitySkillType,
                    autoAttackCycleCriticalRate);
            }
            else
            {
                _statusEffectCombatEvent.NotifyAttackAttemptStatusEffects(
                    attacker.m_idSelf,
                    weaponSkillType);
            }

            if (_recorder.IsRecording)
                _recorder.RecordAttack(attacker.m_idSelf, defender.m_idSelf, pAttackData.m_nAttackResult, hitRate,
                    queuedAbility?.Name);
        }
    }
}
