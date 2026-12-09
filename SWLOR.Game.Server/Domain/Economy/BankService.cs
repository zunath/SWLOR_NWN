using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The global bank: the logic that used to be a static class, moved here unchanged. Static callers reach the
    /// container's instance through <c>GameServices.Bank</c>.
    /// </summary>
    public class BankService : IBankService
    {
        private const string StorageId = "GLOBAL_BANK";
        private const int MaxItems = 120;
        private const int ItemsPerPage = 20;
        private const string CityIdLocalName = "CITY_ID";

        private readonly IDBService _db;
        private readonly IItemInventoryService _itemInventory;
        private readonly IItemDisplayService _itemDisplay;

        public BankService(IDBService db, IItemInventoryService itemInventory, IItemDisplayService itemDisplay)
        {
            _db = db;
            _itemInventory = itemInventory;
            _itemDisplay = itemDisplay;
        }

        public long GetItemCount(string playerId)
        {
            return _db.SearchCount(BuildPlayerItemQuery(playerId));
        }

        public float GetStoragePercentage(long itemCount)
        {
            return itemCount >= MaxItems
                ? 1f
                : (float)itemCount / MaxItems;
        }

        public string GetItemCountText(long itemCount)
        {
            return $"{itemCount} / {MaxItems} Items";
        }

        public bool IsFull(long itemCount)
        {
            return itemCount >= MaxItems;
        }

        public BankItemPage SearchItems(string playerId, string searchText, int pageIndex)
        {
            var matchCount = _db.SearchCount(BuildSearchQuery(playerId, searchText));
            var pagination = GuiPaginationState.Create(matchCount, ItemsPerPage, pageIndex);
            var items = matchCount <= 0
                ? new List<InventoryItem>()
                : _db.Search(BuildSearchQuery(playerId, searchText)
                        .AddPaging(ItemsPerPage, ItemsPerPage * pagination.SelectedPageIndex))
                    .Where(item => item != null)
                    .ToList();

            return new BankItemPage(items, matchCount, pagination.PageNumbers, pagination.SelectedPageIndex);
        }

        private DBQuery<InventoryItem> BuildSearchQuery(string playerId, string searchText)
        {
            var query = BuildPlayerItemQuery(playerId);

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                query.AddFieldSearch(nameof(InventoryItem.Name), searchText, true);
            }

            // Oldest first, so the newest deposits are on the last page and paging is stable between pages.
            return query.OrderBy(nameof(InventoryItem.DepositedTicks));
        }

        public string GetDepositFailure(uint player, uint item)
        {
            var canStore = _itemInventory.CanBePersistentlyStored(player, item);
            if (!string.IsNullOrWhiteSpace(canStore))
                return canStore;

            var playerId = GetObjectUUID(player);
            return IsFull(GetItemCount(playerId))
                ? "Your bank is full."
                : string.Empty;
        }

        public InventoryItem DepositItem(uint player, uint item)
        {
            var dbItem = new InventoryItem
            {
                StorageId = StorageId,
                PlayerId = GetObjectUUID(player),
                Name = GetName(item),
                Tag = GetTag(item),
                Resref = GetResRef(item),
                Quantity = GetItemStackSize(item),
                Data = ObjectPlugin.Serialize(item),
                IconResref = _itemDisplay.GetIconResref(item),
                DepositedTicks = DateTime.UtcNow.Ticks
            };

            _db.Set(dbItem);
            Log.WriteStructured(
                LogGroup.Bank,
                "Bank deposit: PlayerId={PlayerId} InventoryItemId={InventoryItemId} Resref={Resref} Quantity={Quantity}",
                dbItem.PlayerId,
                dbItem.Id,
                dbItem.Resref,
                dbItem.Quantity);
            DestroyObject(item);

            return dbItem;
        }

        public string WithdrawItem(uint player, string inventoryItemId)
        {
            var dbItem = _db.Get<InventoryItem>(inventoryItemId);
            var playerId = GetObjectUUID(player);

            if (dbItem == null || dbItem.PlayerId != playerId || dbItem.StorageId != StorageId)
                return "That item is no longer in your bank.";

            var item = ObjectPlugin.Deserialize(dbItem.Data);
            if (!GetIsObjectValid(item))
                return "That item could not be withdrawn.";

            if (!_itemInventory.FitsInInventory(player, item) || !ObjectPlugin.AcquireItem(player, item))
            {
                DestroyObject(item);
                return "Your inventory is full. Make room and try again.";
            }

            _db.Delete<InventoryItem>(dbItem.Id);
            Log.WriteStructured(
                LogGroup.Bank,
                "Bank withdrawal: PlayerId={PlayerId} InventoryItemId={InventoryItemId} Resref={Resref} Quantity={Quantity}",
                playerId,
                dbItem.Id,
                dbItem.Resref,
                dbItem.Quantity);
            RemoveLegacyItemProperties(item);
            return string.Empty;
        }

        public void SetCityBankId(uint bank, string cityId)
        {
            SetLocalString(bank, CityIdLocalName, cityId);
        }

        public bool NormalizeStorageId(InventoryItem item)
        {
            if (item.StorageId == StorageId)
                return false;

            item.StorageId = StorageId;
            return true;
        }

        public string GetCityBankAccessFailure(uint player, uint bank)
        {
            if (!GetIsPC(player) || GetIsDM(player))
                return "Only players can access this bank.";

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var cityId = GetLocalString(bank, CityIdLocalName);

            if (string.IsNullOrWhiteSpace(cityId))
                return "This bank terminal is not configured for a city.";

            if (dbPlayer.CitizenPropertyId != cityId)
                return "Only citizens may use this terminal.";

            return dbPlayer.PropertyOwedTaxes > 0
                ? $"You owe {dbPlayer.PropertyOwedTaxes} credits in taxes to this city. You cannot use its facilities until these are paid. Use the Citizenship Terminal in City Hall to pay these."
                : string.Empty;
        }

        private DBQuery<InventoryItem> BuildPlayerItemQuery(string playerId)
        {
            return new DBQuery<InventoryItem>()
                .AddFieldSearch(nameof(InventoryItem.StorageId), StorageId, false)
                .AddFieldSearch(nameof(InventoryItem.PlayerId), playerId, false);
        }

        private void RemoveLegacyItemProperties(uint item)
        {
            if (!_itemDisplay.IsLegacyItem(item))
                return;

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                RemoveItemProperty(item, ip);
            }
        }
    }
}
