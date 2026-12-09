using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Items: the icons the UIs draw for an item, the economy flags and whether an item is a legacy item. It extends the item
    /// cache's questions (<see cref="IItemCacheInfo"/>: the icon, the legacy flag and the economy flag of a spawned item),
    /// which Foundation owns.
    /// </summary>
    public interface IItemDisplayService : IItemCacheInfo
    {
        /// <summary>
        /// Retrieves the icon layers to draw on top of each other, bottom first. Three-part weapons such as
        /// lightsabers have one icon per model part, and their base icon shows only the bottom part; every other
        /// item has a single layer, the same as <see cref="GetIconResref"/>.
        /// </summary>
        /// <param name="item">The item to retrieve the icon layers for.</param>
        /// <returns>The bottom, middle and top icons of a three-part weapon, otherwise the single icon.</returns>
        string[] GetIconLayers(uint item);

        /// <summary>
        /// Determines whether an item has a real inventory icon, as opposed to falling back to the
        /// generic placeholder icon. Items with no real icon are almost always internal, prop, or
        /// creature items that should not appear on player-facing economy surfaces.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>true if a real icon resource resolved, false if the generic fallback was used.</returns>
        bool HasInventoryIcon(uint item);

        /// <summary>
        /// Data-only form of the shared economy classifier. Builder tools use this overload while
        /// inspecting UTI data that has not been instantiated by the game engine.
        /// </summary>
        bool IsEconomyRestricted( BaseItem baseItem, string name, bool noEconomy, bool hasInventoryIcon);

        /// <summary>
        /// The name-based portion of <see cref="IsEconomyRestricted"/>, split out so it can be unit
        /// tested without spawning an item. A blank name denotes an internal/unfinished blueprint.
        /// </summary>
        /// <param name="name">The item's display name.</param>
        /// <returns>true if the name marks the item as NPC-only or internal.</returns>
        bool IsEconomyRestrictedName(string name);
    }
}
