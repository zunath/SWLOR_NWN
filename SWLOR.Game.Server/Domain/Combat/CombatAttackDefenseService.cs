using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using AttackType = SWLOR.Game.Server.Enumeration.AttackType;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The defender's side of the native attack roll, moved from <c>Native/AttackRollDefense</c> and
    /// <c>AttackRollAccuracy.GetHitChanceModifier</c>: the defender's evasion, the hit chance adjustments, and the deflection
    /// roll a weapon hit must pass. The bodies are the originals with the services they reached through <c>GameServices</c>
    /// injected.
    /// </summary>
    public class CombatAttackDefenseService : ICombatAttackDefenseService
    {
        private readonly ICombatRatingService _rating;
        private readonly ICombatRateModifiersService _rateModifiers;
        private readonly ICombatDamageTakenService _damageTaken;
        private readonly ICombatDeflectionReactionService _deflectionReaction;
        private readonly ICombatAttackFeedbackService _feedback;
        private readonly ICombatSuppressionService _suppression;
        private readonly ICombatAbilityHitAdjustmentService _abilityHitAdjustment;
        private readonly ICombatQueuedAbilityBonusService _queuedAbilityBonus;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;

        public CombatAttackDefenseService(
            ICombatRatingService rating,
            ICombatRateModifiersService rateModifiers,
            ICombatDamageTakenService damageTaken,
            ICombatDeflectionReactionService deflectionReaction,
            ICombatAttackFeedbackService feedback,
            ICombatSuppressionService suppression,
            ICombatAbilityHitAdjustmentService abilityHitAdjustment,
            ICombatQueuedAbilityBonusService queuedAbilityBonus,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility)
        {
            _rating = rating;
            _rateModifiers = rateModifiers;
            _damageTaken = damageTaken;
            _deflectionReaction = deflectionReaction;
            _feedback = feedback;
            _suppression = suppression;
            _abilityHitAdjustment = abilityHitAdjustment;
            _queuedAbilityBonus = queuedAbilityBonus;
            _queuedWeaponAbility = queuedWeaponAbility;
        }

        public int GetDefenderEvasion(CNWSCreature attacker, CNWSCreature defender, SkillType abilitySkillType)
        {
            var defenderEvasion = _rating.GetEvasionNative(defender, abilitySkillType);
            defenderEvasion = _rateModifiers.ApplySideAttackEvasionIgnore(
                attacker.m_idSelf,
                defender.m_idSelf,
                abilitySkillType,
                defenderEvasion);
            return defenderEvasion;
        }

        public int GetHitChanceModifier(CNWSCreature attacker, CNWSCreature defender,
            SkillType weaponSkillType, SkillType abilitySkillType, AbilityDetail queuedAbility)
        {
            var queuedWeaponAbilityLongRangeHitChanceAdjustment =
                _queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, attacker.m_pcCombatRound.m_nCurrentAttack)
                    ? _suppression.GetRangedAbilityLongRangeHitChanceAdjustment(
                        attacker.m_idSelf,
                        defender.m_idSelf,
                        abilitySkillType)
                    : 0;
            var hitChanceModifier =
                _rateModifiers.GetSideAttackHitChanceAdjustment(attacker.m_idSelf, defender.m_idSelf, abilitySkillType) +
                queuedWeaponAbilityLongRangeHitChanceAdjustment +
                _abilityHitAdjustment.GetHitChanceAgainstSunderedTargetAdjustment(attacker.m_idSelf, defender.m_idSelf) +
                (queuedAbility == null ? 0 : _queuedAbilityBonus.GetQueuedWeaponAbilityActivationHitChanceAdjustment(
                    attacker.m_idSelf,
                    abilitySkillType,
                    queuedAbility)) +
                _suppression.ConsumeSuppressionRangedAttackAccuracyAdjustment(
                    attacker.m_idSelf,
                    defender.m_idSelf,
                    weaponSkillType);
            return hitChanceModifier;
        }

        public DeflectionSource CheckDeflection(
            bool isHit,
            uint attackType,
            SkillType weaponSkillType,
            CNWSCreature attacker,
            CNWSCreature defender)
        {
            if (!isHit ||
                weaponSkillType == SkillType.Invalid ||
                !_damageTaken.IsHostileAttackSource(defender.m_idSelf, attacker.m_idSelf) ||
                _queuedWeaponAbility.HasQueuedWeaponAbility(attacker.m_idSelf, weaponSkillType, attacker.m_pcCombatRound.m_nCurrentAttack))
                return DeflectionSource.None;

            var (source, deflectChance) = GetDeflectionChance(defender, attackType);
            if (deflectChance <= 0)
                return DeflectionSource.None;

            var deflectRoll = Random.D100(1);
            var deflected = deflectRoll <= deflectChance;
            if (deflected)
            {
                _deflectionReaction.ApplyDeflectionEffectsNative(defender, source);

                var deflectionName = CombatRules.GetDeflectionResultName(source);
                attacker.SendFeedbackString(new CExoString(_feedback.BuildDeflectionFeedback(attacker.m_idSelf, attacker, defender, deflectionName)));
                defender.SendFeedbackString(new CExoString(_feedback.BuildDeflectionFeedback(defender.m_idSelf, attacker, defender, deflectionName)));
            }

            Log.Write(LogGroup.Attack, $"Deflect roll: {deflectRoll}, Chance: {deflectChance}, Hit: {!deflected}");

            return deflected ? source : DeflectionSource.None;
        }

        private (DeflectionSource Source, int Chance) GetDeflectionChance(CNWSCreature defender, uint attackType)
        {
            var shieldDeflection = _rating.GetShieldDeflectionChanceNative(defender);
            if (shieldDeflection > 0)
                return (DeflectionSource.Shield, shieldDeflection);

            if (attackType == (uint)AttackType.Ranged)
            {
                var rangedDeflection = _rating.GetRangedDeflectionChanceNative(defender);
                return rangedDeflection > 0
                    ? (DeflectionSource.Ranged, rangedDeflection)
                    : (DeflectionSource.None, 0);
            }

            var meleeDeflection = _rating.GetMeleeDeflectionChanceNative(defender);
            if (meleeDeflection > 0)
                return (DeflectionSource.Melee, meleeDeflection);

            return (DeflectionSource.None, 0);
        }
    }
}
