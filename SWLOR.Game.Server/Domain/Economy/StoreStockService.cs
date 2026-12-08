using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Domain.Economy.StoreItemPricing;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The NPC stores of the module. The two <c>mod_load</c> handlers, the store list and the hourly clean-up used to be static on
    /// <c>StoreManagement</c> and moved here unchanged; the event handlers run on the container's instance. The acquire and sale
    /// handlers stay on <c>StoreManagement</c>, which shares the item mark and price rule through <see cref="StoreItemPricing"/>.
    /// </summary>
    public class StoreStockService : IStoreStockService
    {
        private const int IntervalHours = 1; // Determines the interval at which stores are cleaned. 1 = 1 hour
        // The stores the boot found. Carried, not adopted, on a hot reload: the rerun LoadStores also finds the stores of area
        // instances made since boot (CreateArea copies a template's store with its items unmarked), which the hourly clean-up
        // would empty; the carried list replaces what it found.
        [ReloadState(ReloadStateKind.Carried)]
        [ReloadCarriedFrom("SWLOR.Game.Server.Feature.StoreManagement")]
        private readonly List<uint> _stores = new();

        public IReadOnlyList<uint> Stores => _stores;

        /// <summary>
        /// When the module loads, place all stores inside the cache and schedule the cleanup process. It only reads the
        /// world, so a hot reload runs it again (for the cleanup; the store list is carried); <see cref="ProcessStores"/> runs
        /// right after it.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void LoadStores()
        {
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                for (var store = GetFirstObjectInArea(area); GetIsObjectValid(store); store = GetNextObjectInArea(area))
                {
                    if (GetObjectType(store) != ObjectType.Store)
                        continue;

                    _stores.Add(store);
                }
            }

            Scheduler.ScheduleRepeating(DoCleanStores, TimeSpan.FromHours(IntervalHours));
        }

        /// <summary>
        /// After <see cref="LoadStores"/>, marks every item the stores of the module hold as a store item and adds its
        /// increased price to its base value. Boot only: a second run would raise the prices again.
        /// </summary>
        [BootPhase(BootReload.BootOnly, NothingToAdopt = "The marks and prices stay on the store items in the engine, and the store list is carried.")]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void ProcessStores()
        {
            foreach (var store in _stores)
            {
                for (var item = GetFirstItemInInventory(store); GetIsObjectValid(item); item = GetNextItemInInventory(store))
                {
                    SetLocalBool(item, StoreServiceItem, true);
                    ApplyIncreasedPriceItemProperty(item);
                }
            }
        }

        /// <summary>
        /// Iterates through all the stores and destroys any non-store items.
        /// </summary>
        private void DoCleanStores()
        {
            foreach (var store in _stores)
            {
                var count = 0;
                for (var item = GetFirstItemInInventory(store); GetIsObjectValid(item); item = GetNextItemInInventory(store))
                {
                    if (GetLocalBool(item, StoreServiceItem))
                        continue;

                    DestroyObject(item);
                    count++;
                }

                Log.Write(LogGroup.StoreCleanup, $"Store cleaned: {GetName(store)}. Items destroyed: {count}");
            }
        }
    }
}
