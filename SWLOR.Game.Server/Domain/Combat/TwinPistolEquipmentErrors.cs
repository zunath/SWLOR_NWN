using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Domain.Combat;

/// <summary>
/// The refusal a creature's current hands earn for an attack or an ability. It stays static: <c>TwinPistolEquipmentService</c>
/// taking the item service would close a constructor cycle with <c>ItemService</c>, which holds the twin pistol equipment service.
/// </summary>
public static class TwinPistolEquipmentErrors
{
    public static string GetUnusableEquipmentError(uint creature)
    {
        if (TwinPistolEquipment.IsPairItem(GetItemInSlot(InventorySlot.RightHand, creature)) &&
            !TwinPistolEquipment.IsActivePair(creature))
            return "Twin Pistols require their generated off-hand pistol. Unequip and re-equip the pair.";
        if (!TwinPistolEquipment.TryGetFailedReturn(creature, out var failedItem, out var failedSlot)) return string.Empty;
        if (!GetIsObjectValid(creature) || GetIsDead(creature) ||
            GetItemInSlot(failedSlot, creature) != failedItem ||
            string.IsNullOrEmpty(Item.CanEquip(creature, failedItem, failedSlot)))
        {
            TwinPistolEquipment.ClearFailedReturn(creature);
            return string.Empty;
        }
        return "Free inventory space or make room in a carried bag, then unequip the unusable weapon.";
    }
}
