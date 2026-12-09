using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Combat;

/// <summary>
/// The refusal a creature's current hands earn for an attack or an ability. The logic that used to be the static
/// <c>TwinPistolEquipmentErrors</c> is moved here unchanged. It is its own service, not a member of <c>TwinPistolEquipmentService</c>:
/// that service taking the item equip part would close a constructor cycle with <c>ItemEquipService</c>, which holds the twin
/// pistol pair rules. Static callers reach the container's instance through <c>GameServices.TwinPistolEquipmentErrors</c>.
/// </summary>
public class TwinPistolEquipmentErrorsService : ITwinPistolEquipmentErrorsService
{
    private readonly ITwinPistolEquipmentService _twinPistolEquipment;
    private readonly IItemEquipService _itemEquip;

    public TwinPistolEquipmentErrorsService(ITwinPistolEquipmentService twinPistolEquipment, IItemEquipService itemEquip)
    {
        _twinPistolEquipment = twinPistolEquipment;
        _itemEquip = itemEquip;
    }

    public string GetUnusableEquipmentError(uint creature)
    {
        if (_twinPistolEquipment.IsPairItem(GetItemInSlot(InventorySlot.RightHand, creature)) &&
            !_twinPistolEquipment.IsActivePair(creature))
            return "Twin Pistols require their generated off-hand pistol. Unequip and re-equip the pair.";
        if (!_twinPistolEquipment.TryGetFailedReturn(creature, out var failedItem, out var failedSlot)) return string.Empty;
        if (!GetIsObjectValid(creature) || GetIsDead(creature) ||
            GetItemInSlot(failedSlot, creature) != failedItem ||
            string.IsNullOrEmpty(_itemEquip.CanEquip(creature, failedItem, failedSlot)))
        {
            _twinPistolEquipment.ClearFailedReturn(creature);
            return string.Empty;
        }
        return "Free inventory space or make room in a carried bag, then unequip the unusable weapon.";
    }
}
