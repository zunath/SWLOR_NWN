using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.CraftService.Minigame.Search;

/// <summary>
/// The numbers of the Search board. Every value here is a starting value for the simulator to tune; the engine and the setup read
/// them and nothing else, so a tuning pass changes this file (and the rank schedule in <see cref="CraftRankMilestones"/>) only.
/// How many searches a scavenger gets, how many spots are promising and how often a Search of promising ground finds come from
/// Gathering rank; they replaced Hard Look and Perception (<see cref="SearchSetup.ForRank"/>).
/// </summary>
public static class SearchRules
{
    // The ground. A Search finds with this chance, by the ground at the spot. Promising ground is the point of Sifting: it finds
    // several times as often as ordinary ground (3.6 times at Gathering 0, 5.4 times at Gathering 40), at the chance the rank gives
    // (CraftRankMilestones.PromisingChanceForRank, 29% to 43%).
    public const int OrdinaryChance = 8;
    public const int MinimumChance = 1;
    public const int MaximumChance = 95;

    // Dig Deeper. It searches a spot that was already searched, once more, with much better odds of a rare item. Each dig at the same spot risks ruining it:
    // the risk is DigRiskBase for the first dig and DigRiskStep more for each dig before it, kept to DigRiskMaximum. A dig that does
    // not ruin the spot finds with DigFindChance percent; the find rolls the loot table with its rare entries favoured (ScavengeLoot).
    public const int DigRiskBase = 30;
    public const int DigRiskStep = 20;
    public const int DigRiskMaximum = 90;
    public const int DigFindChance = 20;
    public const int MaximumDigFindChance = 95;

    // The pace of the board. An action takes the player this many seconds, reading the previews included; the CraftSim study and the
    // XP multipliers below assume it. The player is never held back: the lifecycle pays the board's XP at the share of this pace the
    // visit has kept (PaceShare), so fast clicking cannot finish a board in seconds and be paid the multiplier for it.
    public const double ActionSeconds = 3.0;

    // Quick Search. It takes as long as today's search: the old code played one two-second get-low animation for the whole visit, before
    // its one or two attempts, so a second attempt added no time.
    public const double QuickSearchSeconds = 2.0;

    // The multiplier on the XP of a Search or Dig Deeper attempt (see CraftMinigameXp), by the site's level: the least that keeps the
    // CraftSim XP-rate check passing at the site level. A Quick Search visit takes two seconds of animation however many attempts it
    // makes; the board takes ActionSeconds an action and has more attempts for the time, so each attempt pays less than a Quick Search
    // attempt. 1.0 at every level pays the Quick Search XP per attempt. Level 0 sites (no perk, no tier) use the level 1 value.
    public const double XpMultiplierLevel1 = 0.70;
    public const double XpMultiplierLevel2 = 0.75;
    public const double XpMultiplierLevel3 = 0.80;
    public const double XpMultiplierLevel4 = 0.85;
    public const double XpMultiplierLevel5 = 0.85;

    /// <summary>
    /// The Gathering XP of one action: what the site pays against the scavenger's rank (a success pays all of
    /// <paramref name="deltaXp"/>, a failure a quarter of it, as scavenging always did), times the board's multiplier for the site's level.
    /// A Sift finds nothing, so it pays the quarter an attempt that finds nothing pays.
    /// </summary>
    public static int AttemptXp(int deltaXp, int siteLevel, bool success) =>
        CraftMinigameXp.ScaleBaseXp(success ? deltaXp : deltaXp / 4, XpMultiplierForLevel(siteLevel));

    /// <summary>
    /// The share, from 0 to 1, of a board's XP that a visit of <paramref name="actionsTaken"/> actions lasting
    /// <paramref name="elapsedSeconds"/> since the window opened has earned: all of it at or slower than <see cref="ActionSeconds"/> an
    /// action, and in proportion to the time below that. No actions or no time earns none, so nothing divides by zero. This is the
    /// steady-pace form of <see cref="PacedXp"/>, which the board pays by; the simulator's pace report uses it.
    /// </summary>
    public static double PaceShare(double elapsedSeconds, int actionsTaken) =>
        actionsTaken <= 0 || elapsedSeconds <= 0
            ? 0
            : Math.Min(1.0, elapsedSeconds / (actionsTaken * ActionSeconds));

    /// <summary>
    /// The XP a board owes in all for its actions, in the order they were taken (<paramref name="actionXp"/>, one entry an action, 0 for one
    /// that pays nothing). The visit earns one action's worth of pace every <see cref="ActionSeconds"/> since the window opened; each action
    /// is paid in full once the pace has reached it, in part while the pace is inside it and not yet while the pace is behind it, rounded
    /// down. Time only adds pace and an action only adds an entry, so the amount owed never drops: XP once paid is never more than the pace
    /// allows, a board played at <see cref="ActionSeconds"/> an action is paid in full as it goes, and a rushed board is paid the rest as
    /// time catches up. <see cref="PaceShare"/> is the same rule for a board played at one steady pace.
    /// </summary>
    public static int PacedXp(IReadOnlyList<int> actionXp, double elapsedSeconds)
    {
        if (actionXp == null || actionXp.Count == 0 || elapsedSeconds <= 0)
            return 0;

        var pace = elapsedSeconds / ActionSeconds;
        var owed = 0.0;
        for (var index = 0; index < actionXp.Count && pace > index; index++)
            owed += actionXp[index] * Math.Min(1.0, pace - index);

        return (int)Math.Floor(owed + 1e-9);
    }

    /// <summary>The multiplier on the XP of an attempt at a site of the level. A level of 0 or less takes level 1's.</summary>
    public static double XpMultiplierForLevel(int siteLevel) => siteLevel switch
    {
        <= 1 => XpMultiplierLevel1,
        2 => XpMultiplierLevel2,
        3 => XpMultiplierLevel3,
        4 => XpMultiplierLevel4,
        _ => XpMultiplierLevel5
    };
}
