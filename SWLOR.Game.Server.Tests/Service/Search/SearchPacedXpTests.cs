using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.CraftService.Minigame.Search;

namespace SWLOR.Game.Server.Tests.Service.Search;

/// <summary>
/// Covers the pace rule of the Search board's XP: each action is paid as the visit's pace reaches it, so the amount owed never drops
/// and no order of actions is paid more than the pace allows.
/// </summary>
public class SearchPacedXpTests
{
    private const int Find = 480;
    private const int Miss = 120;
    private const double Pace = SearchRules.ActionSeconds;

    [Test]
    public void AtTheModelledPace_EveryActionIsPaidInFull()
    {
        SearchRules.PacedXp(new[] { Find }, Pace).Should().Be(Find);
        SearchRules.PacedXp(new[] { Find, Miss }, 2 * Pace).Should().Be(Find + Miss);
    }

    [Test]
    public void ABoardPlayedFasterThanThePace_IsOwedItsActionsInOrder_NotAShareOfItsTotal()
    {
        // Six actions two seconds apart: by the last one the pace has reached four actions, so the four finds that came first are owed in
        // full (a share of the board's total, 12 s of the 18 s it assumes, would be 1440).
        var actions = new[] { Find, Find, Find, Find, Miss, Miss };

        SearchRules.PacedXp(actions, 6 * 2.0).Should().Be(1920);
    }

    [Test]
    public void NoActionsOrNoTime_OwesNothing()
    {
        SearchRules.PacedXp(Array.Empty<int>(), 10 * Pace).Should().Be(0);
        SearchRules.PacedXp(null, 10 * Pace).Should().Be(0);
        SearchRules.PacedXp(new[] { Find }, 0).Should().Be(0);
    }

    [Test]
    public void AnActionThePaceIsInside_IsPaidInPart()
    {
        SearchRules.PacedXp(new[] { Find }, Pace / 2).Should().Be(Find / 2);
        SearchRules.PacedXp(new[] { Find, Find }, 1.5 * Pace).Should().Be(Find + Find / 2);
    }

    [Test]
    public void ARushedSearchAfterPacedFinds_AddsNothingUntilThePaceReachesIt()
    {
        // Five finds at 3, 6, 9, 12 and 15 seconds, then a search that finds nothing, also at 15 seconds.
        var paced = Enumerable.Repeat(Find, 5).ToList();
        var owedAfterFive = SearchRules.PacedXp(paced, 5 * Pace);
        owedAfterFive.Should().Be(5 * Find);

        var rushed = paced.Append(Miss).ToList();
        SearchRules.PacedXp(rushed, 5 * Pace).Should().Be(owedAfterFive, "the rushed search is not paid until the pace reaches it");
        SearchRules.PacedXp(rushed, 6 * Pace).Should().Be(5 * Find + Miss);
    }

    [Test]
    public void RushedSiftsAfterPacedSearches_AreHeldUntilThePaceCatchesUp()
    {
        // Four searches at 3, 6, 9 and 12 seconds, then two Sifts at 12 seconds.
        var actions = new List<int> { Find, Miss, Find, Miss, Miss, Miss };

        SearchRules.PacedXp(actions.Take(4).ToList(), 4 * Pace).Should().Be(2 * Find + 2 * Miss);
        SearchRules.PacedXp(actions, 4 * Pace).Should().Be(2 * Find + 2 * Miss);
        SearchRules.PacedXp(actions, 6 * Pace).Should().Be(2 * Find + 4 * Miss);
    }

    [Test]
    public void ForAnyOrderOfActions_TheAmountOwedNeverDrops_AndNeverExceedsThePace()
    {
        var random = new Random(1234);
        for (var run = 0; run < 500; run++)
        {
            var actions = new List<int>();
            var seconds = 0.0;
            var owedBefore = 0;

            for (var step = 0; step < 12; step++)
            {
                // Mostly rushed actions, some paced and some slow, each worth a find or a miss.
                seconds += random.Next(4) switch
                {
                    0 => 0,
                    1 => Pace / 3,
                    2 => Pace,
                    _ => 2 * Pace
                };
                actions.Add(random.Next(2) == 0 ? Find : Miss);

                var owed = SearchRules.PacedXp(actions, seconds);
                owed.Should().BeGreaterThanOrEqualTo(owedBefore, "an action or more time never lowers what the visit owes");

                // The pace allows one action's XP per ActionSeconds, taken in order, and part of the action the pace is inside.
                var allowed = PaceAllowance(actions, seconds);
                owed.Should().BeLessThanOrEqualTo(allowed);
                owedBefore = owed;
            }
        }
    }

    private static int PaceAllowance(IReadOnlyList<int> actions, double seconds)
    {
        var whole = (int)Math.Floor(seconds / Pace);
        var allowance = actions.Take(whole).Sum();
        if (whole < actions.Count)
            allowance += (int)Math.Floor(actions[whole] * (seconds / Pace - whole) + 1e-9);

        return allowance;
    }
}
