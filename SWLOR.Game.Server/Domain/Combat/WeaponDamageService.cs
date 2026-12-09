using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Resolves an item's conditional weapon rating before damage formula and proc bonuses. The logic that used to be static in
    /// <c>WeaponDamage</c> is moved here unchanged; static callers reach the container's instance through
    /// <c>GameServices.WeaponDamage</c>. The constants, the damage type reads, the rating formula and the description read no
    /// service and stay static.
    /// </summary>
    public class WeaponDamageService : IWeaponDamageService
    {
        public const int NaturalSingleWeaponPercent = 20;

        private readonly ICompanionLookup _companions;
        private readonly IItemService _item;
        private readonly IPowerGloveEquipmentService _powerGloveEquipment;
        private readonly IStatService _stat;
        private readonly IEquipmentPredicatesService _equipmentPredicates;

        public WeaponDamageService(
            ICompanionLookup companions,
            IItemService item,
            IPowerGloveEquipmentService powerGloveEquipment,
            IStatService stat,
            IEquipmentPredicatesService equipmentPredicates)
        {
            _companions = companions;
            _item = item;
            _powerGloveEquipment = powerGloveEquipment;
            _stat = stat;
            _equipmentPredicates = equipmentPredicates;
        }

        public bool ReceivesNaturalSingleWeaponBonus(uint creature) =>
            GetIsPC(creature) && !GetIsDM(creature) ||
            _companions.IsDroid(creature) && GetIsPC(GetMaster(creature)) && !GetIsDM(GetMaster(creature));

        public int GetNaturalSingleWeaponPercent(uint creature) =>
            ReceivesNaturalSingleWeaponBonus(creature) ? NaturalSingleWeaponPercent : 0;

        public int GetSingleWeaponPercent(uint creature) =>
            GetNaturalSingleWeaponPercent(creature) + _stat.GetStatAdjustment(creature, StatType.SingleWeaponDamagePercentAdjustment);

        public int GetEffectiveDMG(uint creature, uint weapon, int? itemDamage = null)
        {
            var damage = itemDamage ?? _item.GetDMG(weapon);
            // GetDMG supplies a synthetic minimum when a real rating is absent.
            // Abilities and previews must preserve that fallback just like native swings.
            if (!GetItemHasItemProperty(weapon, ItemPropertyType.DMG))
                return damage;
            var qualifies = _equipmentPredicates.HasSingleWeapon(creature) &&
                            GetItemInSlot(InventorySlot.RightHand, creature) == weapon;
            return CalculateEffectiveDMG(damage, qualifies ? GetSingleWeaponPercent(creature) : 0);
        }

        /// <summary>
        /// Weapon DMG an ability adds. Unarmed abilities strike with both fists, so a Power Glove pair counts its
        /// owned glove twice and two Katars count both Katars. Any other weapons add the main hand's DMG once.
        /// Auto-attacks still roll one weapon per hand.
        /// </summary>
        public int GetAbilityDMG(uint creature, uint weapon, SkillType abilitySkill)
        {
            var damage = GetEffectiveDMG(creature, weapon);
            return abilitySkill == SkillType.Unarmed && GetItemInSlot(InventorySlot.RightHand, creature) == weapon &&
                   TryGetOtherStrikingHand(creature, weapon, out var otherHand)
                ? damage + GetEffectiveDMG(creature, otherHand)
                : damage;
        }

        /// <summary>
        /// The other fist: the owned glove again for a Power Glove pair, or the left Katar of two Katars. Pairs of
        /// other weapons, whose DMG is not tuned as half of a pair, never count, so no loadout beats the fists.
        /// </summary>
        private bool TryGetOtherStrikingHand(uint creature, uint mainHand, out uint weapon)
        {
            weapon = _powerGloveEquipment.IsActivePair(creature) ? mainHand
                : _equipmentPredicates.HasDualWieldKatar(creature) ? GetItemInSlot(InventorySlot.LeftHand, creature)
                : OBJECT_INVALID;
            return GetIsObjectValid(weapon);
        }

        /// <summary>Damage type a weapon deals, matching native auto-attack resolution.</summary>
        public static CombatDamageType GetDamageType(uint weapon)
        {
            // A damage type only retypes a real DMG property; the DMG fallback stays Physical.
            if (!GetIsObjectValid(weapon) || !GetItemHasItemProperty(weapon, ItemPropertyType.DMG))
                return CombatDamageType.Physical;

            var damageType = CombatDamageType.Physical;
            for (var ip = GetFirstItemProperty(weapon); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(weapon))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.WeaponDamageType)
                    damageType = ResolveDamageType(damageType, GetItemPropertySubType(ip));
            }

            return damageType;
        }

        public static CombatDamageType ResolveDamageType(CombatDamageType current, int damageTypeId)
        {
            if (damageTypeId > (int)CombatDamageType.Sonic || damageTypeId < (int)CombatDamageType.Physical)
                return current;

            // Only elements retype weapon damage; Force conversion belongs to Imbuement Stance.
            var candidate = (CombatDamageType)damageTypeId;
            if (!candidate.IsElementalDamageType() || current.IsElementalDamageType())
                return current;

            return candidate;
        }

        public static int CalculateEffectiveDMG(int itemDamage, int percent)
        {
            if (itemDamage <= 0 || percent <= 0)
                return itemDamage;
            var bonus = ((long)itemDamage * percent + 99) / 100;
            return (int)Math.Min(int.MaxValue, itemDamage + bonus);
        }

        /// <summary>Power Gloves strike with both fists, so they use dual-wield rules rather than Single Weapon.</summary>
        public const string PowerGloveGripDescription =
            "Grip: Dual wield. Strikes with both fists, so the Dual Wield perk applies. Single Weapon and Doublehand bonuses do not apply.";

        public static string BuildSingleWeaponDescription(int itemDamage, int naturalPercent, int perkPercent, bool hasItemDamage = true)
        {
            if (!hasItemDamage)
                return $"Weapon DMG: {itemDamage} (fallback; no DMG property).\nSingle Weapon bonuses require a weapon DMG property.";
            var text = $"Weapon DMG: {itemDamage}\nSingle Weapon: +{naturalPercent}% weapon DMG while wielded with an empty off hand.";
            if (perkPercent > 0)
                text += $"\nDoublehand: Additional +{perkPercent}% weapon DMG.";
            return text + $"\nDMG when wielded alone: {CalculateEffectiveDMG(itemDamage, naturalPercent + perkPercent)} (rounded up once)";
        }
    }
}
