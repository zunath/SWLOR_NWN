using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Force
{
    public sealed class CreepingTerrorAbilityDefinition : IAbilityListDefinition
    {
        private const float StandardFieldRadius = 5f;
        private const float LargeFieldRadius = 8f;
        private const float FieldRange = 15f;
        private const float PulseIntervalSeconds = 3f;
        private const int HobbleRefreshDurationSeconds = 30;
        private const int CreepingTerror1Damage = 10;
        private const int CreepingTerror2Damage = 14;
        private const int CreepingTerror3Damage = 18;
        private const float CreepingTerror1DurationSeconds = 30f;
        private const float CreepingTerror2DurationSeconds = 30f;
        private const float CreepingTerror3DurationSeconds = 30f;
        private const AreaOfEffect StandardFieldAreaOfEffect = AreaOfEffect.CreepingTerrorTentacles;
        private const AreaOfEffect LargeFieldAreaOfEffect = AreaOfEffect.CreepingTerrorLargeTentacles;

        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            CreepingTerror1(builder);
            CreepingTerror2(builder);
            CreepingTerror3(builder);

            return builder.Build();
        }

        private static void CreepingTerror1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.CreepingTerror1, PerkType.CreepingTerror)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_CreepingTerror)
                .UsesImmediateAuthoredAnimation()
                .Name("Creeping Terror I")
                .Level(1)
                .HasActivationDelay(1f)
                .HasRecastDelay(RecastGroup.CreepingTerror, 32f)
                .SkillType(SkillType.Force)
                .CombatImpactDamageAbility(AbilityType.Willpower)
                .UsesImpactAnimation(Animation.CastOutAnimation)
                .PlaysSoundOnImpact("ksfx_frc_fear")
                .IsAreaAbility()
                .HasMaxRange(FieldRange)
                .HasCustomValidation(ValidateTargetingRange)
                .HasImpactAction(CreepingTerror1ImpactAction)
                .HasTargetingSphere(
                    Spell.CreepingTerror1,
                    StandardFieldRadius,
                    AbilityTargetingFlags.HarmsEnemies)
                .IsCastedAbility()
                .IsHostileAbility()
                .TriggersDarkForceConversion()
                .BreaksStealth()
                .RequirementFP(4);
        }

        private static void CreepingTerror2(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.CreepingTerror2, PerkType.CreepingTerror)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_CreepingTerror)
                .UsesImmediateAuthoredAnimation()
                .Name("Creeping Terror II")
                .Level(2)
                .HasActivationDelay(1f)
                .HasRecastDelay(RecastGroup.CreepingTerror, 32f)
                .SkillType(SkillType.Force)
                .CombatImpactDamageAbility(AbilityType.Willpower)
                .UsesImpactAnimation(Animation.CastOutAnimation)
                .PlaysSoundOnImpact("ksfx_frc_fear")
                .IsAreaAbility()
                .HasMaxRange(FieldRange)
                .HasCustomValidation(ValidateTargetingRange)
                .HasImpactAction(CreepingTerror2ImpactAction)
                .HasTargetingSphere(
                    Spell.CreepingTerror2,
                    StandardFieldRadius,
                    AbilityTargetingFlags.HarmsEnemies)
                .IsCastedAbility()
                .IsHostileAbility()
                .TriggersDarkForceConversion()
                .BreaksStealth()
                .RequirementFP(6);
        }

        private static void CreepingTerror3(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.CreepingTerror3, PerkType.CreepingTerror)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_CreepingTerror)
                .UsesImmediateAuthoredAnimation()
                .Name("Creeping Terror III")
                .Level(3)
                .HasActivationDelay(1.5f)
                .HasRecastDelay(RecastGroup.CreepingTerror, 32f)
                .SkillType(SkillType.Force)
                .CombatImpactDamageAbility(AbilityType.Willpower)
                .UsesImpactAnimation(Animation.CastOutAnimation)
                .PlaysSoundOnImpact("ksfx_frc_fear")
                .IsAreaAbility()
                .HasMaxRange(FieldRange)
                .HasCustomValidation(ValidateTargetingRange)
                .HasImpactAction(CreepingTerror3ImpactAction)
                .HasTargetingSphere(
                    Spell.CreepingTerror3,
                    LargeFieldRadius,
                    AbilityTargetingFlags.HarmsEnemies)
                .IsCastedAbility()
                .IsHostileAbility()
                .TriggersDarkForceConversion()
                .BreaksStealth()
                .RequirementFP(10);
        }

        private static void CreepingTerror1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            CreateCreepingTerrorField(
                activator,
                target,
                targetLocation,
                CreepingTerror1Damage,
                CreepingTerror1DurationSeconds,
                StandardFieldRadius,
                StandardFieldAreaOfEffect);
        }

        private static void CreepingTerror2ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            CreateCreepingTerrorField(
                activator,
                target,
                targetLocation,
                CreepingTerror2Damage,
                CreepingTerror2DurationSeconds,
                StandardFieldRadius,
                StandardFieldAreaOfEffect);
        }

        private static void CreepingTerror3ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            CreateCreepingTerrorField(
                activator,
                target,
                targetLocation,
                CreepingTerror3Damage,
                CreepingTerror3DurationSeconds,
                LargeFieldRadius,
                LargeFieldAreaOfEffect);
        }

        private static string ValidateTargetingRange(uint activator, uint target, int effectivePerkLevel, Location targetLocation)
        {
            var location = AbilityTargetingService.ResolveImpactLocation(activator, target, targetLocation);
            if (GetDistanceBetweenLocations(GetLocation(activator), location) <= FieldRange)
                return string.Empty;

            return $"You are out of range. This ability has a range of {FieldRange} meters.";
        }

        private static void CreateCreepingTerrorField(
            uint activator,
            uint target,
            Location targetLocation,
            int baseDamage,
            float durationSeconds,
            float radius,
            AreaOfEffect areaOfEffect)
        {
            var location = AbilityTargetingService.ResolveImpactLocation(activator, target, targetLocation);
            var scaledPulseDamage = AbilityEffectScaling.ScaleDirectEffect(
                baseDamage,
                GetAbilityScore(activator, AbilityType.Willpower),
                source: activator);
            AbilityAreaEffects.CreatePersistentSphereIndicator(
                activator,
                location,
                radius,
                durationSeconds,
                true);
            ApplyEffectAtLocation(DurationType.Temporary, EffectAreaOfEffect(areaOfEffect), location, durationSeconds);

            var applyPulse = AbilityRepeatedImpact.CaptureRepeatedAbilityImpact(activator,
                () => ApplyCreepingTerrorPulse(activator, location, scaledPulseDamage, radius),
                baseDamage: scaledPulseDamage);

            CombatAreaPulses.SchedulePulses(
                activator,
                location,
                durationSeconds,
                PulseIntervalSeconds,
                false,
                _ => applyPulse());
        }

        private static void ApplyCreepingTerrorPulse(uint activator, Location location, int scaledPulseDamage, float radius)
        {
            foreach (var hostile in CombatAreaPulses.GetHostileCreatures(activator, location, radius))
            {
                ApplyCreepingTerrorDamage(activator, hostile, scaledPulseDamage);
            }
        }

        private static void ApplyCreepingTerrorDamage(uint activator, uint target, int scaledPulseDamage)
        {
            var damage = AbilityHostileImpact.ApplyCapturedAbilityDamageBonus(activator, scaledPulseDamage);
            damage = Resistance.ApplyResistanceToDamage(target, ResistanceType.Disruption, damage);
            damage = GameServices.CombatDamageTaken.ApplyDamageOverTimeTakenModifiers(target, damage, CombatDamageType.Force, out var targetStatusDamageAdjustment);
            damage = GameServices.CombatDamageTaken.ApplyDamageTakenModifiers(target, damage, activator, CombatDamageType.Force,
                deliveryType: CombatDamageDeliveryType.DamageOverTime,
                targetStatusDamagePercentAdjustment: targetStatusDamageAdjustment);
            if (damage < 0)
                damage = 0;

            AbilityHostileImpact.ApplyHostileCombatImpact(
                activator,
                target,
                SkillType.Force,
                damage,
                CombatDamageType.Force,
                statusEffect: typeof(HobbleStatusEffect),
                duration: HobbleRefreshDurationSeconds,
                awardsCombatPoints: false);
        }
    }
}
