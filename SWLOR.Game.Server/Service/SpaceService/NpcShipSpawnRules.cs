using System;
using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// Reads the test-server /spawnnpc command and finds the NPC ships it names among the generated presets
    /// (RevampNpcShipCatalog): an exact creature tag, else an exact ship name, else every ship whose name and tag
    /// hold all of the words.
    /// </summary>
    public static class NpcShipSpawnRules
    {
        /// <summary>The most ships one command spawns.</summary>
        public const int MaxCount = 5;

        /// <summary>The most matches listed when a search names several ships.</summary>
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
                    error = $"Spawn 1 to {MaxCount} ships at a time.";
                    return false;
                }

                count = parsed;
            }

            query = string.Join(" ", words);
            if (query.Length == 0)
            {
                error = "Name the ship or give its tag, such as /spawnnpc Derriphan Destroyer or /spawnnpc t1fighter 3.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// The ships <paramref name="query"/> names, ordered by level then tag: the ship with that tag; else every ship
        /// with that name (the same name can sit on several tiers); else every ship whose name and tag hold all of
        /// the query's words. Case is ignored.
        /// </summary>
        public static List<ShipNpcEntry> Find(IEnumerable<ShipNpcEntry> ships, string query)
        {
            var list = ships.ToList();
            var text = (query ?? string.Empty).Trim();
            if (text.Length == 0)
                return new List<ShipNpcEntry>();

            var byTag = list.Where(x => string.Equals(x.CreatureTag, text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byTag.Count > 0)
                return byTag;

            var byName = list.Where(x => string.Equals(x.Name, text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byName.Count > 0)
                return Order(byName);

            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return Order(list.Where(x => words.All(w =>
                (x.Name ?? string.Empty).Contains(w, StringComparison.OrdinalIgnoreCase) ||
                x.CreatureTag.Contains(w, StringComparison.OrdinalIgnoreCase))));
        }

        /// <summary>One ship as the command lists it: "Derriphan Destroyer (sithcap2): level 65 Capital Boss Gunship".</summary>
        public static string Describe(ShipNpcEntry ship) =>
            $"{ship.Name} ({ship.CreatureTag}): level {ship.Level} {ship.Size} {ship.Difficulty} {ship.Role}";

        private static List<ShipNpcEntry> Order(IEnumerable<ShipNpcEntry> ships) =>
            ships.OrderBy(x => x.Level).ThenBy(x => x.CreatureTag, StringComparer.Ordinal).ToList();
    }
}
