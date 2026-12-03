using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The icon a key item shows in the Key Items window. Static callers reach the container's instance of this interface through
    /// <c>GameServices.KeyItemIcon</c>; the resref constants and the icon tables are static on <see cref="KeyItemIconService"/>.
    /// </summary>
    public interface IKeyItemIconService
    {
        /// <summary>
        /// The icon resref of a key item: its own icon for a quest item, document or key, one of six for a map, one of six for a field
        /// note (by how it is acquired) and one per category for a song. An inactive key item has none.
        /// </summary>
        /// <param name="keyItem">The key item.</param>
        /// <returns>The resref, or an empty string for an inactive key item.</returns>
        string GetIconResref(KeyItemType keyItem);
    }
}
