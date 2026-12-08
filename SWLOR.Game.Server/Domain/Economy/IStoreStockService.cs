using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The NPC stores of the module: the list the boot finds, the marks and prices their stock gets at boot, and the hourly clean-up
    /// of what players sold to them. Static callers reach the container's instance through <c>GameServices.StoreStock</c>; the
    /// event handlers are on <see cref="StoreStockService"/>, and a hot reload carries the store list.
    /// </summary>
    public interface IStoreStockService
    {
        /// <summary>The stores the boot found, in the order the areas list them.</summary>
        IReadOnlyList<uint> Stores { get; }

        /// <summary>
        /// When the module loads, place all stores inside the cache and schedule the cleanup process. It only reads the world, so a
        /// hot reload runs it again (for the cleanup; the store list is carried); <see cref="ProcessStores"/> runs right after it.
        /// </summary>
        void LoadStores();

        /// <summary>
        /// After <see cref="LoadStores"/>, marks every item the stores of the module hold as a store item and adds its increased
        /// price to its base value. Boot only: a second run would raise the prices again.
        /// </summary>
        void ProcessStores();
    }
}
