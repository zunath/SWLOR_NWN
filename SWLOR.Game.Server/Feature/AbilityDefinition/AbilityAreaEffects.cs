using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.AbilityDefinition
{
    public static class AbilityAreaEffects
    {
        public static string CreatePersistentSphereIndicator(
            uint activator,
            Location location,
            float radius,
            float durationSeconds,
            bool isHostile)
        {
            var area = GetAreaFromLocation(location);
            if (!GetIsObjectValid(activator) ||
                !GetIsObjectValid(area) ||
                radius <= 0f ||
                durationSeconds <= 0f)
            {
                Log.Write(
                    LogGroup.Error,
                    $"Skipped persistent sphere indicator: activator={activator}, area={area}, " +
                    $"radius={radius}, durationSeconds={durationSeconds}.");
                return string.Empty;
            }

            return Telegraph.CreateSphereTelegraph(
                activator,
                GetPositionFromLocation(location),
                radius,
                durationSeconds,
                isHostile,
                null,
                isPersistentAreaIndicator: true);
        }

        public static void ScheduleFriendlyZoneStatus(
            uint activator,
            Location location,
            float radius,
            float durationSeconds,
            Type statusEffect,
            VisualEffect visualEffect = VisualEffect.None,
            Action<uint, float> onFirstApplication = null,
            VisualEffect areaMarkerVisualEffect = VisualEffect.None,
            float areaMarkerVisualEffectScale = 1f,
            Func<float, Action<uint>> pulseVisualEffects = null,
            FeatType feat = FeatType.Invalid)
        {
            CreatePersistentSphereIndicator(
                activator,
                location,
                radius,
                durationSeconds,
                false);

            if (areaMarkerVisualEffect != VisualEffect.None)
            {
                ApplyEffectAtLocation(
                    DurationType.Temporary,
                    EffectVisualEffect(areaMarkerVisualEffect, false, Math.Max(0.1f, areaMarkerVisualEffectScale)),
                    location,
                    durationSeconds);
            }

            var firstApplications = new HashSet<uint>();
            foreach (var pulseDelay in CombatAreaPulses.GetRefreshPulseDelays(durationSeconds, 3f))
            {
                var playReceipt = pulseVisualEffects?.Invoke(pulseDelay) ?? Ability.CaptureSuccessfulImpactVisualEffect(activator);
                DelayCommand(pulseDelay, () =>
                {
                    using var recorderScope = CombatRecorder.BeginAbilityFeatAttribution(activator, feat);
                    foreach (var friendly in AbilityTargeting.GetFriendlyTargetsNearLocation(activator, location, radius))
                    {
                        if (firstApplications.Add(friendly))
                            onFirstApplication?.Invoke(friendly, Math.Max(0.1f, durationSeconds - pulseDelay));

                        if (StatusEffectApplication.ApplyStatusEffect(activator, friendly, statusEffect, 3.2f))
                            playReceipt(friendly);
                        if (visualEffect != VisualEffect.None)
                            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(visualEffect), friendly);
                    }
                });
            }
        }

        public static void ScheduleFriendlyZoneHealing(
            uint activator,
            Location location,
            float radius,
            float durationSeconds,
            HealAmount healPerTick,
            Type statusEffect = null,
            VisualEffect visualEffect = VisualEffect.None,
            float multiplier = 1f,
            Action<uint, bool> onHealed = null,
            Func<float, Action<uint>> pulseVisualEffects = null,
            FeatType feat = FeatType.Invalid)
        {
            foreach (var pulseDelay in CombatAreaPulses.GetPulseDelays(durationSeconds, 3f))
            {
                var playReceipt = pulseVisualEffects?.Invoke(pulseDelay) ?? Ability.CaptureSuccessfulImpactVisualEffect(activator);
                DelayCommand(pulseDelay, () =>
                {
                    using var recorderScope = CombatRecorder.BeginAbilityFeatAttribution(activator, feat);
                    foreach (var friendly in AbilityTargeting.GetFriendlyTargetsNearLocation(activator, location, radius))
                    {
                        var targetWasBelowHalfHP = GetMaxHitPoints(friendly) > 0 &&
                                                   GetCurrentHitPoints(friendly) < GetMaxHitPoints(friendly) * 0.5f;
                        var hpBeforeHealing = GetCurrentHitPoints(friendly);
                        AbilityEffectScaling.ApplyScaledHeal(activator, friendly, healPerTick, multiplier: multiplier);
                        if (GetCurrentHitPoints(friendly) > hpBeforeHealing)
                            playReceipt(friendly);
                        onHealed?.Invoke(friendly, targetWasBelowHalfHP);

                        if (statusEffect != null && StatusEffectApplication.ApplyStatusEffect(activator, friendly, statusEffect, 3.2f))
                            playReceipt(friendly);

                        if (visualEffect != VisualEffect.None)
                            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(visualEffect), friendly);
                    }
                });
            }
        }
    }
}
