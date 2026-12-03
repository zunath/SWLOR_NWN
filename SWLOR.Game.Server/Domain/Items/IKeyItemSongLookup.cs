using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The music category of the collectible song a key item tracks. Items owns the interface and <c>IMusicService</c> extends it
    /// (supply rule 2 of MaintainabilityRefactorDomainOrder.md), so the key item icons need nothing from the world domain above them.
    /// </summary>
    public interface IKeyItemSongLookup
    {
        /// <summary>
        /// Looks up the collectible song a Music key item tracks.
        /// </summary>
        /// <param name="keyItem">The key item.</param>
        /// <param name="category">The song's music category, when the key item tracks a collectible song.</param>
        /// <returns>True when the key item tracks a collectible song.</returns>
        bool TryGetSongCategory(KeyItemType keyItem, out KeyItemSongCategory category);
    }
}
