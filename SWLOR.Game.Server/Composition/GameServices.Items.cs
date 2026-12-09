using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The equipment removal guards (the facade <c>Service.EquipmentUnequip</c> until it was removed).</summary>
        public static IEquipmentUnequipService EquipmentUnequip => FacadeAccessor.Resolve<IEquipmentUnequipService>();

        /// <summary>Items: use actions, inventory checks and item text (the facade <c>Service.Item</c> until it was removed).</summary>
        public static IItemService Item => FacadeAccessor.Resolve<IItemService>();

        /// <summary>The item icons, economy flags and legacy flag, a part of the item service.</summary>
        public static IItemDisplayService ItemDisplay => FacadeAccessor.Resolve<IItemDisplayService>();

        /// <summary>Whether a creature may equip an item, a part of the item service.</summary>
        public static IItemEquipService ItemEquip => FacadeAccessor.Resolve<IItemEquipService>();

        /// <summary>The inventory and stack operations and the item property text, a part of the item service.</summary>
        public static IItemInventoryService ItemInventory => FacadeAccessor.Resolve<IItemInventoryService>();

        /// <summary>The perk, skill and stat use limits of an item, a part of the item service.</summary>
        public static IItemRequirementService ItemRequirement => FacadeAccessor.Resolve<IItemRequirementService>();

        /// <summary>The registered item use actions and the item definition cache, a part of the item service.</summary>
        public static IItemUseService ItemUse => FacadeAccessor.Resolve<IItemUseService>();

        /// <summary>The item trash audit (the facade <c>Service.ItemTrash</c> until it was removed).</summary>
        public static IItemTrashService ItemTrash => FacadeAccessor.Resolve<IItemTrashService>();

        /// <summary>The key items (the facade <c>Service.KeyItem</c> until it was removed).</summary>
        public static IKeyItemService KeyItem => FacadeAccessor.Resolve<IKeyItemService>();

        /// <summary>The icon a key item shows in the Key Items window (the static class <c>KeyItemIcon</c> until it was converted).</summary>
        public static IKeyItemIconService KeyItemIcon => FacadeAccessor.Resolve<IKeyItemIconService>();

        /// <summary>The lightsaber workbench (the facade <c>Service.LightsaberWorkbench</c> until it was removed).</summary>
        public static ILightsaberWorkbenchService LightsaberWorkbench => FacadeAccessor.Resolve<ILightsaberWorkbenchService>();

        /// <summary>Loot tables, carried loot and corpses (the facade <c>Service.Loot</c> until it was removed).</summary>
        public static ILootService Loot => FacadeAccessor.Resolve<ILootService>();

        /// <summary>Overflow storage for items a character upgrade could not keep (the facade <c>Service.OverflowStorage</c> until it was removed).</summary>
        public static IOverflowStorageService OverflowStorage => FacadeAccessor.Resolve<IOverflowStorageService>();

        /// <summary>The saved outfits (the facade <c>Service.Wardrobe</c> until it was removed).</summary>
        public static IWardrobeService Wardrobe => FacadeAccessor.Resolve<IWardrobeService>();
    }
}
