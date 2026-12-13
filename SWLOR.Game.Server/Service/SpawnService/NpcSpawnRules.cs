using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Service.SpawnService
{
    /// <summary>
    /// Reads the test-server /spawnnpc command and finds the NPCs it names. In space the candidates are the NPC ship
    /// presets (RevampNpcShipCatalog); on foot they are the module's creature blueprints (the DM creator's custom
    /// creature palette) without the ships. A search finds an exact tag or resref, else an exact name, else every
    /// candidate whose name and tag hold all of the words.
    /// </summary>
    public static class NpcSpawnRules
    {
        /// <summary>The most NPCs one command spawns.</summary>
        public const int MaxCount = 5;

        /// <summary>The most matches listed when a search names several NPCs.</summary>
        public const int MaxListed = 15;

        /// <summary>
        /// Splits the arguments into the search and the count: a whole number at the end is the count (1 to
        /// <see cref="MaxCount"/>), otherwise the count is 1. False, with the reason, when nothing is searched for or the
        /// count is out of range.
        /// </summary>
        public static bool TryParse(string[] args, out string query, out int count, out string error)
        {
            var words = (args ?? Array.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
            count = 1;
            error = string.Empty;

            if (words.Count > 1 && int.TryParse(words[^1], out var parsed))
            {
                words.RemoveAt(words.Count - 1);
                if (parsed < 1 || parsed > MaxCount)
                {
                    query = string.Join(" ", words);
                    error = $"Spawn 1 to {MaxCount} NPCs at a time.";
                    return false;
                }

                count = parsed;
            }

            query = string.Join(" ", words);
            if (query.Length == 0)
            {
                error = "Name the NPC or give its tag, such as /spawnnpc kath hound or /spawnnpc kath_hound 3. In space it spawns NPC ships.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// The candidates <paramref name="query"/> names, in the order given: the one whose key (tag or resref) it is;
        /// else every one with that name (the same name can sit on several blueprints); else every one whose name and
        /// key hold all of the query's words. Case is ignored.
        /// </summary>
        public static List<T> Find<T>(IEnumerable<T> candidates, string query, Func<T, string> key, Func<T, string> name)
        {
            var list = candidates.ToList();
            var text = (query ?? string.Empty).Trim();
            if (text.Length == 0)
                return new List<T>();

            var byKey = list.Where(x => string.Equals(key(x), text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byKey.Count > 0)
                return byKey;

            var byName = list.Where(x => string.Equals(name(x), text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byName.Count > 0)
                return byName;

            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return list.Where(x => words.All(w =>
                (name(x) ?? string.Empty).Contains(w, StringComparison.OrdinalIgnoreCase) ||
                (key(x) ?? string.Empty).Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        /// <summary>The NPC ships /spawnnpc searches in space, ordered by level then tag.</summary>
        public static List<ShipNpcEntry> Ships(IEnumerable<ShipNpcEntry> ships) =>
            ships.OrderBy(x => x.Level).ThenBy(x => x.CreatureTag, StringComparer.Ordinal).ToList();

        /// <summary>
        /// The creatures /spawnnpc searches on foot: each creature blueprint once, without the NPC ships (they only
        /// fly in space), ordered by name then resref.
        /// </summary>
        public static List<DMBlueprint> GroundCreatures(IEnumerable<DMBlueprint> blueprints, IEnumerable<ShipNpcEntry> ships)
        {
            var shipTags = new HashSet<string>(ships.Select(x => x.CreatureTag), StringComparer.OrdinalIgnoreCase);
            return blueprints
                .Where(x => !shipTags.Contains(x.Resref))
                .GroupBy(x => x.Resref, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.First())
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Resref, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>One ship as the command lists it: "Derriphan Destroyer (sithcap2): level 65 Capital Boss Gunship".</summary>
        public static string Describe(ShipNpcEntry ship) =>
            $"{ship.Name} ({ship.CreatureTag}): level {ship.Level} {ship.Size} {ship.Difficulty} {ship.Role}";

        /// <summary>
        /// One creature as the command lists it: its name, resref and palette category, then the challenge rating and
        /// faction the palette gives, when it gives them.
        /// </summary>
        public static string Describe(DMBlueprint creature)
        {
            var text = $"{creature.Name} ({creature.Resref}): {creature.CategoryPath}";
            if (creature.ChallengeRating.HasValue)
                text += ", CR " + creature.ChallengeRating.Value.ToString("0.##", CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(creature.Faction))
                text += ", " + creature.Faction;
            return text;
        }
    }
}
