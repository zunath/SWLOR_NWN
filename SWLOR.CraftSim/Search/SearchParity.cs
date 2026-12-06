using System.Collections.Concurrent;
using SWLOR.CraftSim.Play;
using SWLOR.CraftSim.Rng;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.CraftService.Minigame.Search;

namespace SWLOR.CraftSim.Search
{
    /// <summary>What many boards played by one scavenger came to.</summary>
    /// <param name="Runs">Boards played.</param>
    /// <param name="OrdinaryFinds">Searches that found something, over all the boards.</param>
    /// <param name="DeeperFinds">Dig Deeper attempts that found something.</param>
    /// <param name="Attempts">Searches and Dig Deeper attempts made, which pay Gathering XP.</param>
    /// <param name="SuccessfulAttempts">Attempts that found something.</param>
    /// <param name="Sifts">Sifts made.</param>
    /// <param name="Digs">Dig Deeper attempts made.</param>
    /// <param name="Spoiled">Spots a dig ruined.</param>
    /// <param name="Actions">Actions taken, which is every search spent.</param>
    /// <param name="DeeperBoards">Boards that had at least one Dig Deeper find, which is every board a Jackpot pays on.</param>
    /// <param name="BoardPatterns">
    /// The boards by the order of what their actions paid: each distinct order, one <see cref="SearchActionPay"/> digit an action, with the
    /// number of boards played that way. The XP of a board can then be paid as the game pays it, in order as the visit's pace reaches each
    /// action (<see cref="SearchRules.PacedXp"/>). A board has a few actions, so a case holds a few hundred orders whatever its runs. Null
    /// when not recorded.
    /// </param>
    public readonly record struct SearchSample(
        int Runs, int OrdinaryFinds, int DeeperFinds, int Attempts, int SuccessfulAttempts, int Sifts, int Digs, int Spoiled, int Actions, int DeeperBoards = 0,
        IReadOnlyDictionary<string, int> BoardPatterns = null)
    {
        public double DeeperBoardShare => Runs == 0 ? 0 : DeeperBoards / (double)Runs;
        public double Finds => Runs == 0 ? 0 : (OrdinaryFinds + DeeperFinds) / (double)Runs;
        public double Ordinary => Runs == 0 ? 0 : OrdinaryFinds / (double)Runs;
        public double Deeper => Runs == 0 ? 0 : DeeperFinds / (double)Runs;
        public double AttemptsPerBoard => Runs == 0 ? 0 : Attempts / (double)Runs;
        public double SuccessesPerBoard => Runs == 0 ? 0 : SuccessfulAttempts / (double)Runs;
        public double FailuresPerBoard => Runs == 0 ? 0 : (Actions - SuccessfulAttempts) / (double)Runs;
        public double SiftsPerBoard => Runs == 0 ? 0 : Sifts / (double)Runs;
        public double DigsPerBoard => Runs == 0 ? 0 : Digs / (double)Runs;
        public double SpoiledPerBoard => Runs == 0 ? 0 : Spoiled / (double)Runs;
        public double ActionsPerBoard => Runs == 0 ? 0 : Actions / (double)Runs;

        /// <summary>Two samples are equal when their counts are and their boards hold the same actions in the same order.</summary>
        public bool Equals(SearchSample other) =>
            Runs == other.Runs && OrdinaryFinds == other.OrdinaryFinds && DeeperFinds == other.DeeperFinds && Attempts == other.Attempts &&
            SuccessfulAttempts == other.SuccessfulAttempts && Sifts == other.Sifts && Digs == other.Digs && Spoiled == other.Spoiled &&
            Actions == other.Actions && DeeperBoards == other.DeeperBoards && SamePatterns(BoardPatterns, other.BoardPatterns);

        public override int GetHashCode() =>
            HashCode.Combine(Runs, OrdinaryFinds, DeeperFinds, Attempts, SuccessfulAttempts, Sifts, Digs, HashCode.Combine(Spoiled, Actions, DeeperBoards));

        private static bool SamePatterns(IReadOnlyDictionary<string, int> first, IReadOnlyDictionary<string, int> second) =>
            first == null || second == null
                ? first == null && second == null
                : first.Count == second.Count && first.All(pattern => second.TryGetValue(pattern.Key, out var boards) && boards == pattern.Value);

        /// <summary>The digit of one action in a board's pattern.</summary>
        public static char PatternDigit(SearchActionPay pay) => (char)('0' + (int)pay);

        /// <summary>What the action of a pattern digit paid.</summary>
        public static SearchActionPay PayOf(char digit) => (SearchActionPay)(digit - '0');
    }

    /// <summary>One case of the Search study: a Gathering rank, a site level, a scavenger's perks and a player.</summary>
    public readonly record struct SearchKey(int Rank, int SiteLevel, SearchPlayerKind Player, SearchEffects Effects);

    /// <summary>
    /// Plays the Search board against the sites of the game and remembers each case, so the tables of one report share their boards. Every
    /// case takes its dice from its own stream of the seed, so a table repeats exactly whatever order the cases ran in.
    /// </summary>
    public sealed class SearchParity
    {
        private readonly ConcurrentDictionary<SearchKey, SearchSample> _samples = new();

        public SearchParity(int runs, int seed)
        {
            if (runs < 1)
                throw new ArgumentOutOfRangeException(nameof(runs), "A case needs at least one board.");

            Runs = runs;
            Seed = seed;
        }

        /// <summary>Boards played for each case.</summary>
        public int Runs { get; }

        public int Seed { get; }

        public SearchSample Sample(int rank, int siteLevel, SearchPlayerKind player, SearchEffects effects = null) =>
            Sample(new SearchKey(rank, siteLevel, player, effects ?? SearchEffects.None));

        public SearchSample Sample(SearchKey key) => _samples.GetOrAdd(key, Play);

        /// <summary>Plays every case in parallel, so the tables that follow only read.</summary>
        public void Prepare(IEnumerable<SearchKey> keys)
        {
            Parallel.ForEach(keys.Distinct(), key => Sample(key));
        }

        /// <summary>One board played to its end.</summary>
        public static SearchEngine PlayBoard(SearchSetup setup, SearchPlayerKind player, IMinigameRandom random)
        {
            var engine = new SearchEngine(random, setup);
            CraftPlayer.Play(engine, new SearchPlayer(player), BoardActionLimit);
            return engine;
        }

        /// <summary>
        /// One board played to its end as <see cref="PlayBoard(SearchSetup, SearchPlayerKind, IMinigameRandom)"/> plays it, with what each
        /// action pays recorded in order into <paramref name="actions"/>.
        /// </summary>
        public static SearchEngine PlayBoard(SearchSetup setup, SearchPlayerKind player, IMinigameRandom random, List<SearchActionPay> actions)
        {
            var engine = new SearchEngine(random, setup);
            var policy = new SearchPlayer(player);
            while (engine.Status == MinigameStatus.InProgress && engine.Turn < BoardActionLimit)
            {
                var action = policy.Choose(engine);
                if (action == null || !engine.Perform(action).Performed)
                    break;

                var last = engine.Last;
                actions.Add(!last.PaysXp ? SearchActionPay.Nothing : last.IsFind ? SearchActionPay.Find : SearchActionPay.Quarter);
            }

            return engine;
        }

        private const int BoardActionLimit = 40;

        private SearchSample Play(SearchKey key)
        {
            var setup = SearchSetup.ForRank(key.Rank, key.SiteLevel, key.Effects);
            var stream = Stream(key);
            int ordinary = 0, deeper = 0, attempts = 0, successes = 0, sifts = 0, digs = 0, spoiled = 0, actions = 0, deeperBoards = 0;
            var patterns = new Dictionary<string, int>();
            var board = new List<SearchActionPay>();
            for (var run = 0; run < Runs; run++)
            {
                var random = SimMinigameRandom.ForRun(Seed, SimStreams.Adaptive, stream, run);
                board.Clear();
                var engine = PlayBoard(setup, key.Player, random, board);
                var pattern = new string(board.Select(SearchSample.PatternDigit).ToArray());
                patterns[pattern] = patterns.TryGetValue(pattern, out var boards) ? boards + 1 : 1;
                ordinary += engine.OrdinaryFinds;
                deeper += engine.DeeperFinds;
                deeperBoards += engine.DeeperFinds > 0 ? 1 : 0;
                attempts += engine.Attempts;
                successes += engine.SuccessfulAttempts;
                sifts += engine.Sifts;
                actions += engine.Turn;
                for (var spot = 0; spot < SearchBoard.Spots; spot++)
                {
                    digs += engine.DigsAt(spot);
                    if (engine.IsSpoiled(spot))
                        spoiled++;
                }
            }

            return new SearchSample(Runs, ordinary, deeper, attempts, successes, sifts, digs, spoiled, actions, deeperBoards, patterns);
        }

        /// <summary>A number that names the case, the same on every machine: FNV-1a over the case's numbers.</summary>
        internal static int Stream(SearchKey key)
        {
            unchecked
            {
                var effects = key.Effects;
                var hash = 2166136261u;
                foreach (var part in new[]
                         {
                             key.Rank, key.SiteLevel, (int)key.Player, effects.ExtraPromisingSpots, effects.DigRiskPercent,
                             effects.DigFindBonus, effects.SearchChanceDelta, effects.DeeperWeightBonus
                         })
                {
                    for (var shift = 0; shift < 32; shift += 8)
                        hash = (hash ^ (uint)((part >> shift) & 0xFF)) * 16777619u;
                }

                return (int)hash;
            }
        }
    }
}
