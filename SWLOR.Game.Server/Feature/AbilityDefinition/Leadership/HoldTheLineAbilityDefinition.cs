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

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Leadership
{
    public sealed class HoldTheLineAbilityDefinition : IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            HoldTheLine1(builder);

            return builder.Build();
        }

        private static void HoldTheLine1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.HoldTheLine1, PerkType.HoldTheLine)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_HoldTheLine)
                .Name("Hold the Line")
                .Level(1)
                .HasActivationDelay(1f)
                .UsesAnimation(Animation.ShieldWall)
                .UsesImmediateAuthoredAnimation()
                .HasRecastDelay(RecastGroup.Capstone, CapstoneAbility.RecastDelaySeconds)
                .SkillType(SkillType.Leadership)
                .IsAreaAbility()
                .HasImpactAction(HoldTheLine1ImpactAction)
                .HasTargetingSphere(
                    Spell.HoldTheLine1,
                    5f,
                    AbilityTargetingFlags.HelpsAllies | AbilityTargetingFlags.OriginOnSelf,
                    LeadershipCommandScaling.ApplyLeadershipCommandRadiusBonus)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementStamina(CapstoneAbility.StaminaCost);
        }

        private static void HoldTheLine1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            var radius = LeadershipCommandScaling.GetLeadershipCommandRadius(activator);
            var affected = new List<uint>();

            foreach (var friendly in SWLOR.Game.Server.Domain.Combat.AbilityTargeting.GetFriendlyTargets(activator, target, true, radius))
            {
                ApplyTemporaryHP(
                    friendly,
                    AbilityEffectScalingService.ScaleHealBySourceSocial(activator, new HealAmount(81, 4.5f), new HealAmount(99, 5.5f)),
                    CapstoneAbility.ActiveDurationSeconds);
                if (StatusEffectApplication.ApplyStatusEffect(activator, friendly, typeof(HoldTheLine1StatusEffect), CapstoneAbility.ActiveDurationSeconds))
                    Ability.PlaySuccessfulImpactVisualEffect(activator, friendly);
                ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Healing_M), friendly);
                affected.Add(friendly);
            }

            if (affected.Count > 0) CombatPoint.AddSupportCombatPoint(activator, affected, SkillType.Leadership, 3);
        }

        private static void ApplyTemporaryHP(uint target, HealAmount shield, float durationSeconds)
        {
            TemporaryHitPointEffects.ApplyFlat(
                target,
                "HOLD_THE_LINE",
                shield.ForMaxHitPoints(GetMaxHitPoints(target)),
                durationSeconds);
        }
    }
}
