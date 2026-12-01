namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// A droid's items: acquiring and losing them, the helmet model on equip and unequip, the snapshot of its equipment and carried items
    /// saved on its controller, and the helpers that decide which items a droid keeps. Static callers reach the container's instance
    /// through <c>GameServices.DroidInventory</c>.
    /// </summary>
    public interface IDroidInventoryService
    {
        /// <summary>
        /// When a droid acquires an item, it is stored into a persistent variable on the controller item.
        /// </summary>
        void OnAcquireItem();

        /// <summary>
        /// When a droid loses an item, it is removed from the persistent variable on the controller item.
        /// </summary>
        void OnLostItem();

        /// <summary>
        /// Hides a droid's native helmet model before equipping it.
        /// </summary>
        void OnEquipItem();

        /// <summary>
        /// Restores a droid helmet's native model before unequipping it.
        /// </summary>
        void OnUnequipItem();

        /// <summary>
        /// Saves completed equipment changes, including changes without a matching unequip event.
        /// </summary>
        void OnEquipmentChanged();

        /// <summary>
        /// Takes an item a droid acquired: stores it on the controller, or returns it to its owner when it cannot be stored.
        /// </summary>
        /// <param name="droid">The droid that acquired the item.</param>
        /// <param name="item">The acquired item.</param>
        void AcquireDroidItem(uint droid, uint item);

        /// <summary>
        /// Whether an item is saved with the droid's items. Generated weapons and the creature item are rebuilt on every summon.
        /// </summary>
        /// <param name="item">The item to check.</param>
        bool IsStoredItem(uint item);

        /// <summary>
        /// Returns the items a droid cannot keep to its owner, or saves them on the controller when the owner cannot take them.
        /// </summary>
        /// <param name="droid">The droid holding the items.</param>
        /// <param name="player">The owner.</param>
        void ReturnRejectedItems(uint droid, uint player);

        /// <summary>
        /// Why an item cannot be given to a droid, or an empty string when it can.
        /// </summary>
        /// <param name="item">The item to check.</param>
        string CanGiveItemToDroid(uint item);

        /// <summary>
        /// The id a droid item is saved under on the controller; assigns one when the item has none.
        /// </summary>
        /// <param name="item">The item.</param>
        string GetDroidItemId(uint item);

        /// <summary>
        /// Saves the droid's equipped and carried items onto its controller, keeping pending restore and return entries.
        /// </summary>
        /// <param name="droid">The droid whose items are saved.</param>
        void SaveItemSnapshot(uint droid);
    }
}
