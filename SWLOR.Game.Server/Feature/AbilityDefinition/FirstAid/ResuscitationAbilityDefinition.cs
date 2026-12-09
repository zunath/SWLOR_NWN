using System.Collections.Generic;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.FirstAid
{
    public sealed class ResuscitationAbilityDefinition : IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            Resuscitation1(builder);
            Resuscitation2(builder);

            return builder.Build();
        }

        private static void Resuscitation1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.Resuscitation1, PerkType.Resuscitation)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_Resuscitation)
                .UsesImmediateAuthoredAnimation()
                .Name("Resuscitation I")
                .Level(1)
                .HasActivationDelay(4f)
                .UsesAnimation(Animation.LoopingGetMid)
                .PlaysSoundOnImpact("ksfx_healing")
                .HasRecastDelay(RecastGroup.Resuscitation, 60f)
                .SkillType(SkillType.FirstAid)
                .IsSingleTargetAbility()
                .IsHealingAbility()
                .RequiresTarget()
                .HasCustomValidation(ValidateRevive)
                .IsInterruptedByDamage()
                .HasImpactAction(Resuscitation1ImpactAction)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementStamina(10)
                .RequirementItem("med_supplies");
        }

        private static void Resuscitation2(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.Resuscitation2, PerkType.Resuscitation)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_Resuscitation)
                .UsesImmediateAuthoredAnimation()
                .Name("Resuscitation II")
                .Level(2)
                .HasActivationDelay(4f)
                .UsesAnimation(Animation.LoopingGetMid)
                .PlaysSoundOnImpact("ksfx_healing")
                .HasRecastDelay(RecastGroup.Resuscitation, 60f)
                .SkillType(SkillType.FirstAid)
                .IsSingleTargetAbility()
                .IsHealingAbility()
                .RequiresTarget()
                .HasCustomValidation(ValidateRevive)
                .IsInterruptedByDamage()
                .HasImpactAction(Resuscitation2ImpactAction)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementStamina(10)
                .RequirementItem("med_supplies");
        }

        private static string ValidateRevive(uint activator, uint target, int level, Location targetLocation)
        {
            var targetDenial = AbilityTargetingService.ValidateFriendlyTarget(activator, target, requireDead: true);
            return string.IsNullOrEmpty(targetDenial)
                ? ReviveRules.ValidateResuscitation(activator, target)
                : targetDenial;
        }

        private static void Resuscitation1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            if (!GetIsObjectValid(target))
                return;

            ReviveRules.RecordResuscitation(activator, target);
            var playResurrectionVisual = Ability.CaptureSuccessfulImpactVisualEffect(activator);
            ApplyEffectToObject(DurationType.Instant, EffectResurrection(), target);
            PlayerTemporaryEffects.RestoreGhostAfterRevive(target);
            if (CombatRecorder.IsRecording)
                CombatRecordDamage.RecordResurrection(target);
            FirstAidTreatmentAdjustments.ApplyTraumaMedicRiders(activator, target);
            DelayCommand(0.1f, () =>
            {
                AbilityAura.ReapplyAuraEffectsForCreature(target);
                if (GetIsObjectValid(target) && !GetIsDead(target) && GetCurrentHitPoints(target) > 0)
                    playResurrectionVisual(target);
            });
            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Raise_Dead), target);
            CombatPoint.AddReviveSupportCombatPoint(activator, target, SkillType.FirstAid);
        }

        private static void Resuscitation2ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            if (!GetIsObjectValid(target))
                return;

            ReviveRules.RecordResuscitation(activator, target);
            var playResurrectionVisual = Ability.CaptureSuccessfulImpactVisualEffect(activator);
            ApplyEffectToObject(DurationType.Instant, EffectResurrection(), target);
            PlayerTemporaryEffects.RestoreGhostAfterRevive(target);
            if (CombatRecorder.IsRecording)
                CombatRecordDamage.RecordResurrection(target);
            FirstAidTreatmentAdjustments.ApplyTraumaMedicRiders(activator, target);
            // Resurrection is not settled until after the current engine command finishes.
            // Healing in the same tick is silently discarded because the target is still dead.
            DelayCommand(0.1f, () =>
            {
                using var recorderScope = CombatRecorder.BeginAbilityFeatAttribution(activator, FeatType.Resuscitation2);
                // A revive restores a share of the target's own HP, so it stays a percent.
                AbilityEffectScaling.ApplyActivatedScaledHeal(activator, target, HealAmount.Percent(20));
                AbilityAura.ReapplyAuraEffectsForCreature(target);
                if (GetIsObjectValid(target) && !GetIsDead(target) && GetCurrentHitPoints(target) > 0)
                    playResurrectionVisual(target);
            });
            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Raise_Dead), target);
            CombatPoint.AddReviveSupportCombatPoint(activator, target, SkillType.FirstAid);
        }
    }
}
