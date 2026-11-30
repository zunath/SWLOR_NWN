using System.Collections.Generic;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Mimicry lets players with the Combat Analyzer perk witness enemy creatures using their innate
    /// techniques in combat. When the source creature dies, witnesses roll a chance to learn the
    /// technique permanently. Learned techniques can then be equipped (within a slot budget) as
    /// ordinary active ability feats, scaled off the player's stats and the Technique Potency perk.
    /// </summary>
    public interface IMimicryService
    {
        /// <summary>
        /// Caches technique lookups. Runs on OnModuleCacheAfter so Ability's cache (built on
        /// OnModuleCacheBefore) has already populated every AbilityDetail, including the
        /// Mimicry-specific fields set by AbilityBuilder.MimicryTechnique.
        /// </summary>
        void CacheData();

        /// <summary>
        /// Sums the resistance adjustments contributed by a creature's equipped Mimicry traits.
        /// </summary>
        int GetResistanceBonus(uint creature, ResistanceType resistance);

        /// <summary>
        /// Returns the cached feat.2da ICON resref for a technique, resolved once at cache time.
        /// Empty string if the feat is not a registered technique.
        /// </summary>
        string GetTechniqueIcon(FeatType feat);

        /// <summary>
        /// Returns authored technique text cached at boot, without the hotbar TLK headers.
        /// Empty string if the feat has no cached description.
        /// </summary>
        string GetTechniqueDescription(FeatType feat);

        /// <summary>
        /// Reads a technique straight from the technique table. The key is not normalised the way
        /// <see cref="GetTechniqueDetail"/> and <see cref="IsTechnique"/> normalise theirs.
        /// </summary>
        bool TryGetTechnique(FeatType feat, out AbilityDetail detail);

        /// <summary>
        /// Reads a technique straight from the technique table; throws <see cref="KeyNotFoundException"/> for a feat
        /// that is not a technique, as an indexer on the table does.
        /// </summary>
        AbilityDetail GetTechnique(FeatType feat);

        /// <summary>
        /// Finds the technique a creature's own feat teaches, and its ability detail.
        /// Returns false when the feat teaches nothing or the technique is not registered.
        /// </summary>
        bool TryGetTechniqueForNpcFeat(FeatType npcFeat, out FeatType technique, out AbilityDetail detail);

        /// <summary>
        /// Every registered technique with its ability detail, read straight from the technique table without a copy.
        /// </summary>
        IEnumerable<KeyValuePair<FeatType, AbilityDetail>> EnumerateTechniques();

        /// <summary>
        /// Retrieves the cached ability detail for a technique feat, or null if the feat isn't a technique.
        /// </summary>
        AbilityDetail GetTechniqueDetail(FeatType feat);

        /// <summary>
        /// Returns true if the given feat is a registered Mimicry technique.
        /// </summary>
        bool IsTechnique(FeatType feat);

        /// <summary>
        /// Returns the total number of registered techniques.
        /// </summary>
        int TechniqueCount { get; }
    }
}
