using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The late damage stages of an ability hit (a part of the ability split, Readmes/MaintainabilityRefactorAbilitySplit.md).
    /// The player and NPC damage formulas of <see cref="IAbilityDamageStageService"/> ran the same stages after the damage-dealt
    /// modifiers, word for word; they are one method here (<see cref="ApplyIncomingDamageStages"/>), which both formulas call at
    /// the same point. The unscaled damage formula moved here from <see cref="IAbilityDamageInputService"/> unchanged, with its
    /// calls into the combat services. Calls into other services sit behind <c>protected virtual</c> methods whose bodies are
    /// the original calls, so a unit test can answer them.
    /// </summary>
    public class AbilityIncomingDamageService : IAbilityIncomingDamageService
    {
        private readonly IAbilityImpactState _impactState;
        private readonly ICombatDamageModifiersService _damageModifiers;
        private readonly ICombatAbilityMagnitudeService _magnitude;
        private readonly ICombatDamageReflectionService _damageReflection;
        private readonly ICombatDamageTakenService _damageTaken;
        private readonly IResistanceService _resistance;

        public AbilityIncomingDamageService(
            IAbilityImpactState impactState,
            ICombatDamageModifiersService damageModifiers,
            ICombatAbilityMagnitudeService magnitude,
            ICombatDamageReflectionService damageReflection,
            ICombatDamageTakenService damageTaken,
            IResistanceService resistance)
        {
            _impactState = impactState;
            _damageModifiers = damageModifiers;
            _magnitude = magnitude;
            _damageReflection = damageReflection;
            _damageTaken = damageTaken;
            _resistance = resistance;
        }

        private bool HasCombatImpactDamage(int baseDamage, int capturedDamageBonus, bool usesWeaponDamage)
        {
            return baseDamage > 0 || capturedDamageBonus > 0 || usesWeaponDamage;
        }

        public int CalculateUnscaledCombatImpactDamage(
            uint activator,
            uint target,
            SkillType skillType,
            int baseDamage,
            CombatDamageType damageType,
            int abilityDamagePercentAdjustment = 0,
            int lowHPAbilityDamagePercentAdjustment = 0)
        {
            var trackedImpact = _impactState.GetTrackedAbilityImpact(activator);
            if (!HasCombatImpactDamage(baseDamage, trackedImpact?.NextAbilityDamageBonus ?? 0, false))
                return 0;

            var damage = baseDamage + (trackedImpact?.NextAbilityDamageBonus ?? 0);
            damage = ApplyDamageDealtModifiers(
                activator,
                target,
                damage,
                skillType,
                damageType,
                isAbilityDamage: true,
                canApplyRandomFlatBonuses: true,
                isLandedAttack: true,
                ability: trackedImpact?.Ability,
                targetStatusDamagePercentAdjustment: out var targetStatusDamageAdjustment,
                abilityDamagePercentAdjustment,
                lowHPAbilityDamagePercentAdjustment);
            damage = _magnitude.ApplyCombatReadinessToActivatedAbilityMagnitude(activator, damage);
            ApplyIncomingPhysicalToForceConversion(activator, target, damageType, ref damage, targetStatusDamageAdjustment);
            damage = ApplyTypedLeadershipDamageTakenModifier(target, damage, damageType);
            damage = _resistance.ApplyResistanceToDamage(target, damageType, damage);
            damage = ApplyDamageTakenModifiers(
                target,
                damage,
                activator,
                damageType,
                targetStatusDamagePercentAdjustment: targetStatusDamageAdjustment,
                typedLeadershipReductionAlreadyApplied: true);

            return damage;
        }

        public int ApplyIncomingDamageStages(
            uint activator,
            uint target,
            CombatDamageType damageType,
            int calculatedDamage,
            int targetStatusDamageAdjustment)
        {
            calculatedDamage = _magnitude.ApplyCombatReadinessToActivatedAbilityMagnitude(activator, calculatedDamage);
            if (_impactState.GetWeaponImpactProfile(activator) is { VolleyCount: > 1 } partition)
                calculatedDamage = WeaponImpactDamagePartition.Partition(calculatedDamage, partition.VolleyIndex, partition.VolleyCount);
            // Saber Ward / Aegis Eternal: re-type a share of an incoming physical hit into a real Force
            // instance (mitigated by Force resistance, shown as Force) before physical resistance.
            ApplyIncomingPhysicalToForceConversion(activator, target, damageType, ref calculatedDamage, targetStatusDamageAdjustment);
            // Conversion must split first so each portion receives only its own typed Leadership channel.
            calculatedDamage = ApplyTypedLeadershipDamageTakenModifier(target, calculatedDamage, damageType);
            calculatedDamage = _resistance.ApplyResistanceToDamage(target, damageType, calculatedDamage);
            calculatedDamage = ApplyDamageTakenModifiers(
                target,
                calculatedDamage,
                activator,
                damageType,
                targetStatusDamagePercentAdjustment: targetStatusDamageAdjustment,
                typedLeadershipReductionAlreadyApplied: true);
            return calculatedDamage;
        }

        protected virtual int ApplyDamageDealtModifiers(uint attacker, uint defender, int damage, SkillType skillType, CombatDamageType damageType, bool isAbilityDamage, bool canApplyRandomFlatBonuses, bool isLandedAttack, AbilityDetail ability, out int targetStatusDamagePercentAdjustment, int abilityDamagePercentAdjustment, int lowHPAbilityDamagePercentAdjustment) =>
            _damageModifiers.ApplyDamageDealtModifiers(attacker, defender, damage, skillType, damageType, isAbilityDamage, canApplyRandomFlatBonuses, isLandedAttack, ability, out targetStatusDamagePercentAdjustment, abilityDamagePercentAdjustment, lowHPAbilityDamagePercentAdjustment);

        protected virtual int ApplyIncomingPhysicalToForceConversion(uint attacker, uint defender, CombatDamageType damageType, ref int physicalDamage, int targetStatusDamagePercentAdjustment) =>
            _damageReflection.ApplyIncomingPhysicalToForceConversion(attacker, defender, damageType, ref physicalDamage, targetStatusDamagePercentAdjustment);

        protected virtual int ApplyTypedLeadershipDamageTakenModifier(uint defender, int damage, CombatDamageType damageType) => _damageTaken.ApplyTypedLeadershipDamageTakenModifier(defender, damage, damageType);

        protected virtual int ApplyDamageTakenModifiers(uint defender, int damage, uint attacker, CombatDamageType damageType, int targetStatusDamagePercentAdjustment, bool typedLeadershipReductionAlreadyApplied) =>
            _damageTaken.ApplyDamageTakenModifiers(defender, damage, attacker, damageType, targetStatusDamagePercentAdjustment: targetStatusDamagePercentAdjustment, typedLeadershipReductionAlreadyApplied: typedLeadershipReductionAlreadyApplied);
    }
}
