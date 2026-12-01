using SWLOR.Game.Server.Core;
using System;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The placeable that carries a Field Engineer pulse effect at a location, and the resref, tag and minimum visual
    /// duration every pulse marker shares. The Field Engineer abilities and the trap kits create their markers here.
    /// </summary>
    public static class FieldEngineerMarkers
    {
        public const float FieldEngineerVisualMinimumDurationSeconds = 0.1f;
        public const string FieldEngineerPulseMarkerResref = "_mdrn_pl_emitter";
        public const string FieldEngineerPulseMarkerTag = "field_engineer_pulse_marker";

        public static uint CreateTemporaryFieldEngineerMarker(
            Location location,
            VisualEffect markerVisualEffect,
            float markerVisualEffectScale,
            float durationSeconds,
            string markerResref = FieldEngineerPulseMarkerResref)
        {
            if (markerVisualEffect == VisualEffect.None ||
                durationSeconds <= 0f ||
                !GetIsObjectValid(GetAreaFromLocation(location)))
            {
                return OBJECT_INVALID;
            }

            var marker = CreateObject(
                ObjectType.Placeable,
                markerResref,
                location,
                false,
                FieldEngineerPulseMarkerTag);
            if (!GetIsObjectValid(marker))
            {
                Log.Write(LogGroup.Error,
                    $"Failed to create field marker placeable '{markerResref}' at the requested location.");
                return OBJECT_INVALID;
            }

            SetPlotFlag(marker, true);
            ApplyEffectToObject(
                DurationType.Permanent,
                EffectVisualEffect(
                    markerVisualEffect,
                    false,
                    Math.Max(FieldEngineerVisualMinimumDurationSeconds, markerVisualEffectScale)),
                marker);
            DestroyObject(marker, durationSeconds);

            return marker;
        }
    }
}
