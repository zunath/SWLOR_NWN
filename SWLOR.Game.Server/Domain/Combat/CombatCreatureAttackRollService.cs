using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Native;
using AttackType = SWLOR.Game.Server.Enumeration.AttackType;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;
using static SWLOR.Game.Server.Native.ResolveAttackRoll;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The roll of a native weapon attack against a creature, moved from <c>Native/ResolveAttackRoll.ResolveCreatureTargetRoll</c>:
    /// the accuracy, the evasion, the hit rate, the deflection and the settlement of the result. The hit and miss branch is
    /// <see cref="ICombatAttackSettlementService.ApplyRollResult"/>, cut out and called at the same place. The body is the
    /// original with the services it reached through <c>GameServices</c> injected.
    /// </summary>
    public unsafe class CombatCreatureAttackRollService : ICombatCreatureAttackRollService
    {
        private readonly ICombatAttackAccuracyService _accuracy;
        private readonly ICombatAttackDefenseService _defense;
        private readonly ICombatAttackSettlementService _settlement;
        private readonly ICombatAttackFeedbackService _feedback;
        private readonly ICombatQueriesService _queries;
        private readonly ICombatRateModifiersService _rateModifiers;
        private readonly ICombatAbilityHitService _abilityHit;
        private readonly ICombatDamageReflectionService _damageReflection;
        private readonly ICombatAttackWeaponService _attackWeapon;

        public CombatCreatureAttackRollService(
            ICombatAttackAccuracyService accuracy,
            ICombatAttackDefenseService defense,
            ICombatAttackSettlementService settlement,
            ICombatAttackFeedbackService feedback,
            ICombatQueriesService queries,
            ICombatRateModifiersService rateModifiers,
            ICombatAbilityHitService abilityHit,
            ICombatDamageReflectionService damageReflection,
            ICombatAttackWeaponService attackWeapon)
        {
            _accuracy = accuracy;
            _defense = defense;
            _settlement = settlement;
            _feedback = feedback;
            _queries = queries;
            _rateModifiers = rateModifiers;
            _abilityHit = abilityHit;
            _damageReflection = damageReflection;
            _attackWeapon = attackWeapon;
        }

        public void ResolveCreatureTargetRoll(void* pTarget, CNWSCreature attacker, CNWSObject targetObject,
            CNWSCreatureStats attackerStats, CNWSCombatRound pCombatRound, CNWSCombatAttackData pAttackData,
            CNWSItem weapon, SkillType weaponSkillType, SkillType abilitySkillType, AbilityDetail queuedAbility,
            int techniqueAccuracy, WeaponRollShot shot)
        {
            // If we get to this point, we are fighting a creature.  Pull the target's stats.
            var defender = CNWSCreature.FromPointer(pTarget);

            var attackType = (uint)AttackType.Melee;

            // Check whether this is a ranged weapon.
            if (weapon != null && pAttackData.m_bRangedAttack == 1 && attacker.GetRangeWeaponEquipped() == 1)
            {
                attackType = (uint)AttackType.Ranged;
            }

            Log.Write(LogGroup.Attack, "Selected attack type " + attackType + ", weapon " + (weapon == null ? "none" : weapon.GetFirstName().GetSimple(0)));

            var attackerAccuracy = _accuracy.GetAttackerAccuracy(attacker, defender, targetObject, weapon,
                queuedAbility, abilitySkillType, techniqueAccuracy, shot);
            var defenderEvasion = _defense.GetDefenderEvasion(attacker, defender, abilitySkillType);
            var accuracyModifiers = _accuracy.GetAccuracyModifiers(attackType, attacker, defender, weapon);

            var attackRoll = Random.D100(1);
            var hitChanceModifier = _defense.GetHitChanceModifier(attacker, defender, weaponSkillType,
                abilitySkillType, queuedAbility);
            var hitRate = CombatRules.CalculateHitRate(
                attackerAccuracy + accuracyModifiers,
                defenderEvasion,
                hitChanceModifier,
                _queries.GetMinimumHitRate(attacker.m_idSelf));
            // Lucky Chamber advances on every ranged attack attempt, including misses and
            // deflections. Its returned bonus is only consulted if this attempt lands.
            var autoAttackCycleCriticalRate =
                _rateModifiers.PrepareAutoAttackCycleCriticalRate(attacker.m_idSelf, weaponSkillType);
            var isHit = _abilityHit.GetAutoAttackHitResolutionOverride() ?? attackRoll <= hitRate;
            var accuracyEvasionMiss = !isHit;

            Log.Write(LogGroup.Attack, $"attackerAccuracy = {attackerAccuracy}, modifiers = {accuracyModifiers}, defenderEvasion = {defenderEvasion}");
            Log.Write(LogGroup.Attack, $"Hit Rate: {hitRate}, Roll = {attackRoll}");

            // Each weapon roll gets its own deflection attempt, including later hands
            // and accelerated attacks in the same native combat round.
            var deflectionSource = _defense.CheckDeflection(
                isHit,
                attackType,
                weaponSkillType,
                attacker,
                defender);
            var deflected = deflectionSource != DeflectionSource.None;
            if (deflected)
            {
                isHit = false;

                // Deflecting Return is a Ranged Deflection rider. Shield Deflection never triggers it.
                if (deflectionSource == DeflectionSource.Ranged)
                    _damageReflection.ApplyRangedDeflectionReflection(defender.m_idSelf, attacker.m_idSelf, weaponSkillType);
            }

            _settlement.ApplyRollResult(attacker, defender, attackerStats, pAttackData, weapon, weaponSkillType,
                autoAttackCycleCriticalRate, isHit, accuracyEvasionMiss, deflected);

            _settlement.SettleAttackRoll(attacker, defender, targetObject, pAttackData, pCombatRound, weapon,
                weaponSkillType, abilitySkillType, queuedAbility, shot, isHit, hitRate, autoAttackCycleCriticalRate);

            _feedback.SendAttackFeedback(attacker, defender, pAttackData, hitRate, weaponSkillType,
                deflectionSource);

            Log.Write(LogGroup.Attack, $"Setting pAttackData results");
            pAttackData.m_nToHitMod = DefaultToHitMod;
            pAttackData.m_nToHitRoll = DefaultToHitRoll;

            Log.Write(LogGroup.Attack, $"Finished ResolveAttackRoll");
        }
    }
}
