using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Leadership
{
    public sealed class RallyingStandardAbilityDefinition : IAbilityListDefinition
    {
        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            RallyingStandard(builder, FeatType.RallyingStandard1, Spell.RallyingStandard1, "Rallying Standard I", 1);
            RallyingStandard(builder, FeatType.RallyingStandard2, Spell.RallyingStandard2, "Rallying Standard II", 2);

            return builder.Build();
        }

        private static void RallyingStandard(
            AbilityBuilder builder,
            FeatType featType,
            Spell spell,
            string name,
            int level)
        {
            builder
                .Create(featType, PerkType.RallyingStandard)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_RallyingStandard)
                .Name(name)
                .Level(level)
                .HasActivationDelay(2f)
                .UsesAnimation(Animation.FollowMe)
                .UsesImmediateAuthoredAnimation()
                .HasRecastDelay(RecastGroup.RallyingStandard, 30f)
                .SkillType(SkillType.Leadership)
                .IsAreaAbility()
                .HasImpactAction(RallyingStandardImpactAction)
                .HasTargetingSphere(
                    spell,
                    5f,
                    AbilityTargetingFlags.HelpsAllies | AbilityTargetingFlags.OriginOnSelf,
                    LeadershipCommandScaling.ApplyLeadershipCommandRadiusBonus)
                .IsCastedAbility()
                .BreaksStealth();
        }

        private static void RallyingStandardImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            if (LeadershipAbilityEffects.ToggleVanguardCommandAura(
                    activator,
                    StatType.RallyingStandardAuraLevel,
                    typeof(RallyingStandard1StatusEffect),
                    typeof(RallyingStandard2StatusEffect)))
            {
                CombatPoint.AddSupportCombatPoint(activator, AbilityAura.GetSelfAndPartyAuraRecipients(activator), SkillType.Leadership);
            }
        }
    }
}
