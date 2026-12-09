namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// What the item cache asks about a spawned item while it caches a resref: the icon, whether it is a legacy item and
    /// whether the economy restricts it. Foundation owns the interface and Items answers it (<c>IItemDisplayService</c>
    /// extends it; supply rule 2 of MaintainabilityRefactorDomainOrder.md), so the cache needs nothing from the item service.
    /// </summary>
    public interface IItemCacheInfo
    {
        /// <summary>
        /// Retrieves the icon used on the UIs. Every returned resref is verified to exist as a
        /// texture; unresolvable icons fall back to the base item's default icon and finally to
        /// a generic icon so NUI never renders a red missing-texture X.
        /// </summary>
        /// <param name="item">The item to retrieve the icon for.</param>
        /// <returns>A resref of the icon to use.</returns>
        string GetIconResref(uint item);

        /// <summary>
        /// Determines if an item is a legacy item.
        /// </summary>
        /// <param name="item">The item to check.</param>
        /// <returns>true if item is legacy, false otherwise</returns>
        bool IsLegacyItem(uint item);

        /// <summary>
        /// Determines whether an item should be hidden from player-facing economy surfaces (contract
        /// objective search, and any future market-style blueprint pickers). Combines creature base
        /// types, the reserved NPC name prefixes, an explicit blueprint opt-out flag, and the absence
        /// of a real inventory icon. This is the single source of truth; callers must not re-derive it.
        /// </summary>
        /// <param name="item">The item to classify.</param>
        /// <returns>true if the item is NPC/creature/internal and should not be shown to players.</returns>
        bool IsEconomyRestricted(uint item);
    }
}
