using System.Collections.Generic;
using System.Linq;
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

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Leadership
{
    public sealed class CleanseOrderAbilityDefinition : IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            CleanseOrder1(builder);
            CleanseOrder2(builder);

            return builder.Build();
        }

        private static void CleanseOrder1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.CleanseOrder1, PerkType.CleanseOrder)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_CleanseOrder)
                .Name("Cleanse Order I")
                .Level(1)
                .HasActivationDelay(1f)
                .UsesAnimation(Animation.FireForgetSalute)
                .UsesImmediateAuthoredAnimation()
                .HasRecastDelay(RecastGroup.CleanseOrder, 45f)
                .SkillType(SkillType.Leadership)
                .IsAreaAbility()
                .HasImpactAction(CleanseOrder1ImpactAction)
                .HasTargetingSphere(
                    Spell.CleanseOrder1,
                    5f,
                    AbilityTargetingFlags.HelpsAllies | AbilityTargetingFlags.OriginOnSelf,
                    LeadershipCommandScaling.ApplyLeadershipCommandRadiusBonus)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementStamina(6);
        }

        private static void CleanseOrder2(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.CleanseOrder2, PerkType.CleanseOrder)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_CleanseOrder)
                .Name("Cleanse Order II")
                .Level(2)
                .HasActivationDelay(1f)
                .UsesAnimation(Animation.FireForgetSalute)
                .UsesImmediateAuthoredAnimation()
                .HasRecastDelay(RecastGroup.CleanseOrder, 45f)
                .SkillType(SkillType.Leadership)
                .IsAreaAbility()
                .HasImpactAction(CleanseOrder2ImpactAction)
                .HasTargetingSphere(
                    Spell.CleanseOrder2,
                    5f,
                    AbilityTargetingFlags.HelpsAllies | AbilityTargetingFlags.OriginOnSelf,
                    LeadershipCommandScaling.ApplyLeadershipCommandRadiusBonus)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementStamina(9);
        }

        private static void CleanseOrder1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            var radius = LeadershipCommandScaling.GetLeadershipCommandRadius(activator);
            var duration = LeadershipAbilityEffects.ApplyFieldStewardCommandDurationBonus(activator, 30f);
            var affected = new List<uint>();

            foreach (var friendly in SWLOR.Game.Server.Domain.Combat.AbilityTargeting.GetFriendlyTargets(activator, target, true, radius))
            {
                StatusEffect.RemoveFirstCleanseableStatusEffect(friendly, StatusEffectCleanseType.TreatmentKit2, false);
                ApplyCommandAndTemporaryHP(
                    activator,
                    friendly,
                    new CleanseOrder1StatusEffect(),
                    AbilityEffectScalingService.ScaleHealBySourceSocial(activator, new HealAmount(19, 1.5f), new HealAmount(25, 2f)),
                    duration);
                LeadershipAbilityEffects.ApplyTriageProtocol(activator, friendly, duration);
                ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Remove_Condition), friendly);
                affected.Add(friendly);
            }

            var bolstered = LeadershipAbilityEffects.ApplyBolsterResolve(activator, duration);

            if (affected.Count > 0) CombatPoint.AddSupportCombatPoint(activator, affected.Concat(bolstered), SkillType.Leadership, 2);
        }

        private static void CleanseOrder2ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            var radius = LeadershipCommandScaling.GetLeadershipCommandRadius(activator);
            var duration = LeadershipAbilityEffects.ApplyFieldStewardCommandDurationBonus(activator, 30f);
            var affected = new List<uint>();

            foreach (var friendly in AbilityTargeting.GetFriendlyTargets(activator, target, true, radius))
            {
                StatusEffect.RemoveFirstCleanseableStatusEffect(friendly, StatusEffectCleanseType.Purify, false);
                ApplyCommandAndTemporaryHP(
                    activator,
                    friendly,
                    new CleanseOrder2StatusEffect(),
                    AbilityEffectScalingService.ScaleHealBySourceSocial(activator, new HealAmount(54, 3f), new HealAmount(68, 3.75f)),
                    duration);
                LeadershipAbilityEffects.ApplyTriageProtocol(activator, friendly, duration);
                ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Remove_Condition), friendly);
                affected.Add(friendly);
            }

            var bolstered = LeadershipAbilityEffects.ApplyBolsterResolve(activator, duration);

            if (affected.Count > 0) CombatPoint.AddSupportCombatPoint(activator, affected.Concat(bolstered), SkillType.Leadership, 2);
        }

        private static void ApplyCommandAndTemporaryHP(
            uint source,
            uint target,
            IStatusEffect commandMarker,
            HealAmount shield,
            float durationSeconds)
        {
            if (!StatusEffectApplication.ApplyStatusEffect(source, target, commandMarker, durationSeconds))
                return;

            Ability.PlaySuccessfulImpactVisualEffect(source, target);
            TemporaryHitPointEffects.ApplyFlatOwned(
                target,
                CleanseOrder1StatusEffect.TemporaryHitPointEffectKey,
                shield.ForMaxHitPoints(GetMaxHitPoints(target)),
                durationSeconds,
                commandMarker.Id);
        }
    }
}
