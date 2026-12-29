using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>The names and icons of the ground Leadership statuses the Piloting orders apply to ships and crews.</summary>
    public static class PilotingOrderStatusNames
    {
        private static readonly Dictionary<Type, (string Name, EffectIconType Icon)> Entries = new()
        {
            [typeof(PressTheAttack1StatusEffect)] = ("Focus Fire I", EffectIconType.PilotingFocusFire1),
            [typeof(PressTheAttack2StatusEffect)] = ("Focus Fire II", EffectIconType.PilotingFocusFire2),
            [typeof(PressTheAttack3StatusEffect)] = ("Focus Fire III", EffectIconType.PilotingFocusFire3),
            [typeof(WatchfulPresence2StatusEffect)] = ("Formation", EffectIconType.PilotingFormation),
            [typeof(DecisiveCommand1StatusEffect)] = ("Fleet Action", EffectIconType.PilotingFleetAction),
        };

        /// <summary>The order's name and icon for a status effect, if a Piloting ability applied it.</summary>
        public static bool TryGet(IStatusEffect statusEffect, out string name, out EffectIconType icon)
        {
            if (statusEffect.OriginatingAbility?.SkillType == SkillType.Piloting &&
                Entries.TryGetValue(statusEffect.GetType(), out var entry))
            {
                (name, icon) = entry;
                return true;
            }

            name = null;
            icon = EffectIconType.Invalid;
            return false;
        }

        /// <summary>True if a status effect of this type shows this icon when a Piloting order applies it.</summary>
        public static bool ShowsIcon(Type statusEffectType, EffectIconType icon) =>
            Entries.TryGetValue(statusEffectType, out var entry) && entry.Icon == icon;
    }
}
