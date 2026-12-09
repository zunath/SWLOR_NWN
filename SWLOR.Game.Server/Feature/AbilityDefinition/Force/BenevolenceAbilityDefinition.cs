using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Force
{
    public sealed class BenevolenceAbilityDefinition : IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            Benevolence1(builder);
            Benevolence2(builder);
            Benevolence3(builder);

            return builder.Build();
        }

        private static void Benevolence1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.Benevolence1, PerkType.Benevolence)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_Benevolence)
                .UsesImmediateAuthoredAnimation()
                .Name("Benevolence I")
                .Level(1)
                .HasActivationDelay(1f)
                .UsesAnimation(Animation.LoopingConjure1)
                .PlaysSoundOnImpact("ksfx_healing")
                .HasRecastDelay(RecastGroup.Benevolence, 10f)
                .SkillType(SkillType.Force)
                .IsSingleTargetAbility()
                .AllowsSelfQuickCast()
                .IsHealingAbility()
                .HasMaxRange(15f)
                .RequiresTarget()
                .HasCustomValidation((activator, target, _, _) =>
                    AbilityTargetingService.ValidateFriendlyTarget(activator, target))
                .HasImpactAction(Benevolence1ImpactAction)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementFP(3);
        }

        private static void Benevolence2(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.Benevolence2, PerkType.Benevolence)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_Benevolence)
                .UsesImmediateAuthoredAnimation()
                .Name("Benevolence II")
                .Level(2)
                .HasActivationDelay(1f)
                .UsesAnimation(Animation.LoopingConjure1)
                .PlaysSoundOnImpact("ksfx_healing")
                .HasRecastDelay(RecastGroup.Benevolence, 10f)
                .SkillType(SkillType.Force)
                .IsSingleTargetAbility()
                .AllowsSelfQuickCast()
                .IsHealingAbility()
                .HasMaxRange(15f)
                .RequiresTarget()
                .HasCustomValidation((activator, target, _, _) =>
                    AbilityTargetingService.ValidateFriendlyTarget(activator, target))
                .HasImpactAction(Benevolence2ImpactAction)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementFP(5);
        }

        private static void Benevolence3(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.Benevolence3, PerkType.Benevolence)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_Benevolence)
                .UsesImmediateAuthoredAnimation()
                .Name("Benevolence III")
                .Level(3)
                .HasActivationDelay(1f)
                .UsesAnimation(Animation.LoopingConjure1)
                .PlaysSoundOnImpact("ksfx_healing")
                .HasRecastDelay(RecastGroup.Benevolence, 10f)
                .SkillType(SkillType.Force)
                .IsSingleTargetAbility()
                .AllowsSelfQuickCast()
                .IsHealingAbility()
                .HasMaxRange(15f)
                .RequiresTarget()
                .HasCustomValidation((activator, target, _, _) =>
                    AbilityTargetingService.ValidateFriendlyTarget(activator, target))
                .HasImpactAction(Benevolence3ImpactAction)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementFP(8);
        }

        private static void Benevolence1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            ApplyBenevolence(activator, target, new HealAmount(6, 1.5f));
        }

        private static void Benevolence2ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            ApplyBenevolence(activator, target, new HealAmount(26, 2.5f));
        }

        private static void Benevolence3ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            ApplyBenevolence(activator, target, new HealAmount(63, 3.5f));
        }

        private static void ApplyBenevolence(uint activator, uint target, HealAmount heal)
        {
            var friendly = AbilityTargetingService.ResolveFriendlyTarget(activator, target);
            var targetWasBelowHalfHP = ForceControlHealingEffects.IsBelowHalfHP(friendly);
            var multiplier = friendly == activator ? 1f : 1.25f;
            var hitPointsBeforeHealing = GetCurrentHitPoints(friendly);
            AbilityEffectScaling.ApplyActivatedScaledHeal(activator, friendly, heal, multiplier: multiplier);
            if (GetCurrentHitPoints(friendly) > hitPointsBeforeHealing)
                Ability.PlaySuccessfulImpactVisualEffect(activator, friendly);
            var healed = new List<uint>(ForceControlHealingEffects.ApplyRestorativeControlPower(activator, friendly, targetWasBelowHalfHP)) { friendly };
            CombatPoint.AddSupportCombatPoint(activator, healed, SkillType.Force);
        }
    }
}
