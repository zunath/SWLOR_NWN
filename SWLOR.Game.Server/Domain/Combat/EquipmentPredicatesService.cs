using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What a creature holds in its hands, as the combat rules ask it. The logic that used to be static in
    /// <c>Domain.Items.EquipmentPredicates</c> is moved here unchanged; it sits in Combat because it names the Power Glove and
    /// Twin Pistol equipment services and every caller is Combat or content. Static callers reach the container's instance
    /// through <c>GameServices.EquipmentPredicates</c>. <see cref="HasUnarmedGrip"/> reads no service and stays static.
    /// </summary>
    public class EquipmentPredicatesService : IEquipmentPredicatesService
    {
        private readonly IItemService _item;
        private readonly IPowerGloveEquipmentService _powerGloveEquipment;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;

        public EquipmentPredicatesService(
            IItemService item,
            IPowerGloveEquipmentService powerGloveEquipment,
            ITwinPistolEquipmentService twinPistolEquipment)
        {
            _item = item;
            _powerGloveEquipment = powerGloveEquipment;
            _twinPistolEquipment = twinPistolEquipment;
        }

        // Spears are two-handed despite their legacy equipment classification.
        // Power Gloves always strike as a pair, like two katars.
        public bool IsSingleWeaponType(BaseItem type) =>
            _item.OneHandedMeleeItemTypes.Contains(type) && !_item.SpearBaseItemTypes.Contains(type) &&
            !_item.PowerGloveBaseItemTypes.Contains(type) ||
            _item.PistolBaseItemTypes.Contains(type) ||
            _item.ThrowingWeaponBaseItemTypes.Contains(type);

        public bool HasSingleWeapon(uint creature)
        {
            var weapon = GetItemInSlot(InventorySlot.RightHand, creature);
            var offHand = GetItemInSlot(InventorySlot.LeftHand, creature);
            return GetIsObjectValid(weapon) && IsSingleWeaponType(GetBaseItemType(weapon)) &&
                   !GetIsObjectValid(offHand);
        }

        public bool HasMainHandLightsaber(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.LightsaberBaseItemTypes);
        }

        public bool HasMainHandStaff(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.StaffBaseItemTypes);
        }

        public bool HasMainHandSpear(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.SpearBaseItemTypes);
        }

        public bool HasPistol(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.PistolBaseItemTypes) ||
                   HasItemInSlot(creature, InventorySlot.LeftHand, _item.PistolBaseItemTypes);
        }

        public bool HasTwinPistol(uint creature) => _twinPistolEquipment.IsActivePair(creature);

        public bool HasRifle(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.RifleBaseItemTypes);
        }

        public bool HasThrowing(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.ThrowingWeaponBaseItemTypes);
        }

        public bool HasMainHandKatar(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.KatarBaseItemTypes);
        }

        /// <summary>One owned Power Glove with its linked cosmetic companion.</summary>
        public static bool HasUnarmedGrip(BaseItem? mainHand, BaseItem? offHand) =>
            mainHand == BaseItem.PowerGlove && offHand == BaseItem.CompanionPowerGlove;

        public bool HasDualWieldKatar(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.KatarBaseItemTypes) &&
                   HasItemInSlot(creature, InventorySlot.LeftHand, _item.KatarBaseItemTypes);
        }

        public bool HasDualWield(uint creature)
        {
            if (HasTwinPistol(creature)) return true;
            var mainHand = GetItemInSlot(InventorySlot.RightHand, creature);
            var offHand = GetOffhandAttackWeapon(creature);
            return GetIsObjectValid(mainHand) && _item.IsAttackWeaponType(GetBaseItemType(mainHand)) &&
                   GetIsObjectValid(offHand) && _item.IsAttackWeaponType(GetBaseItemType(offHand));
        }

        /// <summary>
        /// Returns the second striking end of a double weapon, the real glove of a Power Glove pair, or a separate
        /// left-hand item.
        /// </summary>
        public uint GetOffhandAttackWeapon(uint creature)
        {
            var mainHand = GetItemInSlot(InventorySlot.RightHand, creature);
            if (GetIsObjectValid(mainHand) && _item.IsDoubleWeaponType(GetBaseItemType(mainHand))) return mainHand;
            // The cosmetic left glove has no stats; the owned glove supplies both hands' rolls.
            if (_powerGloveEquipment.IsActivePair(creature)) return mainHand;
            var offHand = GetItemInSlot(InventorySlot.LeftHand, creature);
            // The native scheduler must never resolve the companion's inert carrier as a melee roll.
            return GetIsObjectValid(offHand) && GetBaseItemType(offHand) == BaseItem.CompanionPistol
                ? OBJECT_INVALID : offHand;
        }

        public bool HasMainHandVibroknife(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.VibroknifeBaseItemTypes);
        }

        public bool HasMainHandVibroblade(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.VibrobladeBaseItemTypes);
        }

        public bool HasMainHandSaberstaff(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.SaberstaffBaseItemTypes);
        }

        public bool HasMainHandTwinBlade(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.TwinBladeBaseItemTypes);
        }

        public bool HasMainHandHeavyVibroblade(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.RightHand, _item.HeavyVibrobladeBaseItemTypes);
        }

        public bool HasOffHandShield(uint creature)
        {
            return HasItemInSlot(creature, InventorySlot.LeftHand, _item.ShieldBaseItemTypes);
        }

        private bool HasItemInSlot(
            uint creature,
            InventorySlot slot,
            IReadOnlyCollection<BaseItem> baseItemTypes)
        {
            var item = GetItemInSlot(slot, creature);
            return _item.IsBaseItemType(item, baseItemTypes);
        }
    }
}
