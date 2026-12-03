using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The droid instruction rules: which instruction ranks a droid can use, how many AI slots they take and which are active.
    /// Static callers reach the container's instance of <see cref="IDroidInstructionsService"/> through
    /// <c>GameServices.DroidInstructions</c>.
    /// </summary>
    public class DroidInstructionsService : IDroidInstructionsService
    {
        private readonly IPerkService _perk;
        private readonly IDroidInstructionsRegistry _registry;

        public DroidInstructionsService(
            IPerkService perk,
            IDroidInstructionsRegistry registry)
        {
            _perk = perk;
            _registry = registry;
        }

        /// <summary>
        /// Gives the companion lookup these rules for its droid controller reader. The lookup is built before the perks, so it
        /// cannot take them by its constructor. A reload runs boot handlers that rerun, so the new build's lookup gets the new
        /// build's rules before the first droid read.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterInstructions()
        {
            _registry.RegisterInstructions(this);
        }

        public bool TryGetLevel(DroidPerk instruction, out PerkLevel level)
        {
            level = null;
            return instruction != null && instruction.Level > 0 &&
                   _perk.TryGetPerkDetails(instruction.Perk, out var detail) && detail.IsActive &&
                   detail.PerkLevels.TryGetValue(instruction.Level, out level) &&
                   level.DroidAISlots > 0 && _perk.GetPerkLevelTier(instruction.Perk, instruction.Level) > 0;
        }

        public bool TryNormalize(DroidPerk instruction, out DroidPerk normalized)
        {
            normalized = null;
            if (instruction == null || instruction.Level <= 0 ||
                !_perk.TryGetPerkDetails(instruction.Perk, out var detail) || !detail.IsActive)
                return false;

            var rank = detail.PerkLevels.Keys.Where(rank => rank <= instruction.Level &&
                    TryGetLevel(new DroidPerk(instruction.Perk, rank), out _))
                .DefaultIfEmpty(0).Max();
            if (rank <= 0)
                return false;

            normalized = new DroidPerk(instruction.Perk, rank);
            return true;
        }

        public int GetSlots(IEnumerable<DroidPerk> instructions)
        {
            return instructions.Sum(instruction => TryGetLevel(instruction, out var level) ? level.DroidAISlots : 0);
        }

        public List<DroidPerk> SelectActive(IEnumerable<DroidPerk> instructions, int tier, int slots)
        {
            var selected = new List<DroidPerk>();
            foreach (var group in instructions.Where(instruction => TryGetLevel(instruction, out _) &&
                         _perk.GetPerkLevelTier(instruction.Perk, instruction.Level) <= tier)
                         .GroupBy(instruction => instruction.Perk))
            {
                // Keep one rank per ability. Lower ranks remain learned for reprogramming.
                var instruction = group.OrderByDescending(value => value.Level).First();
                TryGetLevel(instruction, out var level);
                if (level.DroidAISlots > slots)
                    continue;
                slots -= level.DroidAISlots;
                selected.Add(new DroidPerk(instruction.Perk, instruction.Level));
            }
            return selected;
        }

        public bool Normalize(ConstructedDroid droid, int tier, int slots)
        {
            var learned = NormalizeList(droid.LearnedPerks);
            var active = NormalizeList(droid.ActivePerks);
            foreach (var instruction in active)
                if (!learned.Any(value => value.Perk == instruction.Perk && value.Level == instruction.Level))
                    learned.Add(new DroidPerk(instruction.Perk, instruction.Level));

            active = SelectActive(active, tier, slots);
            var changed = !AreEqual(droid.LearnedPerks, learned) || !AreEqual(droid.ActivePerks, active);
            droid.LearnedPerks = learned;
            droid.ActivePerks = active;
            return changed;
        }

        private List<DroidPerk> NormalizeList(IEnumerable<DroidPerk> instructions)
        {
            var result = new List<DroidPerk>();
            foreach (var instruction in instructions ?? Enumerable.Empty<DroidPerk>())
                if (TryNormalize(instruction, out var normalized) &&
                    !result.Any(value => value.Perk == normalized.Perk && value.Level == normalized.Level))
                    result.Add(normalized);
            return result;
        }

        private static bool AreEqual(IReadOnlyList<DroidPerk> left, IReadOnlyList<DroidPerk> right)
        {
            return left != null && left.Count == right.Count &&
                   left.Zip(right).All(pair => pair.First != null &&
                       pair.First.Perk == pair.Second.Perk && pair.First.Level == pair.Second.Level);
        }
    }
}
