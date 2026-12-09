using System.Collections.Generic;
using System.Linq;
using NWNXLib = NWN.Native.API.NWNXLib;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// A droid's items: what it takes when it acquires or loses an item, what it hides and shows when a helmet moves, and the
    /// snapshot of its equipment and carried items that is saved on its controller after every change. The stay-part
    /// <see cref="DroidService"/> keeps the controller data (the constructed droid and the item details) these members read and write
    /// through <see cref="IDroidService"/>; the spawn, restore, event and despawn parts call the item helpers here.
    /// </summary>
    public class DroidInventoryService : IDroidInventoryService
    {
        private readonly IItemService _item;
        private readonly IDroidService _droid;
        private readonly IHelmetModelRendererService _helmetModelRenderer;

        public DroidInventoryService(IItemService item, IDroidService droid, IHelmetModelRendererService helmetModelRenderer)
        {
            _item = item;
            _droid = droid;
            _helmetModelRenderer = helmetModelRenderer;
        }

        /// <summary>
        /// Why an item cannot be given to a droid, or an empty string when it can.
        /// </summary>
        /// <param name="item">The item to check.</param>
        public string CanGiveItemToDroid(uint item)
        {
            if (GetHasInventory(item))
            {
                return "Containers cannot be stored.";
            }

            if (GetBaseItemType(item) == BaseItem.Gold)
            {
                return "Credits cannot be placed inside.";
            }

            return string.Empty;
        }

        /// <summary>
        /// When a droid acquires an item, it is stored into a persistent variable on the controller item.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleAcquire)]
        public void OnAcquireItem()
        {
            var droid = GetModuleItemAcquiredBy();
            AcquireDroidItem(droid, GetModuleItemAcquired());
        }

        /// <summary>
        /// Takes an item a droid acquired: stores it on the controller, or returns it to its owner when it cannot be stored.
        /// </summary>
        /// <param name="droid">The droid that acquired the item.</param>
        /// <param name="item">The acquired item.</param>
        public void AcquireDroidItem(uint droid, uint item)
        {
            if (!_droid.IsDroid(droid))
                return;

            if (GetLocalBool(droid, DroidService.DroidIsSpawning) || !GetIsObjectValid(_droid.GetControllerItem(droid)) ||
                !GetIsObjectValid(item) || GetItemPossessor(item) != droid || !IsStoredItem(item))
                return;

            var master = GetMaster(droid);

            var giveItemMessage = CanGiveItemToDroid(item);
            if (!string.IsNullOrWhiteSpace(giveItemMessage))
            {
                SendMessageToPC(master, giveItemMessage);
                AssignCommand(droid, () => ClearAllActions());
                _item.ReturnItem(master, item);
                return;
            }

            var might = GetAbilityScore(droid, AbilityType.Might);
            var weight = GetWeight(droid);
            var maxWeight = Convert.ToInt32(Get2DAString("encumbrance", "Normal", might));

            if (weight > maxWeight)
            {
                AssignCommand(droid, () =>
                {
                    SpeakString("I'm sorry master. I cannot carry any more items.");
                });
                _item.ReturnItem(master, item);
                return;
            }

            SetDroppableFlag(item, false);
            SaveItemSnapshot(droid);
        }

        /// <summary>
        /// When a droid loses an item, it is removed from the persistent variable on the controller item.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleUnacquire)]
        public void OnLostItem()
        {
            var droid = GetModuleItemLostBy();
            if (GetResRef(droid) != DroidService.DroidResref)
                return;

            var item = GetModuleItemLost();
            if (GetIsObjectValid(item) && IsStoredItem(item))
                SetDroppableFlag(item, true);
            SaveItemSnapshot(droid);
        }

        /// <summary>
        /// Hides a droid's native helmet model before equipping it.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSWLORItemEquipValidBefore)]
        public void OnEquipItem()
        {
            var droid = OBJECT_SELF;
            if (!_droid.IsDroid(droid))
                return;

            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));

            if (GetBaseItemType(item) == BaseItem.Helmet)
            {
                _helmetModelRenderer.SetShownByOwner(item, false);
            }
        }

        /// <summary>
        /// Restores a droid helmet's native model before unequipping it.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemUnequipBefore)]
        public void OnUnequipItem()
        {
            var droid = OBJECT_SELF;
            if (!_droid.IsDroid(droid))
                return;

            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));

            if (GetBaseItemType(item) == BaseItem.Helmet)
            {
                _helmetModelRenderer.SetShownByOwner(item, true);
            }
        }

        /// <summary>
        /// Saves completed equipment changes, including changes without a matching unequip event.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public void OnEquipmentChanged()
        {
            SaveItemSnapshot(OBJECT_SELF);
        }

        /// <summary>
        /// The id a droid item is saved under on the controller; assigns one when the item has none.
        /// </summary>
        /// <param name="item">The item.</param>
        public string GetDroidItemId(uint item)
        {
            if (string.IsNullOrWhiteSpace(GetLocalString(item, DroidService.DroidItemId)))
            {
                SetLocalString(item, DroidService.DroidItemId, Guid.NewGuid().ToString());
            }

            return GetLocalString(item, DroidService.DroidItemId);
        }

        private string GetDroidItemId(uint item, HashSet<string> itemIds)
        {
            var itemId = GetDroidItemId(item);
            while (!itemIds.Add(itemId))
            {
                itemId = Guid.NewGuid().ToString();
                SetLocalString(item, DroidService.DroidItemId, itemId);
            }
            return itemId;
        }

        /// <summary>
        /// Whether an item is saved with the droid's items. Generated weapons and the creature item are rebuilt on every summon.
        /// </summary>
        /// <param name="item">The item to check.</param>
        public bool IsStoredItem(uint item)
        {
            var itemType = GetBaseItemType(item);
            return itemType != BaseItem.CreatureBludgeonWeapon &&
                   // Generated off hands are rebuilt from the saved main-hand item on every summon.
                   itemType != BaseItem.CompanionPowerGlove &&
                   itemType != BaseItem.CompanionPistol &&
                   itemType != BaseItem.CreaturePierceWeapon &&
                   itemType != BaseItem.CreatureSlashPierceWeapon &&
                   itemType != BaseItem.CreatureSlashWeapon &&
                   itemType != BaseItem.CreatureItem;
        }

        /// <summary>
        /// Returns the items a droid cannot keep to its owner, or saves them on the controller when the owner cannot take them.
        /// </summary>
        /// <param name="droid">The droid holding the items.</param>
        /// <param name="player">The owner.</param>
        public void ReturnRejectedItems(uint droid, uint player)
        {
            var controller = _droid.GetControllerItem(droid);
            if (!GetIsObjectValid(controller))
                return;

            var rejectedItems = new List<uint>();
            for (var item = GetFirstItemInInventory(droid); GetIsObjectValid(item); item = GetNextItemInInventory(droid))
            {
                if (GetItemPossessor(item, true) == droid && !string.IsNullOrWhiteSpace(CanGiveItemToDroid(item)))
                    rejectedItems.Add(item);
            }

            foreach (var item in rejectedItems)
            {
                if (GetIsObjectValid(player) && ItemPlugin.MoveTo(item, player, true) &&
                    (!GetIsObjectValid(item) || GetItemPossessor(item) == player))
                {
                    SetDroppableFlag(item, true);
                    continue;
                }

                var constructedDroid = _droid.LoadConstructedDroid(controller);
                constructedDroid.Inventory[DroidService.PendingItemReturnPrefix + Guid.NewGuid()] = ObjectPlugin.Serialize(item);
                _droid.SaveConstructedDroid(controller, constructedDroid);
                DestroyObject(item);
            }
        }

        private HashSet<uint> GetGeneratedAmmunition(uint droid)
        {
            var generatedItems = new HashSet<uint>();
            var flags = ReadGeneratedAmmunitionFlags(droid);
            if (flags == null)
                return generatedItems;

            foreach (var (slot, generated) in new[]
                     {
                         (InventorySlot.Arrows, flags.Value.Arrows),
                         (InventorySlot.Bullets, flags.Value.Bullets),
                         (InventorySlot.Bolts, flags.Value.Bolts)
                     })
            {
                if (generated)
                    generatedItems.Add(GetItemInSlot(slot, droid));
            }
            return generatedItems;
        }

        /// <summary>
        /// The native creature's flags for generated (magical) ammunition, or null when the creature is not loaded.
        /// Reads the native engine, so a test subclass answers it.
        /// </summary>
        protected virtual (bool Arrows, bool Bullets, bool Bolts)? ReadGeneratedAmmunitionFlags(uint droid)
        {
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(droid)?.AsNWSCreature();
            if (native == null)
                return null;

            return (native.m_bMagicalArrowsEquipped != 0,
                    native.m_bMagicalBulletsEquipped != 0,
                    native.m_bMagicalBoltsEquipped != 0);
        }

        /// <summary>
        /// Saves the droid's equipped and carried items onto its controller, keeping pending restore and return entries.
        /// </summary>
        /// <param name="droid">The droid whose items are saved.</param>
        public void SaveItemSnapshot(uint droid)
        {
            if (!_droid.IsDroid(droid) || GetLocalBool(droid, DroidService.DroidIsSpawning))
                return;
            var controller = _droid.GetControllerItem(droid);
            if (!GetIsObjectValid(controller))
                return;

            var constructedDroid = _droid.LoadConstructedDroid(controller);
            var equippedItems = new Dictionary<InventorySlot, string>();
            var inventory = constructedDroid.Inventory
                .Where(pair => pair.Key.StartsWith(DroidService.PendingItemReturnPrefix, StringComparison.Ordinal) ||
                               pair.Key.StartsWith(DroidService.PendingItemRestorePrefix, StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            var equippedObjects = new HashSet<uint>();
            var itemIds = new HashSet<string>();
            var generatedAmmunition = GetGeneratedAmmunition(droid);

            for (var slot = InventorySlot.Head; slot <= InventorySlot.Bolts; slot++)
            {
                var item = GetItemInSlot(slot, droid);
                if (!GetIsObjectValid(item) || generatedAmmunition.Contains(item) || !IsStoredItem(item) || !string.IsNullOrWhiteSpace(CanGiveItemToDroid(item)))
                    continue;

                GetDroidItemId(item, itemIds);
                equippedItems[slot] = ObjectPlugin.Serialize(item);
                equippedObjects.Add(item);
            }

            for (var item = GetFirstItemInInventory(droid); GetIsObjectValid(item); item = GetNextItemInInventory(droid))
            {
                if (GetItemPossessor(item, true) != droid || equippedObjects.Contains(item) || generatedAmmunition.Contains(item) || !IsStoredItem(item) || !string.IsNullOrWhiteSpace(CanGiveItemToDroid(item)))
                    continue;

                var itemId = GetDroidItemId(item, itemIds);
                inventory[itemId] = ObjectPlugin.Serialize(item);
            }

            constructedDroid.EquippedItems = equippedItems;
            constructedDroid.Inventory = inventory;
            _droid.SaveConstructedDroid(controller, constructedDroid);
        }
    }
}
