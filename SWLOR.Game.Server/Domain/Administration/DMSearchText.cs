using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Administration
{
    /// <summary>
    /// Case-insensitive text matching shared by the DM chooser, creator, and player search.
    /// </summary>
    public static class DMSearchText
    {
        private static readonly ImmutableArray<char> Separators = ImmutableArray.Create(' ', '\t');

        /// <summary>
        /// Splits a search into the words that must each be found.
        /// </summary>
        /// <param name="search">The text the DM typed.</param>
        public static IReadOnlyList<string> GetTerms(string search)
        {
            if (string.IsNullOrWhiteSpace(search))
                return new List<string>();

            return search
                .Split(ImmutableCollectionsMarshal.AsArray(Separators), StringSplitOptions.RemoveEmptyEntries)
                .Select(term => term.Trim())
                .Where(term => term.Length > 0)
                .ToList();
        }

        /// <summary>
        /// Returns true when every term appears in at least one of the fields. No terms matches everything.
        /// </summary>
        /// <param name="terms">The search terms from <see cref="GetTerms"/>.</param>
        /// <param name="fields">The values to search, such as name, tag, and resref.</param>
        public static bool Matches(IReadOnlyList<string> terms, params string[] fields)
        {
            foreach (var term in terms)
            {
                var found = false;
                foreach (var field in fields)
                {
                    if (!string.IsNullOrEmpty(field) &&
                        field.Contains(term, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Returns true when every search word starts a word in at least one of the fields, following the
        /// database's partial-match rules. Use this where live and stored records must match the same search alike.
        /// </summary>
        /// <param name="search">The text the DM typed.</param>
        /// <param name="fields">The values to search.</param>
        public static bool MatchesWordStarts(string search, params string[] fields)
        {
            var storedWords = fields
                .Where(field => !string.IsNullOrEmpty(field))
                .SelectMany(PartialMatchSearchText.GetWords)
                .ToList();

            return PartialMatchSearchText.GetWords(search)
                .All(word => storedWords.Any(storedWord => PartialMatchSearchText.MatchesWord(word, storedWord)));
        }
    }
}
