using SWLOR.Game.Server.Core;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Feature.AbilityDefinition.HeavyVibroblade
{
    public abstract class HeavyVibrobladeActiveAbilityDefinitionBase
    {
        protected static bool ToggleSelfStatus(uint activator, Type type)
        {
            if (!StatusEffect.HasStatusEffect(activator, type))
                return true;

            StatusEffect.RemoveStatusEffect(activator, type, false);
            StatusEffectApplication.SendStanceDeactivationNotice(activator, type);
            if (CombatRecorder.IsRecording)
                CombatRecordAbility.NoteToggleDeactivated(activator);
            return false;
        }

        protected static void ApplySelfStatus(uint activator, Type type)
        {
            StatusEffectApplication.ReplaceStances(activator, type);
            if (StatusEffectApplication.ApplyStatusEffect(activator, activator, type, 0f))
                Ability.PlaySuccessfulImpactVisualEffect(activator, activator);
        }

        protected static int SoulStrikeImpact(uint activator, uint target, Location targetLocation, int damageBonus, int healingPercent)
        {
            using var damageDerivedHealing = GameServices.CombatResources.BeginDamageDerivedHealing(activator, target);
            var damage = Ability.ApplyCombatImpact(activator, target, targetLocation, SkillType.HeavyVibroblade, damageBonus, 0, null, false);
            if (damage > 0)
            {
                ApplyEssenceHunter(activator, target);
            }

            HealFromDamage(activator, damage, healingPercent);
            return damage;
        }

        protected static void ApplyEssenceHunter(uint activator, uint target)
        {
            if (!GetIsObjectValid(target) ||
                Stat.GetStatAdjustment(activator, StatType.HeavyVibrobladeOffenseEssenceHunter) <= 0)
            {
                return;
            }

            StatusEffectApplication.ApplyStatusEffect(activator, target, typeof(EssenceDrainStatusEffect), 30f);
        }

        protected static void HealFromDamage(uint target, int damage, int healingPercent)
        {
            var amount = GameServices.CombatResources.ApplyDamageDerivedHealing(
                target,
                damage,
                healingPercent,
                isActivatedHealing: true);
            if (amount > 0)
                ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Vfx_Imp_Negative_Energy), target);
        }

        // The hit point cost is the HeavyVibrobladeHitPointCost content singleton's; the definitions reach it through these
        // until they are converted.
        protected static void SacrificeHitPoints(uint activator, int percent) =>
            GameServices.HeavyVibrobladeHitPointCost.SacrificeHitPoints(activator, percent);

        protected static void SacrificeHitPoints(uint activator, int basePercent, int minimumPercent) =>
            GameServices.HeavyVibrobladeHitPointCost.SacrificeHitPoints(activator, basePercent, minimumPercent);

        protected static string ValidateCanSpendHitPoints(uint activator) =>
            HeavyVibrobladeHitPointCost.ValidateCanSpendHitPoints(activator);

        protected static int GetHitPointCostPercent(uint activator, int basePercent, int minimumPercent) =>
            HeavyVibrobladeHitPointCost.GetHitPointCostPercent(activator, basePercent, minimumPercent);

        protected static void ApplyStatusToNearbyParty(
            uint activator,
            Type type,
            float duration,
            bool includeSelf,
            VisualEffect visualEffect = VisualEffect.None)
        {
            if (includeSelf)
            {
                if (StatusEffectApplication.ApplyStatusEffect(activator, activator, type, duration))
                    Ability.PlaySuccessfulImpactVisualEffect(activator, activator);
                ApplyVisualEffect(activator, visualEffect);
            }

            var location = GetLocation(activator);
            foreach (var creature in ObjectSnapshot.InShape(Shape.Sphere, 5f, location, true))
            {
                if (!GetIsObjectValid(creature))
                    continue;

                if (creature != activator && Party.IsInParty(activator, creature))
                {
                    if (StatusEffectApplication.ApplyStatusEffect(activator, creature, type, duration))
                        Ability.PlaySuccessfulImpactVisualEffect(activator, creature);
                    ApplyVisualEffect(creature, visualEffect);
                }

            }
        }

        private static void ApplyVisualEffect(uint target, VisualEffect visualEffect)
        {
            if (visualEffect == VisualEffect.None)
                return;

            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(visualEffect), target);
        }

        protected static void ApplyImmunityToNearbyParty(uint activator, ImmunityType immunity, float duration, bool includeSelf)
        {
            if (includeSelf)
            {
                AbilityImmunity.ApplyTemporaryImmunity(activator, duration, immunity);
            }

            var location = GetLocation(activator);
            foreach (var creature in ObjectSnapshot.InShape(Shape.Sphere, 5f, location, true))
            {
                if (!GetIsObjectValid(creature))
                    continue;

                if (creature != activator && Party.IsInParty(activator, creature))
                {
                    AbilityImmunity.ApplyTemporaryImmunity(creature, duration, immunity);
                }

            }
        }
    }
}
