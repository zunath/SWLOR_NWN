using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: whether a creature may equip an item (the pair rules, the Force Sensitive limit, the crafting window, the use
    /// limits and the racial limits). A part of <see cref="ItemService"/>; it reads the Twin Pistol pair rules through
    /// <see cref="ITwinPistolPairRules"/> and the crafting windows through <see cref="ICraftWindowQuery"/>.
    /// </summary>
    public class ItemEquipService : IItemEquipService
    {
        private readonly ICompanionLookup _companions;
        private readonly IDBService _db;
        private readonly ICraftWindowQuery _craftMinigameRouting;
        private readonly ITwinPistolPairRules _twinPistolEquipment;
        private readonly IItemRequirementService _itemRequirement;
        private readonly IItemService _item;

        public ItemEquipService(
            ICompanionLookup companions,
            IDBService db,
            ICraftWindowQuery craftMinigameRouting,
            ITwinPistolPairRules twinPistolEquipment,
            IItemRequirementService itemRequirement,
            IItemService item)
        {
            _companions = companions;
            _db = db;
            _craftMinigameRouting = craftMinigameRouting;
            _twinPistolEquipment = twinPistolEquipment;
            _itemRequirement = itemRequirement;
            _item = item;
        }

        public string CanEquip(uint creature, uint item, InventorySlot? prospectiveSlot = null)
        {
            var isPlayer = GetIsPC(creature);
            var isDroid = _companions.IsDroid(creature);
            var itemType = GetBaseItemType(item);
            var hands = prospectiveSlot.HasValue
                ? _twinPistolEquipment.GetProspectiveHands(creature, item, prospectiveSlot.Value)
                : (MainHand: GetItemInSlot(InventorySlot.RightHand, creature),
                   OffHand: GetItemInSlot(InventorySlot.LeftHand, creature));
            var pairError = _twinPistolEquipment.GetPairCompatibilityError(
                GetIsObjectValid(hands.MainHand) ? GetBaseItemType(hands.MainHand) : null,
                GetIsObjectValid(hands.OffHand) ? GetBaseItemType(hands.OffHand) : null);
            if ((prospectiveSlot == null || prospectiveSlot is InventorySlot.RightHand or InventorySlot.LeftHand) &&
                !string.IsNullOrEmpty(pairError)) return pairError;

            if (_item.ForceSensitiveWeaponBaseItemTypes.Contains(itemType) &&
                !CanEquipForceSensitiveWeapon(creature))
            {
                return "Only Force Sensitive characters may equip that item.";
            }

            if ((!isPlayer && !isDroid) || GetIsDM(creature) || GetIsDMPossessed(creature))
                return string.Empty;

            if (_craftMinigameRouting.IsAnyCraftWindowOpen(creature))
                return "Items cannot be equipped while crafting.";

            if (itemType == BaseItem.CompanionPistol)
            {
                if (!_twinPistolEquipment.IsLinkedPair(creature, hands.MainHand, item))
                    return "The off-hand pistol is created automatically by equipping a Twin Pistols item.";
                var propertyError = _twinPistolEquipment.GetCompanionPropertyError(item);
                if (!string.IsNullOrEmpty(propertyError)) return propertyError;
            }

            if (_twinPistolEquipment.IsPairItem(item))
            {
                if (GetIsObjectValid(hands.OffHand) &&
                    !_twinPistolEquipment.IsLinkedPair(creature, item, hands.OffHand))
                    return "Twin Pistols require both hands. Unequip your off-hand item first.";
            }

            var paired = GetIsObjectValid(hands.MainHand) && GetIsObjectValid(hands.OffHand) &&
                _twinPistolEquipment.IsPair(GetBaseItemType(hands.MainHand), GetBaseItemType(hands.OffHand));
            var requirementSkill = paired && item == hands.MainHand ? SkillType.TwinPistol : SkillType.Invalid;
            var itemUseError = _itemRequirement.GetCreatureItemUseError(creature, item, requirementSkill);
            if (!string.IsNullOrWhiteSpace(itemUseError))
                return itemUseError;

            // Pair requirements must pass for both items, whichever hand is equipped first.
            if (paired)
            {
                var companionError = _twinPistolEquipment.GetCompanionPropertyError(hands.OffHand);
                if (!string.IsNullOrEmpty(companionError)) return companionError;
                var mainError = _itemRequirement.GetCreatureItemUseError(creature, hands.MainHand, SkillType.TwinPistol);
                if (!string.IsNullOrEmpty(mainError)) return mainError;
                var offError = _itemRequirement.GetCreatureItemUseError(creature, hands.OffHand);
                if (!string.IsNullOrEmpty(offError)) return offError;
            }

            return GetRacialEquipError(creature, item);
        }

        /// <summary>
        /// Checks the Droid-only and no-Droid equip limits of an item.
        /// </summary>
        public string GetRacialEquipError(uint creature, uint item)
        {
            var race = GetRacialType(creature);

            var needsDroidLimitation = race == RacialType.Droid && _item.DroidBaseItemTypes.Contains(GetBaseItemType(item));
            var itemHasDroidIP = false;

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) != ItemPropertyType.UseLimitationRacialType)
                    continue;

                var limitationRace = (RacialType)GetItemPropertySubType(ip);
                if (limitationRace != RacialType.Droid)
                    continue;

                if (race != RacialType.Droid)
                    return "This item may only be equipped by Droids.";

                if (needsDroidLimitation)
                    itemHasDroidIP = true;
            }

            if (needsDroidLimitation && !itemHasDroidIP)
                return "Droids may not equip that item.";

            return string.Empty;
        }

        public bool CanEquipForceSensitiveWeapon(uint creature)
        {
            if (GetIsDM(creature) || GetIsDMPossessed(creature))
                return true;

            if (_companions.IsDroid(creature) ||
                _companions.GetBeastType(creature) != BeastType.Invalid)
            {
                return false;
            }

            if (!GetIsPC(creature))
                return true;

            var playerId = GetObjectUUID(creature);
            var dbPlayer = _db.Get<Player>(playerId);

            return dbPlayer?.CharacterType == CharacterType.ForceSensitive;
        }
    }
}
