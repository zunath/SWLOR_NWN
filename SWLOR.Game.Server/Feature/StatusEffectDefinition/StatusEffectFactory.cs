using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// The content side of <see cref="IStatusEffectFactory"/>: each creator builds the class it names with the values it is given.
    /// Holds no state and calls no service, so the container builds it before anything asks for an effect.
    /// </summary>
    public sealed class StatusEffectFactory : IStatusEffectFactory
    {
        public IStatusEffect CreateAttackCycleTracker(string name, EffectIconType icon) => new AttackCycleTrackerStatusEffect(name, icon);

        public IStatusEffect CreateButchersTempo(int attackPercent) => new ButchersTempoStatusEffect(attackPercent);

        public IStatusEffect CreateCadence(int charges) => new CadenceStatusEffect(charges);

        public IStatusEffect CreateCentering(int accuracyPercent) => new CenteringStatusEffect(accuracyPercent);

        public IStatusEffect CreateChallengeEnmity(int percent) => new ChallengeEnmityStatusEffect(percent);

        public IStatusEffect CreateContainmentNet(int damageAdjustmentPercent) => new ContainmentNetStatusEffect(damageAdjustmentPercent);

        public IStatusEffect CreateCoveringClaws(int enmityPercentAdjustment) => new CoveringClawsStatusEffect(enmityPercentAdjustment);

        public IStatusEffect CreateCriticalRateStackTracker(string name, EffectIconType icon) => new CriticalRateStackTrackerStatusEffect(name, icon);

        public IStatusEffect CreateDamageDealtAdjustment(int damageDealtPercentAdjustment, int nameStrRef, EffectIconType icon, StatusEffectCleanseType cleanseTypes, ResistanceType resistanceType) => new DamageDealtAdjustmentStatusEffect(damageDealtPercentAdjustment, nameStrRef, icon, cleanseTypes, resistanceType);

        public IStatusEffect CreateEmbattled(int stacks, int defensePercent, int forceDefensePercent, int mobilityResistance) => new EmbattledStatusEffect(stacks, defensePercent, forceDefensePercent, mobilityResistance);

        public IStatusEffect CreateEnergizedFormsHaste(int haste) => new EnergizedFormsHasteStatusEffect(haste);

        public IStatusEffect CreateEvasiveCombat(int attackPercent, int evasionPercent, int enmityPercent) => new EvasiveCombatStatusEffect(attackPercent, evasionPercent, enmityPercent);

        public IStatusEffect CreateEvasiveFootwork(int evasionPercent) => new EvasiveFootworkStatusEffect(evasionPercent);

        public IStatusEffect CreateExposed(int defensePercent) => new ExposedStatusEffect(defensePercent);

        public IStatusEffect CreateFoggyMind(int activationDelaySeconds) => new FoggyMindStatusEffect(activationDelaySeconds);

        public IStatusEffect CreateForceErosion(int fpLossPerTick, int staminaLossPerTick) => new ForceErosionStatusEffect(fpLossPerTick, staminaLossPerTick);

        public IStatusEffect CreateForceLensAttack(int attack) => new ForceLensAttackStatusEffect(attack);

        public IStatusEffect CreateForceLensForceAttack(int forceAttack) => new ForceLensForceAttackStatusEffect(forceAttack);

        public IStatusEffect CreateForceWarding(int forceDefense) => new ForceWardingStatusEffect(forceDefense);

        public IStatusEffect CreateFragmentation(int damage, float frequency) => new FragmentationStatusEffect(damage, frequency);

        public IStatusEffect CreateGuardianReflexes(int guardChance) => new GuardianReflexesStatusEffect(guardChance);

        public IStatusEffect CreateGuardiansResolve(int shieldAmount, int poolGeneration) => new GuardiansResolveStatusEffect(shieldAmount, poolGeneration);

        public IStatusEffect CreateGuardingStep(int evasionPercentAdjustment, int physicalDefensePercentAdjustment, int forceDefensePercentAdjustment) => new GuardingStepStatusEffect(evasionPercentAdjustment, physicalDefensePercentAdjustment, forceDefensePercentAdjustment);

        public IStatusEffect CreateHostileAbilityForceAttack(int forceAttack) => new HostileAbilityForceAttackStatusEffect(forceAttack);

        public IStatusEffect CreateHostileAbilityPartyBuff(int damagePercent, int accuracyPercent, int nameStrRef, EffectIconType icon) => new HostileAbilityPartyBuffStatusEffect(damagePercent, accuracyPercent, nameStrRef, icon);

        public IStatusEffect CreateInfection(int stacks) => new InfectionStatusEffect(stacks);

        public IInspiredStatusEffect CreateInspired(InspiredEffectData data) => new InspiredStatusEffect(data);

        public IStatusEffect CreateLimitedHaste(int hastePercent, int attackCount, SkillType skillType, EffectIconType icon, AbilityImpactSummary triggeringAbilityImpact) => new LimitedHasteStatusEffect(hastePercent, attackCount, skillType, icon, triggeringAbilityImpact);

        public IStatusEffect CreateMeleeRepeatedTargetDamage(int stacks, EffectIconType icon) => new MeleeRepeatedTargetDamageStatusEffect(stacks, icon);

        public IStatusEffect CreateOrdinaryAttackHaste(int stacks, int hastePerStack) => new OrdinaryAttackHasteStatusEffect(stacks, hastePerStack);

        public IStatusEffect CreatePredatorsMark1(int damageTakenFromSourcePercent) => new PredatorsMark1StatusEffect(damageTakenFromSourcePercent);

        public IStatusEffect CreateRangedDeflection(int deflection, EffectIconType icon) => new RangedDeflectionStatusEffect(deflection, icon);

        public IStatusEffect CreateSaturationToss(int damage, float frequency) => new SaturationTossStatusEffect(damage, frequency);

        public IStatusEffect CreateSentinelGuard(int deflection, int selfEnmityPercentAdjustment, StatType deflectionStatType) => new SentinelGuardStatusEffect(deflection, selfEnmityPercentAdjustment, deflectionStatType);

        public IStatusEffect CreateSunder(int defensePenaltyPercent) => new SunderStatusEffect(defensePenaltyPercent);

        public IStatusEffect CreateSuppression(int evasionPenaltyPercent) => new SuppressionStatusEffect(evasionPenaltyPercent);

        public IStatusEffect CreateSustainedFire(int stacks, int maximumStacks, int damageBonus) => new SustainedFireStatusEffect(stacks, maximumStacks, damageBonus);

        public IStatusEffect CreateToxicRush(int stacks, int hastePercentPerStack, int attackPercentPerStack) => new ToxicRushStatusEffect(stacks, hastePercentPerStack, attackPercentPerStack);

        public IStatusEffect CreateTwinSuns(int attempts) => new TwinSunsStatusEffect(attempts);

        public IStatusEffect CreateUnbreakable(int physicalDefensePercent) => new UnbreakableStatusEffect(physicalDefensePercent);

        public IStatusEffect CreateVenom(int damageBonusPercent, int baseDamagePerTick = VenomStatusEffect.DefaultDamagePerTick) => new VenomStatusEffect(damageBonusPercent, baseDamagePerTick);
    }
}
