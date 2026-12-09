using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.Force
{
    public sealed class ForceSanctuaryAbilityDefinition : IAbilityListDefinition
    {
        private const float RadiusMeters = 4f;
        private const float DurationSeconds = 30f;
        private const VisualEffect AllyPulseVisualEffect = VisualEffect.Vfx_Imp_Holy_Aid;
        private const VisualEffect AreaMarkerVisualEffect = VisualEffect.Dur_Sanctuary;
        private const float AreaMarkerVisualEffectScale = 2f;

        public Dictionary<FeatType, AbilityDetail> BuildAbilities()
        {
            var builder = new AbilityBuilder();

            ForceSanctuary1(builder);

            return builder.Build();
        }

        private static void ForceSanctuary1(AbilityBuilder builder)
        {
            builder
                .Create(FeatType.ForceSanctuary1, PerkType.ForceSanctuary)
                .DisplaysVisualEffectOnSuccessfulImpact(VisualEffect.Vfx_Ability_ForceSanctuary)
                .UsesImmediateAuthoredAnimation()
                .Name("Force Sanctuary")
                .Level(1)
                .HasActivationDelay(1.5f)
                .UsesAnimation(Animation.LoopingConjure1)
                .PlaysSoundOnImpact("ksfx_frc_armor")
                .HasRecastDelay(RecastGroup.ForceSanctuary, 45f)
                .SkillType(SkillType.Force)
                .IsAreaAbility()
                .HasImpactAction(ForceSanctuary1ImpactAction)
                .HasTargetingSphere(
                    Spell.ForceSanctuary1,
                    RadiusMeters,
                    AbilityTargetingFlags.HelpsAllies)
                .IsCastedAbility()
                .BreaksStealth()
                .RequirementFP(7);
        }

        private static void ForceSanctuary1ImpactAction(uint activator, uint target, int level, Location targetLocation)
        {
            var location = AbilityTargetingService.ResolveImpactLocation(activator, target, targetLocation);
            var credited = new HashSet<uint>();

            var pulseReceipts = new Dictionary<float, Action<uint>>();
            Action<uint> ReceiptForPulse(float delay)
            {
                if (!pulseReceipts.TryGetValue(delay, out var receipt))
                {
                    receipt = Ability.CaptureSuccessfulImpactVisualEffect(activator);
                    pulseReceipts.Add(delay, receipt);
                }
                return receipt;
            }

            AbilityAreaEffects.ScheduleFriendlyZoneStatus(
                activator,
                location,
                RadiusMeters,
                DurationSeconds,
                typeof(ForceSanctuary1StatusEffect),
                AllyPulseVisualEffect,
                areaMarkerVisualEffect: AreaMarkerVisualEffect,
                areaMarkerVisualEffectScale: AreaMarkerVisualEffectScale,
                pulseVisualEffects: ReceiptForPulse,
                feat: FeatType.ForceSanctuary1);

            AbilityAreaEffects.ScheduleFriendlyZoneHealing(
                activator,
                location,
                RadiusMeters,
                DurationSeconds,
                new HealAmount(9, 0.5f),
                null,
                VisualEffect.None,
                onHealed: (friendly, targetWasBelowHalfHP) =>
                {
                    var healed = new List<uint>(ForceControlHealingEffects.ApplyRestorativeControlPower(
                        activator,
                        friendly,
                        targetWasBelowHalfHP)) { friendly };
                    CombatPoint.AddSupportCombatPoint(activator, healed, SkillType.Force, alreadyCredited: credited);
                },
                pulseVisualEffects: ReceiptForPulse,
                feat: FeatType.ForceSanctuary1);
        }
    }
}
