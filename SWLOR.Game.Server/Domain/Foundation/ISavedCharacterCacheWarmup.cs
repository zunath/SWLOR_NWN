namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// Foundation's port for the caches the game's rule services fill on first use. Worker threads upgrade the saved
/// characters, so <see cref="ISavedCharacterDataService.Load()"/> fills them on the main thread first through this port,
/// which a content class answers (<c>SavedCharacterGameRules</c>).
/// </summary>
public interface ISavedCharacterCacheWarmup
{
    /// <summary>Reads the rules that fill a cache on first use, on the main thread.</summary>
    void FillCaches();
}
