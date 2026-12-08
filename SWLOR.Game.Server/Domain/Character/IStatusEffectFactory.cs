using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Builds the status effects the game logic creates with values, so the logic does not name the effect classes. Each creator is
    /// <c>Create</c> plus the class name without the suffix, takes the parameters of the constructor the logic calls today and returns
    /// the effect unapplied. An effect built without values comes from <see cref="IStatusEffectApplicationService.CreateStatusEffect"/>.
    /// The content implements this (<c>StatusEffectFactory</c>); every creator is one <c>new</c>.
    /// </summary>
    public interface IStatusEffectFactory
    {
        IStatusEffect CreateAttackCycleTracker(string name, EffectIconType icon);

        IStatusEffect CreateButchersTempo(int attackPercent);

        IStatusEffect CreateCadence(int charges);

        IStatusEffect CreateCentering(int accuracyPercent);

        IStatusEffect CreateChallengeEnmity(int percent);

        IStatusEffect CreateContainmentNet(int damageAdjustmentPercent);

        IStatusEffect CreateCoveringClaws(int enmityPercentAdjustment);

        IStatusEffect CreateCriticalRateStackTracker(string name, EffectIconType icon);

        IStatusEffect CreateDamageDealtAdjustment(int damageDealtPercentAdjustment, int nameStrRef, EffectIconType icon, StatusEffectCleanseType cleanseTypes, ResistanceType resistanceType);

        IStatusEffect CreateEmbattled(int stacks, int defensePercent, int forceDefensePercent, int mobilityResistance);

        IStatusEffect CreateEnergizedFormsHaste(int haste);

        IStatusEffect CreateEvasiveCombat(int attackPercent, int evasionPercent, int enmityPercent);

        IStatusEffect CreateEvasiveFootwork(int evasionPercent);

        IStatusEffect CreateExposed(int defensePercent);

        IStatusEffect CreateFoggyMind(int activationDelaySeconds);

        IStatusEffect CreateForceErosion(int fpLossPerTick, int staminaLossPerTick);

        IStatusEffect CreateForceLensAttack(int attack);

        IStatusEffect CreateForceLensForceAttack(int forceAttack);

        IStatusEffect CreateForceWarding(int forceDefense);

        IStatusEffect CreateFragmentation(int damage, float frequency);

        IStatusEffect CreateGuardianReflexes(int guardChance);

        IStatusEffect CreateGuardiansResolve(int shieldAmount, int poolGeneration);

        IStatusEffect CreateGuardingStep(int evasionPercentAdjustment, int physicalDefensePercentAdjustment, int forceDefensePercentAdjustment);

        IStatusEffect CreateHostileAbilityForceAttack(int forceAttack);

        IStatusEffect CreateHostileAbilityPartyBuff(int damagePercent, int accuracyPercent, int nameStrRef, EffectIconType icon);

        IStatusEffect CreateInfection(int stacks);

        IInspiredStatusEffect CreateInspired(InspiredEffectData data);

        IStatusEffect CreateLimitedHaste(int hastePercent, int attackCount, SkillType skillType, EffectIconType icon, AbilityImpactSummary triggeringAbilityImpact);

        IStatusEffect CreateMeleeRepeatedTargetDamage(int stacks, EffectIconType icon);

        IStatusEffect CreateOrdinaryAttackHaste(int stacks, int hastePerStack);

        IStatusEffect CreatePredatorsMark1(int damageTakenFromSourcePercent);

        IStatusEffect CreateRangedDeflection(int deflection, EffectIconType icon);

        IStatusEffect CreateSaturationToss(int damage, float frequency);

        IStatusEffect CreateSentinelGuard(int deflection, int selfEnmityPercentAdjustment, StatType deflectionStatType);

        IStatusEffect CreateSunder(int defensePenaltyPercent);

        IStatusEffect CreateSuppression(int evasionPenaltyPercent);

        IStatusEffect CreateSustainedFire(int stacks, int maximumStacks, int damageBonus);

        IStatusEffect CreateToxicRush(int stacks, int hastePercentPerStack, int attackPercentPerStack);

        IStatusEffect CreateTwinSuns(int attempts);

        IStatusEffect CreateUnbreakable(int physicalDefensePercent);

        /// <summary>The default tick damage is <c>VenomStatusEffect.DefaultDamagePerTick</c>; a unit test pins the two together.</summary>
        IStatusEffect CreateVenom(int damageBonusPercent, int baseDamagePerTick = 8);
    }
}
