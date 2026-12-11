using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The names and icons of the stances a ship takes from Piloting. Each piloting stance applies the status of the
    /// ground stance it copies (Ace Stance is the Pistol's Skirmisher Stance), so a ship holds one stance at a time.
    /// On a ship the status shows under the piloting stance's own name and artwork: a pilot who takes Ace Stance sees
    /// Ace Stance, not the Skirmisher Stance they switched off on the ground.
    /// </summary>
    public static class PilotingStanceStatusNames
    {
        private static readonly Dictionary<Type, (string Name, EffectIconType Icon)> Entries = new()
        {
            [typeof(SkirmisherStanceStatusEffect)] = ("Ace Stance", EffectIconType.PilotingAceStance),
            [typeof(DefensiveStanceStatusEffect)] = ("Bulwark Stance", EffectIconType.PilotingBulwarkStance),
            [typeof(OrdnanceStanceStatusEffect)] = ("Ordnance Stance", EffectIconType.PilotingOrdnanceStance),
        };

        /// <summary>The status effects a piloting stance applies, with the piloting stance's name.</summary>
        public static IReadOnlyDictionary<Type, string> All => Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Name);

        /// <summary>The piloting stance's name for a status effect a ship holds, if a piloting stance applies it.</summary>
        public static bool TryGetName(Type statusEffectType, out string name)
        {
            if (statusEffectType != null && Entries.TryGetValue(statusEffectType, out var entry))
            {
                name = entry.Name;
                return true;
            }

            name = null;
            return false;
        }

        /// <summary>The name a status effect shows: the piloting stance's on a ship, its own anywhere else.</summary>
        public static string Resolve(IStatusEffect statusEffect, bool onShip)
        {
            return onShip && TryGetName(statusEffect.GetType(), out var name)
                ? name
                : statusEffect.Name;
        }

        /// <summary>The icon a status effect shows: the piloting stance's on a ship, its own anywhere else.</summary>
        public static EffectIconType ResolveIcon(IStatusEffect statusEffect, bool onShip)
        {
            return onShip && Entries.TryGetValue(statusEffect.GetType(), out var entry)
                ? entry.Icon
                : statusEffect.Icon;
        }

        /// <summary>True if a status effect of this type shows this icon on a ship.</summary>
        public static bool ShowsIconOnShip(IStatusEffect statusEffect, EffectIconType icon)
        {
            return Entries.TryGetValue(statusEffect.GetType(), out var entry) && entry.Icon == icon;
        }
    }
}
