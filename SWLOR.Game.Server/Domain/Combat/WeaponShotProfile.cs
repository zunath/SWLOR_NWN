using System;
using System.Text;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>Immutable weapon values captured when a weapon action starts (<see cref="ICombatShotProfileService.Capture"/>).</summary>
    public sealed record WeaponShotProfile(uint Weapon, SkillType Skill, int Damage,
        CombatDamageType DamageType, int Accuracy, int NativeAccuracy, AbilityType DamageAbility, string Properties)
    {
        public bool IsUnchanged() => GetIsObjectValid(Weapon) && Properties == Fingerprint(Weapon);

        internal static string Fingerprint(uint weapon)
        {
            var text = new StringBuilder().Append((int)GetBaseItemType(weapon));
            for (var property = GetFirstItemProperty(weapon); GetIsItemPropertyValid(property);
                 property = GetNextItemProperty(weapon))
                text.Append('|').Append((int)GetItemPropertyType(property)).Append(':')
                    .Append(GetItemPropertySubType(property)).Append(':')
                    .Append(GetItemPropertyCostTableValue(property));
            return text.ToString();
        }
    }
}
