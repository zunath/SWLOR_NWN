using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Abilities;

/// <summary>
/// The animation clips a DM or tester can preview in game. Static callers reach the container's instance of this interface through
/// <c>GameServices.AnimationPreviewCatalog</c>; the clip table builder and the pure checks are static on
/// <see cref="AnimationPreviewCatalogService"/>, and the module cache handler is on that class.
/// </summary>
public interface IAnimationPreviewCatalogService
{
    /// <summary>
    /// The preview entries of every authored clip and the abilities registered now. Built on demand from the ability
    /// and perk catalogs, which hold the data, so the service keeps no state beyond its clip table.
    /// </summary>
    IReadOnlyList<AnimationPreviewCatalogService.Entry> Entries { get; }

    /// <summary>
    /// Every authored clip by id, built once when the service is built.
    /// </summary>
    IReadOnlyDictionary<string, AnimationClip> Clips { get; }

    /// <summary>
    /// Builds the catalog once when the module caches, so a duplicate or invalid entry stops the boot as it always did.
    /// </summary>
    void CacheCategories();

    /// <summary>
    /// Builds the preview entries of the authored clips and the given abilities, with the categories their skills and perks give.
    /// </summary>
    /// <param name="abilities">The abilities whose animations are bound to a category.</param>
    /// <param name="perks">The perk catalog, for abilities that declare a perk but no combat skill.</param>
    /// <param name="authoredEntries">The authored animation entries; the active ability catalog when null.</param>
    IReadOnlyList<AnimationPreviewCatalogService.Entry> CreateEntries(IEnumerable<AbilityDetail> abilities,
        IReadOnlyDictionary<PerkType, PerkDetail> perks = null,
        IEnumerable<AbilityAnimationEntry> authoredEntries = null);

    /// <summary>
    /// The entries a search text matches, in a category when one is given.
    /// </summary>
    /// <param name="query">The text to find in an entry's name, id or clip name.</param>
    /// <param name="category">The category an entry must belong to, or empty for all.</param>
    /// <param name="entries">The entries to search; the registered entries when null.</param>
    AnimationPreviewCatalogService.Entry[] Search(string query, string category = null,
        IEnumerable<AnimationPreviewCatalogService.Entry> entries = null);

    /// <summary>
    /// Whether a player may preview animations: on a test server anyone, otherwise a DM or admin.
    /// </summary>
    /// <param name="player">The player, or the creature a DM possesses.</param>
    bool CanUse(uint player);

    /// <summary>
    /// Plays an entry's clip on a creature, or its native animation when it has one.
    /// </summary>
    /// <param name="entry">The entry to play.</param>
    /// <param name="creature">The creature to play it on.</param>
    /// <returns>The token of the playback.</returns>
    string Play(AnimationPreviewCatalogService.Entry entry, uint creature);
}
