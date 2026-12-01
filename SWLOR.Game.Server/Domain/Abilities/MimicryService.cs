using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Mimicry lets players with the Combat Analyzer perk witness enemy creatures using their innate
    /// techniques in combat. When the source creature dies, witnesses roll a chance to learn the
    /// technique permanently. Learned techniques can then be equipped (within a slot budget) as
    /// ordinary active ability feats, scaled off the player's stats and the Technique Potency perk.
    /// </summary>
    public class MimicryService : IMimicryService
    {
        // Technique feat -> its cached ability detail. Populated after Ability's cache runs.
        private readonly Dictionary<FeatType, AbilityDetail> _techniques = new();

        // Technique feat -> its feat.2da ICON resref. Resolved once at cache time so the Techniques
        // window never has to read the 2da per-row on open (mirrors how perks cache detail.IconResref).
        private readonly Dictionary<FeatType, string> _techniqueIcons = new();

        // Authored text resolved at boot, before hotbar TLK overrides add resource and recast headers. A hot reload reads the
        // overridden text, so it keeps the old build's (CarryTechniqueDescriptions, AdoptTechniqueDescriptions).
        [ReloadState(ReloadStateKind.Adopted)]
        private readonly Dictionary<FeatType, string> _techniqueDescriptions = new();

        /// <summary>The key the technique descriptions are carried under across a hot reload (<see cref="ReloadCarry"/>).</summary>
        private const string DescriptionCarryKey = "mimicryDescriptions";

        // Source NPC feat -> the technique feat it teaches.
        private readonly Dictionary<FeatType, FeatType> _techniqueByNpcFeat = new();

        // Resistance -> the trait feats that adjust it, and by how much.
        private readonly Dictionary<ResistanceType, Dictionary<FeatType, int>> _traitResistancesByResistance = new();

        private readonly IDBService _db;
        private readonly IQuickCastService _quickCast;
        private readonly IAbilityCatalog _catalog;
        private readonly Lazy<IStatService> _stat;

        public MimicryService(
            IDBService db,
            IQuickCastService quickCast,
            IAbilityCatalog catalog,
            Lazy<IStatService> stat)
        {
            _db = db;
            _quickCast = quickCast;
            _catalog = catalog;
            _stat = stat;
        }

        /// <summary>
        /// Caches technique lookups. Runs on OnModuleCacheAfter so Ability's cache (built on
        /// OnModuleCacheBefore) has already populated every AbilityDetail, including the
        /// Mimicry-specific fields set by AbilityBuilder.MimicryTechnique. A hot reload reruns it after the TLK overrides, so
        /// <see cref="AdoptTechniqueDescriptions"/> puts back the authored descriptions the boot read.
        /// </summary>
        [BootPhase(BootReload.Rerun, AdoptedBy = nameof(AdoptTechniqueDescriptions), CarriedBy = nameof(CarryTechniqueDescriptions))]
        [NWNEventHandler(ScriptName.OnModuleCacheAfter)]
        public void CacheData()
        {
            _techniques.Clear();
            _techniqueByNpcFeat.Clear();
            _techniqueIcons.Clear();
            _techniqueDescriptions.Clear();
            _traitResistancesByResistance.Clear();

            foreach (var (feat, detail) in GetAllAbilityDetails())
            {
                if (!detail.IsMimicryTechnique)
                    continue;

                _techniques[feat] = detail;

                if (detail.MimicrySourceFeat != FeatType.Invalid)
                    _techniqueByNpcFeat[detail.MimicrySourceFeat] = feat;

                if (!detail.IsMimicryTrait)
                    continue;

                foreach (var (resistance, amount) in detail.MimicryTraitResistances)
                {
                    if (!_traitResistancesByResistance.TryGetValue(resistance, out var resistContributors))
                    {
                        resistContributors = new Dictionary<FeatType, int>();
                        _traitResistancesByResistance[resistance] = resistContributors;
                    }

                    resistContributors[feat] = amount;
                }
            }

            // Resolve icons and authored descriptions during boot, before OnModuleLoad publishes
            // hotbar TLK overrides. Get2DAString requires a live engine,
            // so a unit-test harness (no NWNCore.Init) would otherwise throw and abort the technique
            // caching above. Engine-backed presentation data is unused in that harness.
            try
            {
                foreach (var feat in _techniques.Keys)
                {
                    _techniqueIcons[feat] = Get2DAString("feat", "ICON", (int)feat);
                    _techniqueDescriptions[feat] =
                        int.TryParse(Get2DAString("feat", "DESCRIPTION", (int)feat), out var strRef) && strRef > 0
                            ? GetStringByStrRef(strRef)
                            : string.Empty;
                }
            }
            catch
            {
                _techniqueIcons.Clear();
                _techniqueDescriptions.Clear();
            }
        }

        /// <summary>
        /// Sums the resistance adjustments contributed by a creature's equipped Mimicry traits.
        /// </summary>
        public int GetResistanceBonus(uint creature, ResistanceType resistance)
        {
            if (!_traitResistancesByResistance.TryGetValue(resistance, out var contributors))
                return 0;

            if (!GetIsPC(creature) || GetIsDM(creature) || GetIsDMPossessed(creature))
                return 0;

            var dbPlayer = _db.Get<Player>(GetObjectUUID(creature));
            if (dbPlayer == null)
                return 0;

            var potency = GetStatAdjustment(creature, StatType.MimicryTraitPotencyPercent);
            var bonus = 0;
            foreach (var feat in dbPlayer.EquippedTechniques)
            {
                if (contributors.TryGetValue(feat, out var amount))
                    bonus += MimicryTraitRules.ScaleTraitBonus(amount, potency);
            }

            return bonus;
        }

        /// <summary>
        /// Returns the cached feat.2da ICON resref for a technique, resolved once at cache time.
        /// Empty string if the feat is not a registered technique.
        /// </summary>
        public string GetTechniqueIcon(FeatType feat)
        {
            return _techniqueIcons.TryGetValue(feat, out var icon) ? icon : string.Empty;
        }

        /// <summary>
        /// When a hot reload quiesces this build: leaves the authored technique descriptions it read at boot on the module for the
        /// next build (<see cref="AdoptTechniqueDescriptions"/>), which can only read the text the TLK overrides changed. It
        /// changes nothing.
        /// </summary>
        public void CarryTechniqueDescriptions()
        {
            var carry = new JObject();
            foreach (var (feat, description) in _techniqueDescriptions)
                carry[((int)feat).ToString(System.Globalization.CultureInfo.InvariantCulture)] = description;

            ReloadCarry.Put(DescriptionCarryKey, carry.ToString(Formatting.None));
        }

        /// <summary>
        /// On a hot reload, after the rerun <see cref="CacheData"/>: puts back the authored description the old build read for each
        /// technique this build still has. A technique new in this build keeps the text the rerun read.
        /// </summary>
        public void AdoptTechniqueDescriptions()
        {
            var text = ReloadCarry.Take(DescriptionCarryKey);
            if (text == null)
                return;

            foreach (var (key, description) in JObject.Parse(text))
            {
                var feat = (FeatType)int.Parse(key, System.Globalization.CultureInfo.InvariantCulture);
                if (_techniques.ContainsKey(feat))
                    _techniqueDescriptions[feat] = description.Value<string>();
            }
        }

        /// <summary>
        /// Returns authored technique text cached at boot, without the hotbar TLK headers.
        /// Empty string if the feat has no cached description.
        /// </summary>
        public string GetTechniqueDescription(FeatType feat)
        {
            return _techniqueDescriptions.TryGetValue(feat, out var description) ? description : string.Empty;
        }

        /// <summary>
        /// Reads a technique straight from the technique table. The key is not normalised the way
        /// <see cref="GetTechniqueDetail"/> and <see cref="IsTechnique"/> normalise theirs.
        /// </summary>
        public bool TryGetTechnique(FeatType feat, out AbilityDetail detail)
        {
            return _techniques.TryGetValue(feat, out detail);
        }

        /// <summary>
        /// Reads a technique straight from the technique table; throws <see cref="KeyNotFoundException"/> for a feat
        /// that is not a technique, as an indexer on the table does.
        /// </summary>
        public AbilityDetail GetTechnique(FeatType feat)
        {
            return _techniques[feat];
        }

        /// <summary>
        /// Finds the technique a creature's own feat teaches, and its ability detail.
        /// Returns false when the feat teaches nothing or the technique is not registered.
        /// </summary>
        public bool TryGetTechniqueForNpcFeat(FeatType npcFeat, out FeatType technique, out AbilityDetail detail)
        {
            detail = null;
            return _techniqueByNpcFeat.TryGetValue(npcFeat, out technique) &&
                   _techniques.TryGetValue(technique, out detail);
        }

        /// <summary>
        /// Every registered technique with its ability detail, read straight from the technique table without a copy.
        /// </summary>
        public IEnumerable<KeyValuePair<FeatType, AbilityDetail>> EnumerateTechniques()
        {
            return _techniques;
        }

        /// <summary>
        /// Retrieves the cached ability detail for a technique feat, or null if the feat isn't a technique.
        /// </summary>
        public AbilityDetail GetTechniqueDetail(FeatType feat)
        {
            return _techniques.TryGetValue(_quickCast.GetOriginalFeat(feat), out var detail) ? detail : null;
        }

        /// <summary>
        /// Returns true if the given feat is a registered Mimicry technique.
        /// </summary>
        public bool IsTechnique(FeatType feat)
        {
            return _techniques.ContainsKey(_quickCast.GetOriginalFeat(feat));
        }

        /// <summary>
        /// Returns the total number of registered techniques.
        /// </summary>
        public int TechniqueCount => _techniques.Count;

        /// <summary>The unconverted <c>Ability</c> registry.</summary>
        protected virtual IReadOnlyDictionary<FeatType, AbilityDetail> GetAllAbilityDetails() => _catalog.GetAllAbilityDetails();

        /// <summary>The unconverted <c>Stat</c> service.</summary>
        protected virtual int GetStatAdjustment(uint creature, StatType stat) => _stat.Value.GetStatAdjustment(creature, stat);
    }
}
