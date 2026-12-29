namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the registered item use actions, the item definition cache they read and the repair of the activation action of
    /// scripted items. A part of <see cref="IItemService"/>.
    /// </summary>
    public interface IItemUseService
    {
        /// <summary>
        /// When the module loads, all item details are loaded into the cache. It runs just before <see cref="IItemService.CacheData"/> in the same pass.
        /// </summary>
        void CacheItemDefinitions();

        /// <summary>
        /// Ensure saved and newly acquired scripted items expose their declared activation action.
        /// </summary>
        void EnsureAcquiredItemActivation();

        /// <summary>
        /// When a player enters the module, repairs the activation action of every scripted item in their inventory and in the bags they carry.
        /// </summary>
        void EnsureInventoryItemActivations();

        /// <summary>
        /// When a registered item is used, run its scripted action instead of native behavior.
        /// </summary>
        void UseItem();
    }
}
