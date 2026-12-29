using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The names and icons of the statuses Focus Fire applies. Focus Fire gives party ships and their crews the ground
    /// Press the Attack statuses. A status shows as Focus Fire when a Piloting ability applied it, whoever holds it, so
    /// the crew inside a ship read the same name as its pilot, and a Press the Attack taken on the ground before
    /// launching keeps its own name.
    /// </summary>
    public static class PilotingOrderStatusNames
    {
        private static readonly Dictionary<Type, (string Name, EffectIconType Icon)> Entries = new()
        {
            [typeof(PressTheAttack1StatusEffect)] = ("Focus Fire I", EffectIconType.PilotingFocusFire1),
            [typeof(PressTheAttack2StatusEffect)] = ("Focus Fire II", EffectIconType.PilotingFocusFire2),
            [typeof(PressTheAttack3StatusEffect)] = ("Focus Fire III", EffectIconType.PilotingFocusFire3),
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
