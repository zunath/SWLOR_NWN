using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: whether a creature may equip an item (the pair rules, the Force Sensitive limit, the crafting window, the use
    /// limits and the racial limits).
    /// </summary>
    public interface IItemEquipService
    {
        /// <summary>
        /// Why a creature cannot equip an item (pair rules, the Force Sensitive limit, the crafting window, use limits, racial limits), or an empty string when it can. The prospective slot is the slot the item is about to go into.
        /// </summary>
        string CanEquip(uint creature, uint item, InventorySlot? prospectiveSlot = null);

        /// <summary>
        /// Checks the Droid-only and no-Droid equip limits of an item.
        /// </summary>
        string GetRacialEquipError(uint creature, uint item);

        /// <summary>
        /// True when the creature may equip Force Sensitive weapons: DMs and non-player creatures may, droids and beasts may not, and a player must be Force Sensitive.
        /// </summary>
        bool CanEquipForceSensitiveWeapon(uint creature);
    }
}
