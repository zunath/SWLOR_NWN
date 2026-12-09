using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;
using static SWLOR.Game.Server.Domain.Combat.CombatRules;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The melee damage taken part of <c>Combat</c>, cut from <see cref="CombatDamageTakenEffectsService"/>: the effects a landed melee
    /// hit sets off on the defender (the poison that hits the attacker back, the stamina restore and the evasion). The bodies are the
    /// originals; none of the members that stayed calls them.
    /// </summary>
    public class CombatMeleeDamageTakenEffectsService : ICombatMeleeDamageTakenEffectsService
    {
        private readonly ICombatResourcesService _resources;
        private readonly ICombatTriggeredDamageService _triggeredDamage;
        private readonly IStatService _stat;
        private readonly ITemporaryStatModifierService _temporaryStatModifier;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly IAbilityEffectScalingService _abilityEffectScaling;

        public CombatMeleeDamageTakenEffectsService(
            ICombatResourcesService resources,
            ICombatTriggeredDamageService triggeredDamage,
            IStatService stat,
            ITemporaryStatModifierService temporaryStatModifier,
            ICombatRecorderService combatRecorder,
            IAbilityEffectScalingService abilityEffectScaling)
        {
            _resources = resources;
            _triggeredDamage = triggeredDamage;
            _stat = stat;
            _temporaryStatModifier = temporaryStatModifier;
            _combatRecorder = combatRecorder;
            _abilityEffectScaling = abilityEffectScaling;
        }

        public void ApplyMeleeDamageTakenEffects(uint defender, uint attacker)
        {
            if (!GetIsObjectValid(defender) || !GetIsObjectValid(attacker))
                return;

            ApplyMeleeDamageTakenPoisonDamage(defender, attacker);

            var chance = _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenStaminaRestoreChance);
            if (chance <= 0 || Random.D100(1) > chance)
                return;

            var staminaRestore = _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenStaminaRestore);
            if (staminaRestore > 0)
            {
                _resources.RestoreStaminaFromStat(defender, StatType.MeleeDamageTakenStaminaRestore, staminaRestore);
            }

            var evasion = _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenEvasionPercentAdjustment);
            var duration = _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenEvasionDurationSeconds);
            if (evasion != 0 && duration > 0)
            {
                _temporaryStatModifier.Replace(
                    defender,
                    StatType.EvasionPercentAdjustment,
                    evasion,
                    duration,
                    StatType.MeleeDamageTakenEvasionPercentAdjustment);
            }
        }

        private void ApplyMeleeDamageTakenPoisonDamage(uint defender, uint attacker)
        {
            var chance = _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenPoisonDamageChance);
            var damage = _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenPoisonDamage);
            if (chance <= 0 || damage <= 0 || Random.D100(1) > chance)
                return;

            var scalingAbility = GetAbilityTypeFromStatPlusOne(
                _stat.GetStatAdjustment(defender, StatType.MeleeDamageTakenPoisonDamageScalingAbility));
            if (scalingAbility != AbilityType.Invalid)
            {
                damage = _abilityEffectScaling.ScaleDirectEffect(
                    damage,
                    GetAbilityScore(defender, scalingAbility),
                    source: defender);
            }

            using var recorderAttribution = _combatRecorder.BeginStatTriggerAttribution(defender, StatType.MeleeDamageTakenPoisonDamage);
            var appliedDamage = _triggeredDamage.ApplyTriggeredDamage(defender, attacker, damage, CombatDamageType.Poison);
            if (appliedDamage <= 0)
                return;

            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Poison_S), attacker);
        }
    }
}
