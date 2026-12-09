using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The Heavy Vibroblade riders of an ability activation, cut from <see cref="CombatAbilityWeaponActivationService"/>, which calls
    /// <see cref="ApplyHeavyVibrobladeActivatedEffects"/> for a Heavy Vibroblade ability: the next auto-attack damage bonus and
    /// Guardian's Resolve, the shield that follows its temporary hit point pool. The bodies are the originals; the part holds no state.
    /// </summary>
    public class CombatHeavyVibrobladeActivationService : ICombatHeavyVibrobladeActivationService
    {
        private readonly ICombatQueriesService _queries;
        private readonly ICombatResourcesService _resources;
        private readonly IStatService _stat;
        private readonly IStatusEffectApplicationService _statusEffectApplication;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatAbilityOffenseEffectsService _offenseEffects;
        private readonly ITemporaryHitPointEffectsService _temporaryHitPointEffects;

        public CombatHeavyVibrobladeActivationService(
            ICombatQueriesService queries,
            ICombatResourcesService resources,
            IStatService stat,
            IStatusEffectApplicationService statusEffectApplication,
            ICombatRecorderService combatRecorder,
            ICombatAbilityOffenseEffectsService offenseEffects,
            ITemporaryHitPointEffectsService temporaryHitPointEffects)
        {
            _queries = queries;
            _resources = resources;
            _stat = stat;
            _statusEffectApplication = statusEffectApplication;
            _combatRecorder = combatRecorder;
            _offenseEffects = offenseEffects;
            _temporaryHitPointEffects = temporaryHitPointEffects;
        }

        private void ApplyGuardiansResolve(uint activator)
        {
            var shieldPercent = _stat.GetStatAdjustment(activator, StatType.HeavyVibrobladeDefenseGuardiansResolveShieldPercent);
            var duration = _stat.GetStatAdjustment(activator, StatType.HeavyVibrobladeDefenseGuardiansResolveDurationSeconds);
            var cooldown = _stat.GetStatAdjustment(activator, StatType.HeavyVibrobladeDefenseGuardiansResolveCooldownSeconds);
            if (shieldPercent <= 0 || duration <= 0 || !_resources.TryUseStatTrigger(activator, StatType.HeavyVibrobladeDefenseGuardiansResolveShieldPercent, cooldown))
                return;

            // The pool can be smaller than requested under the temporary HP cap or at the engine's HP limit.
            using var recorderAttribution = _combatRecorder.BeginStatTriggerAttribution(
                activator, StatType.HeavyVibrobladeDefenseGuardiansResolveShieldPercent);
            var shieldAmount = _temporaryHitPointEffects.ApplyFlat(
                activator,
                TemporaryHitPointEffectKey.GuardiansResolve,
                GameMath.PercentOf(GetMaxHitPoints(activator), shieldPercent),
                duration);
            if (shieldAmount <= 0)
                return;

            var poolGeneration = TemporaryHitPointEffectsService.GetGrantGeneration(activator, TemporaryHitPointEffectKey.GuardiansResolve);
            _statusEffectApplication.ApplyStatusEffect(activator, activator, _statusEffectApplication.CreateGuardiansResolve(shieldAmount, poolGeneration), duration);
        }

        public void ApplyHeavyVibrobladeActivatedEffects(
            uint activator,
            uint target,
            AbilityDetail ability)
        {
            if (_queries.AbilityMatchesAnyPerkTypeStat(
                    activator,
                    ability,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageTriggerPrimaryPerkType,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageTriggerSecondaryPerkType,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageTriggerTertiaryPerkType,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageTriggerQuaternaryPerkType,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageTriggerQuinaryPerkType,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageTriggerSenaryPerkType))
            {
                _offenseEffects.ApplyNextAutoAttackDamageBonus(
                    activator,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageBonus,
                    StatType.HeavyVibrobladeDefenseAbilityNextAutoAttackDamageDurationSeconds);
            }

            if (_queries.AbilityMatchesAnyPerkTypeStat(
                    activator,
                    ability,
                    StatType.HeavyVibrobladeDefenseGuardiansResolveTriggerPrimaryPerkType,
                    StatType.HeavyVibrobladeDefenseGuardiansResolveTriggerSecondaryPerkType,
                    StatType.HeavyVibrobladeDefenseGuardiansResolveTriggerTertiaryPerkType,
                    StatType.HeavyVibrobladeDefenseGuardiansResolveTriggerQuaternaryPerkType))
            {
                ApplyGuardiansResolve(activator);
            }

        }
    }
}
