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

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Force
{
    public sealed class LastStandOfTheLightAbilityDefinition : IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            LastStandOfTheLight1(builder);

            return builder.Build();
        }

        private static void LastStandOfTheLight1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.LastStandOfTheLight1, PerkType.LastStandOfTheLight)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_LastStandOfTheLight)
                .UsesImmediateAuthoredAnimation()
                .Name("Last Stand of the Light")
                .Level(1)
                .HasActivationDelay(1.5f)
                .UsesAnimation(Animation.LoopingConjure1)
                .PlaysSoundOnImpact("ksfx_frc_armor")
                .HasRecastDelay(RecastGroup.Capstone, CapstoneAbility.RecastDelaySeconds)
                .SkillType(SkillType.Force)
                .IsSingleTargetAbility()
                .AllowsSelfQuickCast()
                .HasMaxRange(15f)
                .RequiresTarget()
                .HasCustomValidation((activator, target, _, _) =>
                    AbilityTargetingService.ValidateFriendlyTarget(activator, target))
                .HasImpactAction(LastStandOfTheLight1ImpactAction)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementFP(CapstoneAbility.ForceCost);
        }

        private static void LastStandOfTheLight1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            var friendly = AbilityTargetingService.ResolveFriendlyTarget(activator, target);
            if (StatusEffectApplication.ApplyStatusEffect(activator, friendly, typeof(LastStandOfTheLight1StatusEffect), CapstoneAbility.ActiveDurationSeconds))
                Ability.PlaySuccessfulImpactVisualEffect(activator, friendly);
            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Ac_Bonus), friendly);
        }
    }
}
