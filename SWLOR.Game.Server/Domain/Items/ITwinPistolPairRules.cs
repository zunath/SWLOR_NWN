using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The Twin Pistol pair rules the equip check reads. Items owns the interface and <c>ITwinPistolEquipmentService</c>
    /// extends it, so <see cref="ItemEquipService"/> reads the pair rules without naming the Combat service.
    /// </summary>
    public interface ITwinPistolPairRules
    {
        bool IsPairItem(uint item);

        bool IsLinkedPair(uint creature, uint main, uint off);

        bool IsPair(BaseItem? mainHandType, BaseItem? offHandType);

        string GetPairCompatibilityError(BaseItem? mainHandType, BaseItem? offHandType);

        (uint MainHand, uint OffHand) GetProspectiveHands(uint creature, uint item, InventorySlot slot);

        string GetCompanionPropertyError(uint item);
    }
}
