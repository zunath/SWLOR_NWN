using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Line;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Tests.Support;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Service.Line;

/// <summary>
/// Covers a bite and its fight from the cast's pick of a fish to the end: what a bite spends and pays, how each ending and each way
/// of leaving settles, and that nothing a fight does changes the bait, the XP or the fishing point.
/// </summary>
public class FishingFightLifecycleTests : SkillFacadeFixture
{
    private const uint Player = 11;
    private const uint Rod = 22;
    private const uint Point = 33;

    private FakeFishingFightWorld _world;

    [OneTimeSetUp]
    public void LoadTheXpChart()
    {
        using (SkillFacades.Install())
        {
            Skill.CacheXPChartData();
        }
    }

    [SetUp]
    public void SetUp()
    {
        _world = new FakeFishingFightWorld();
    }

    private static FishingBite Bite(
        int level = 0,
        int rank = 50,
        FishRarity rarity = FishRarity.Common,
        FishingRodType rod = FishingRodType.LuShang,
        int baitRemaining = 5,
        int pointAttempts = 7) =>
        new(
            Player,
            Rod,
            Point,
            new FishAttribute("Test Fish", "test_fish", level, true, rarity: rarity),
            rod,
            rank,
            baitRemaining,
            "Little Worm",
            pointAttempts,
            new Vector3(10f, 20f, 0f));

    private FishingFightLifecycle Lifecycle(params int[] rolls) =>
        new(_world, new ScriptedMinigameRandom(rolls.Length == 0 ? new[] { 99, 99, 99, 99, 99, 99, 99, 99 } : rolls));

    /// <summary>A fish no angler can fail to land: it is far below the rank, so three Reels always land it.</summary>
    private static FishingBite EasyFish() => Bite(level: 0, rank: 50);

    /// <summary>A hopeless fish: any Reel against its first move snaps the line and any Give Line against a Run lets it escape.</summary>
    private static FishingBite HopelessFish() => Bite(level: 80, rank: 0, rod: FishingRodType.Bamboo);

    private static void Reel(FishingFight fight)
    {
        fight.Engine.Perform(LineActionIds.Reel);
    }

    [Test]
    public void ABite_SpendsABait_TakesAFishingPointBite_PaysTheXp_AndOpensTheFight()
    {
        var lifecycle = Lifecycle();

        var fight = lifecycle.Bite(Bite(level: 20, rank: 20, baitRemaining: 5, pointAttempts: 7, rod: FishingRodType.GlassFiber));

        fight.Should().NotBeNull();
        _world.Bait[Rod].Should().Be(4);
        _world.PointAttempts[Point].Should().Be(6);
        _world.ExhaustedPoints.Should().BeEmpty();
        _world.Xp.Should().Equal(new[] { BiteXp(20, 20) }, "the bite pays today's XP at once");
        _world.Opened.Should().Equal(fight);
        _world.Busy.Should().BeTrue();
        _world.FishCreated.Should().BeEmpty("the fish is landed by the fight, not by the bite");
        _world.Messages.Should().Contain(FishingFightLifecycle.BiteMessage);
        _world.Messages.Should().Contain("Bait Remaining: 4x Little Worm");
        _world.Log.Should().ContainInOrder("bait", "message", "message", "attempts", "xp", "busy", "open");
    }

    /// <summary>What the bite itself pays: today's XP for the fish against the rank.</summary>
    private static int BiteXp(int level, int rank) => SkillXP.GetDeltaXP(level - rank);

    /// <summary>What a played fight pays in all: today's XP times the multiplier of the fish's level band.</summary>
    private static int FightXp(int level, int rank) =>
        CraftMinigameXpService.ScaleBaseXp(SkillXP.GetDeltaXP(level - rank), LineRules.XpMultiplierForLevel(level));

    [Test]
    public void ABite_PaysTodaysDeltaXpOfTheFishAgainstTheRankAtOnce_AndTheFightTheRestOfTheMultipliedXpWhenItEnds()
    {
        foreach (var (level, rank) in new[] { (0, 0), (20, 20), (22, 20), (18, 20), (35, 10), (0, 50), (52, 50) })
        {
            _world = new FakeFishingFightWorld();

            var fight = Lifecycle().Bite(Bite(level, rank, rod: FishingRodType.Bamboo));

            _world.Xp.Should().Equal(new[] { BiteXp(level, rank) }, $"level {level}, rank {rank}");
            (_world.Xp.Sum() + fight.XpOnFinish).Should().Be(FightXp(level, rank), $"level {level}, rank {rank}");
        }

        FightXp(20, 20).Should().Be(
            CraftMinigameXpService.ScaleBaseXp(SkillXP.GetDeltaXP(0), LineRules.XpMultiplierLevels11To20),
            "the multiplier is the one of the fish's level, not of the angler's rank");
    }

    [Test]
    public void AFightThatEndsOnItsOwn_PaysTheRestOfTheMultipliedXp_WhetherTheFishIsLandedSnappedOrEscaped()
    {
        BiteXp(80, 0).Should().BeGreaterThan(0, "the fish is far above the rank, so there is XP to pay");

        var snapped = Lifecycle(55, 99, 99);
        var snappedFight = snapped.Bite(HopelessFish());
        Reel(snappedFight);
        AdvanceToFullPay(snappedFight);
        snapped.Settle(snappedFight).Ending.Should().Be(LineEnding.Snapped);
        _world.Xp.Should().Equal(BiteXp(80, 0), RestPaid(80, 0, snappedFight));

        _world = new FakeFishingFightWorld();
        var escaped = Lifecycle(0, 99, 99);
        var escapedFight = escaped.Bite(HopelessFish());
        escapedFight.Engine.Perform(LineActionIds.GiveLine);
        AdvanceToFullPay(escapedFight);
        escaped.Settle(escapedFight).Ending.Should().Be(LineEnding.Escaped);
        _world.Xp.Should().Equal(BiteXp(80, 0), RestPaid(80, 0, escapedFight));

        _world = new FakeFishingFightWorld();
        var landed = Lifecycle(Enumerable.Repeat(99, 200).ToArray());
        var landedFight = landed.Bite(Bite(level: 20, rank: 20, rod: FishingRodType.GlassFiber));
        for (var turn = 0; turn < 30 && landedFight.Engine.Ending == LineEnding.InProgress; turn++)
            Reel(landedFight);
        AdvanceToFullPay(landedFight);
        landed.Settle(landedFight).Should().NotBeNull();
        _world.Xp.Sum().Should().Be(BiteXp(20, 20) + RestPaid(20, 20, landedFight), "a fight played at the tuned pace pays the share of its turns, whatever the ending");
    }

    /// <summary>Lets the fight last as long as its turns take at the tuned pace, which is how a normally played fight runs.</summary>
    private void AdvanceToFullPay(FishingFight fight) =>
        _world.UtcNow = _world.UtcNow.AddSeconds(fight.Engine.Turn * LineRules.TurnSeconds);

    /// <summary>The rest of the multiplied XP a fight of its turns at the tuned pace earns.</summary>
    private static int RestPaid(int level, int rank, FishingFight fight) =>
        (int)Math.Round(
            (FightXp(level, rank) - BiteXp(level, rank)) * LineRules.XpShare(fight.Engine.Turn * LineRules.TurnSeconds),
            MidpointRounding.AwayFromZero);

    [Test]
    public void TheRestOfTheXp_IsPaidInProportionToHowLongTheFightLasted_UpToTheFullTurns()
    {
        var rest = FightXp(80, 0) - BiteXp(80, 0);
        rest.Should().BeGreaterThan(100, "there is enough XP for the shares to differ");
        var fullSeconds = LineRules.XpFullTurns * LineRules.TurnSeconds;

        foreach (var seconds in new[] { 0.0, 2, 10, fullSeconds / 2, fullSeconds - 1, fullSeconds, fullSeconds * 10 })
        {
            _world = new FakeFishingFightWorld();
            var lifecycle = Lifecycle(55, 99, 99);
            var fight = lifecycle.Bite(HopelessFish());
            Reel(fight);
            _world.UtcNow = _world.UtcNow.AddSeconds(seconds);

            lifecycle.Settle(fight);

            var counted = Math.Min(seconds, LineRules.TurnSeconds);
            var expected = (int)Math.Round(rest * Math.Min(1.0, counted / fullSeconds), MidpointRounding.AwayFromZero);
            _world.Xp.Sum().Should().Be(BiteXp(80, 0) + expected, $"the fight lasted {seconds} s over one turn");
        }
    }

    [Test]
    public void AFightLostOnPurposeAfterOneMove_EarnsAlmostNoneOfTheRest_SoItCannotCollectTheMultiplierForTheCastAlone()
    {
        var rest = FightXp(80, 0) - BiteXp(80, 0);
        var lifecycle = Lifecycle(0, 99, 99);
        var fight = lifecycle.Bite(HopelessFish());
        fight.Engine.Perform(LineActionIds.GiveLine);
        _world.UtcNow = _world.UtcNow.AddSeconds(2);

        lifecycle.Settle(fight).Ending.Should().Be(LineEnding.Escaped);

        var paidOfTheRest = _world.Xp.Sum() - BiteXp(80, 0);
        paidOfTheRest.Should().BeLessThan((int)(rest * 0.1), "two seconds of a forty-second fight earn a twentieth of the rest");
        _world.Xp.Sum().Should().BeLessThan(FightXp(80, 0) / 2);
    }

    [Test]
    public void TheShareOfTheXp_FollowsTheFightsDuration_NeverBelowNothingOrAboveAll()
    {
        var fullSeconds = LineRules.XpFullTurns * LineRules.TurnSeconds;

        LineRules.XpShare(-5).Should().Be(0);
        LineRules.XpShare(0).Should().Be(0);
        LineRules.XpShare(fullSeconds / 4).Should().BeApproximately(0.25, 1e-9);
        LineRules.XpShare(fullSeconds).Should().Be(1);
        LineRules.XpShare(fullSeconds * 3).Should().Be(1);
        fullSeconds.Should().Be(40, "five turns of eight seconds");
    }

    [Test]
    public void AWindowLeftOpenWithoutActing_EarnsNothingExtra_BecauseTheTimeCountsOnlyUpToTheTurnsTaken()
    {
        var rest = FightXp(80, 0) - BiteXp(80, 0);
        var lifecycle = Lifecycle(55, 99, 99);
        var fight = lifecycle.Bite(HopelessFish());
        Reel(fight);
        fight.Engine.Turn.Should().Be(1);
        _world.UtcNow = _world.UtcNow.AddSeconds(LineRules.XpFullTurns * LineRules.TurnSeconds * 10);

        lifecycle.Settle(fight);

        var paidOfTheRest = _world.Xp.Sum() - BiteXp(80, 0);
        paidOfTheRest.Should().Be((int)Math.Round(rest * LineRules.TurnSeconds / (LineRules.XpFullTurns * LineRules.TurnSeconds), MidpointRounding.AwayFromZero),
            "one turn counts as one turn, however long the window sat open");
        paidOfTheRest.Should().BeLessThan(rest, "an idle fight of a few actions never reaches the full multiplier");
    }

    [Test]
    public void ANormallyPlayedFight_OfTheFullTurns_PaysTheWholeMultipliedXp()
    {
        var lifecycle = Lifecycle(Enumerable.Repeat(99, 200).ToArray());
        var fight = lifecycle.Bite(Bite(level: 20, rank: 20, rod: FishingRodType.Bamboo));
        for (var turn = 0; turn < 30 && fight.Engine.Ending == LineEnding.InProgress; turn++)
        {
            fight.Engine.Perform(turn < LineRules.XpFullTurns ? LineActionIds.Hold : LineActionIds.Reel);
            _world.UtcNow = _world.UtcNow.AddSeconds(LineRules.TurnSeconds);
        }

        fight.Engine.Turn.Should().BeGreaterThanOrEqualTo(LineRules.XpFullTurns, "the scripted fight runs long enough to earn the whole share");
        lifecycle.Settle(fight).Should().NotBeNull();

        _world.Xp.Sum().Should().Be(FightXp(20, 20));
    }

    [Test]
    public void TheFightXpShare_IsTheShareOfItsTurns_HeldToTheTimeTheFightTook()
    {
        var turn = LineRules.TurnSeconds;
        var full = LineRules.XpFullTurns;

        LineRules.FightXpShare(100, 0).Should().Be(0);
        LineRules.FightXpShare(-4, 3).Should().Be(0);
        LineRules.FightXpShare(600, 3).Should().BeApproximately(LineRules.XpShare(3 * turn), 1e-9, "idling adds no turns");
        LineRules.FightXpShare(3 * turn, 3).Should().BeApproximately(LineRules.XpShare(3 * turn), 1e-9, "the tuned pace earns the share of its turns");
        LineRules.FightXpShare(10, 3).Should().BeApproximately(LineRules.XpShare(10), 1e-9, "a short fight played faster is measured as it lasted");
        LineRules.FightXpShare(full * turn, full + 3).Should().BeApproximately((double)full / (full + 3), 1e-9,
            "a long fight timed to the full turns' time is paid for that time, not the full share");
        LineRules.FightXpShare((full + 3) * turn, full + 3).Should().Be(1);
    }

    [Test]
    public void RushingAFight_NeverEarnsMoreXpPerHourThanTheTunedPace_OrQuickReel()
    {
        // XP per bite in units of the bite's XP: 1 at the bite, and up to the rest (a multiplier of 8 less the bite) when the fight ends.
        const double castSeconds = 7;
        const double rest = 7;
        const double quickReel = 1 / castSeconds;
        foreach (var turns in Enumerable.Range(1, 12))
        {
            var tunedSeconds = turns * LineRules.TurnSeconds;
            var tuned = (1 + rest * LineRules.FightXpShare(tunedSeconds, turns)) / (castSeconds + tunedSeconds);
            foreach (var fraction in new[] { 0.01, 0.25, 0.5, 0.75, 0.9 })
            {
                var seconds = tunedSeconds * fraction;
                var rushed = (1 + rest * LineRules.FightXpShare(seconds, turns)) / (castSeconds + seconds);
                rushed.Should().BeLessThanOrEqualTo(Math.Max(tuned, quickReel) + 1e-12, $"{turns} turns in {seconds} s");
            }
        }
    }

    [Test]
    public void AnAbandonedFight_PaysNoMoreThanTheBiteDid_SoSkippingTheFightEarnsNoMoreThanTheOldCatchRoll()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(Bite(level: 80, rank: 0, rod: FishingRodType.Bamboo));
        var paid = _world.Xp.ToList();

        lifecycle.Abandon(fight, FishingFightEnd.WindowClosed);

        _world.Xp.Should().Equal(paid);
        _world.Xp.Sum().Should().Be(BiteXp(80, 0), "today's XP and no more");
        lifecycle.Settle(fight).Should().BeNull();
        _world.Xp.Sum().Should().Be(BiteXp(80, 0), "a settle after the abandon pays nothing either");
    }

    [Test]
    public void TheRestOfTheXp_IsPaidOnce()
    {
        var lifecycle = Lifecycle(55, 99, 99);
        var fight = lifecycle.Bite(HopelessFish());
        Reel(fight);
        AdvanceToFullPay(fight);

        lifecycle.Settle(fight);
        lifecycle.Settle(fight);

        _world.Xp.Sum().Should().Be(BiteXp(80, 0) + RestPaid(80, 0, fight));
    }

    [Test]
    public void MovesTakenWithNoWaitBetweenThem_ArePaidForTheSecondsTheFightLasted_NotForTheirTurns()
    {
        var rest = FightXp(20, 20) - BiteXp(20, 20);
        var lifecycle = Lifecycle(Enumerable.Repeat(99, 200).ToArray());
        var fight = lifecycle.Bite(Bite(level: 20, rank: 20, rod: FishingRodType.GlassFiber));
        for (var turn = 0; turn < 30 && fight.Engine.Ending == LineEnding.InProgress; turn++)
        {
            Reel(fight);
            lifecycle.TurnTaken(fight);
        }

        fight.Engine.Turn.Should().BeGreaterThan(1, "the moves resolved one after another with no time between them");
        _world.UtcNow = _world.UtcNow.AddSeconds(3);
        lifecycle.Settle(fight).Should().NotBeNull();

        var turns = fight.Engine.Turn;
        LineRules.FightXpShare(3, turns).Should().BeLessThan(LineRules.XpShare(turns * LineRules.TurnSeconds));
        _world.Xp.Sum().Should().Be(
            BiteXp(20, 20) + (int)Math.Round(rest * LineRules.FightXpShare(3, turns), MidpointRounding.AwayFromZero),
            "a rushed fight earns its share for the three seconds it lasted, never the share of its turns at the tuned pace");
    }

    [Test]
    public void ATurnTakenNeedsAFight()
    {
        var act = () => Lifecycle().TurnTaken(null);
        act.Should().Throw<ArgumentNullException>();
    }

    [Test]
    public void TheTurnPaceIsTheOneTheXpMultipliersAndTheStudyAssume()
    {
        LineRules.TurnSeconds.Should().Be(8);
    }

    [Test]
    public void TheMultiplierIsTheLeastOfItsBand_AndEveryBandHasItsOwn()
    {
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 0).Should().Be(LineRules.XpMultiplierLevels0To10);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 10).Should().Be(LineRules.XpMultiplierLevels0To10);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 11).Should().Be(LineRules.XpMultiplierLevels11To20);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 20).Should().Be(LineRules.XpMultiplierLevels11To20);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 30).Should().Be(LineRules.XpMultiplierLevels21To30);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 40).Should().Be(LineRules.XpMultiplierLevels31To40);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line, 52).Should().Be(LineRules.XpMultiplierLevels41Up);
        CraftMinigameXpService.MultiplierFor(CraftMinigameType.Line).Should().Be(LineRules.XpMultiplierLevels0To10, "no level takes the lowest band");
        new[]
        {
            LineRules.XpMultiplierLevels0To10, LineRules.XpMultiplierLevels11To20, LineRules.XpMultiplierLevels21To30,
            LineRules.XpMultiplierLevels31To40, LineRules.XpMultiplierLevels41Up
        }.Distinct().Should().HaveCountGreaterThan(1, "each band has the least multiplier that passes it, so no one value serves every band");
    }

    [Test]
    public void BaitNeverGoesBelowZero_AndTheLastBaitIsStillSpent()
    {
        Lifecycle().Bite(Bite(baitRemaining: 1));
        _world.Bait[Rod].Should().Be(0);

        _world = new FakeFishingFightWorld();
        Lifecycle().Bite(Bite(baitRemaining: 0));
        _world.Bait[Rod].Should().Be(0);
    }

    [Test]
    public void TheLastBiteOfAFishingPoint_ExhaustsItWithoutLeavingACount()
    {
        Lifecycle().Bite(Bite(pointAttempts: 1));

        _world.ExhaustedPoints.Should().Equal(Point);
        _world.PointAttempts.Should().BeEmpty();
    }

    [Test]
    public void TheFight_DoesNotNeedTheFishingPointToLast()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(Bite(pointAttempts: 1));
        _world.ExhaustedPoints.Should().Equal(Point);

        Reel(fight);
        Reel(fight);
        Reel(fight);
        var result = lifecycle.Settle(fight);

        result.Ending.Should().Be(LineEnding.Landed);
        _world.FishCreated.Should().Equal("test_fish");
    }

    [Test]
    public void WhenTheWindowCannotOpen_TheFishIsLost_ButTheBaitAndXpAreSpentAtTheBite()
    {
        _world.CanOpenWindow = false;

        var fight = Lifecycle().Bite(Bite(level: 20, rank: 20));

        fight.Should().BeNull();
        _world.Bait[Rod].Should().Be(4);
        _world.Xp.Should().Equal(new[] { BiteXp(20, 20) }, "the bite pays today's XP; a fight that never opened pays no more");
        _world.PointAttempts[Point].Should().Be(6);
        _world.Busy.Should().BeFalse();
        _world.FishCreated.Should().BeEmpty();
        _world.Messages.Should().Contain(message => message.Contains(FishingFightLifecycle.LostMessage));
        _world.ScheduledCount.Should().Be(0);
    }

    [Test]
    public void WhenOpeningTheWindowFails_TheAnglerIsNotLeftBusy_AndTheErrorIsNotHidden()
    {
        _world.OpeningTheWindowThrows = true;
        var lifecycle = Lifecycle();

        var act = () => lifecycle.Bite(Bite(level: 20, rank: 20));

        act.Should().Throw<InvalidOperationException>();
        _world.Busy.Should().BeFalse();
        lifecycle.GetActive(Player).Should().BeNull();
        _world.ScheduledCount.Should().Be(0);
        _world.Bait[Rod].Should().Be(4, "the bait is spent at the bite, as today");
    }

    [Test]
    public void ALandedFish_GoesToTheAngler_FreesThemToCastAgain_AndIsSettledOnce()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        var baitBefore = _world.Bait[Rod];
        var xpBefore = _world.Xp.ToList();
        Reel(fight);
        Reel(fight);
        Reel(fight);
        fight.Engine.Ending.Should().Be(LineEnding.Landed);

        var result = lifecycle.Settle(fight);

        result.Ending.Should().Be(LineEnding.Landed);
        result.Message.Should().Be("You landed a Test Fish!");
        _world.FishCreated.Should().Equal("test_fish");
        _world.Busy.Should().BeFalse();
        _world.Messages.Should().Contain("You landed a Test Fish!");
        lifecycle.GetActive(Player).Should().BeNull();
        lifecycle.IsActive(fight).Should().BeFalse();

        lifecycle.Settle(fight).Should().BeNull("a repeated settle does nothing");
        _world.FishCreated.Should().HaveCount(1);
        _world.Bait[Rod].Should().Be(baitBefore);
        _world.Xp.Should().Equal(xpBefore);
    }

    [TestCase(LineActionIds.Reel, "sw_reel")]
    [TestCase(LineActionIds.GiveLine, "sw_giveline")]
    [TestCase(LineActionIds.Hold, "sw_holdrod")]
    public void AnActionThatLeavesTheFightGoing_PlaysItsOwnClip(string actionId, string clip)
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        lifecycle.PlayAction(fight, actionId);

        _world.Animations.Should().Equal(clip);
    }

    [Test]
    public void SetHook_HasNoClip_SoNothingPlays()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        lifecycle.PlayAction(fight, LineActionIds.SetHook);

        _world.Animations.Should().BeEmpty();
    }

    [Test]
    public void ASettledFight_PlaysNoActionClip_SoAClickQueuedBehindTheEndCannotRestartTheRod()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        lifecycle.Abandon(fight, FishingFightEnd.WindowClosed);

        lifecycle.PlayAction(fight, LineActionIds.Reel);

        _world.Animations.Should().BeEmpty();
    }

    [Test]
    public void ALandedFish_PlaysTheLandingClipOnce_WhenTheFightSettles()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        Reel(fight);
        Reel(fight);
        Reel(fight);

        lifecycle.Settle(fight);
        lifecycle.Settle(fight);

        _world.Animations.Should().Equal("sw_landfish");
        _world.Log.Should().ContainInOrder("fish", "animate");
    }

    [Test]
    public void ASnappedLine_OrAnEscape_PlaysNoClip()
    {
        var lifecycle = Lifecycle(55, 99, 99);
        var fight = lifecycle.Bite(HopelessFish());
        Reel(fight);

        lifecycle.Settle(fight).Ending.Should().Be(LineEnding.Snapped);

        _world.Animations.Should().BeEmpty();
    }

    [Test]
    public void AFightLeftIdle_EndsAndReleasesTheFishingBusyState()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        _world.UtcNow = _world.UtcNow.AddSeconds(FishingFightLifecycle.IdleSeconds - 1);
        lifecycle.Revalidate(fight).Should().BeTrue();

        _world.UtcNow = _world.UtcNow.AddSeconds(2);
        lifecycle.Revalidate(fight).Should().BeFalse();

        _world.OwnsActivity.Should().BeFalse();
        _world.Messages.Should().Contain(m => m.Contains("You stood idle and the fish got away. " + FishingFightLifecycle.LostMessage));
    }

    [Test]
    public void ATurnTaken_RestartsTheIdleLimit()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        _world.UtcNow = _world.UtcNow.AddSeconds(FishingFightLifecycle.IdleSeconds - 1);
        lifecycle.TurnTaken(fight);
        _world.UtcNow = _world.UtcNow.AddSeconds(FishingFightLifecycle.IdleSeconds - 1);

        lifecycle.Revalidate(fight).Should().BeTrue();
    }

    [Test]
    public void AFightSettledByItsEngine_KeepsItsResult_SoAClickQueuedBehindTheLastActionCanTellTheResultIsShown()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        fight.Result.Should().BeNull("the fight is still going");

        Reel(fight);
        Reel(fight);
        Reel(fight);
        var result = lifecycle.Settle(fight);

        fight.Engine.Ending.Should().Be(LineEnding.Landed);
        fight.Result.Should().BeSameAs(result);
        fight.Result.Ending.Should().Be(LineEnding.Landed);
        lifecycle.Revalidate(fight).Should().BeFalse("the fight is over, which is why the window must look at the result and not at this answer");
        fight.Result.Ending.Should().Be(LineEnding.Landed, "nothing a later check does can turn a landing into an escape");
        lifecycle.Settle(fight).Should().BeNull();
        fight.Result.Should().BeSameAs(result);
    }

    [Test]
    public void AnAbandonedFight_HasNoResult_SoTheWindowStillShowsThatTheFishGotAway()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        lifecycle.Abandon(fight, FishingFightEnd.Moved);

        fight.Settled.Should().BeTrue();
        fight.Result.Should().BeNull();
    }

    [Test]
    public void ASnappedLine_LosesTheFish_AndChangesNeitherTheBaitNorTheXp()
    {
        var lifecycle = Lifecycle(55, 99, 99);
        var fight = lifecycle.Bite(HopelessFish());
        fight.Engine.Move.Should().Be(FishMove.Thrash);
        var bait = _world.Bait[Rod];
        var xp = _world.Xp.ToList();

        Reel(fight);
        var result = lifecycle.Settle(fight);

        fight.Engine.Ending.Should().Be(LineEnding.Snapped);
        result.Ending.Should().Be(LineEnding.Snapped);
        result.Message.Should().Be(FishingFightLifecycle.SnappedMessage);
        _world.FishCreated.Should().BeEmpty();
        _world.Busy.Should().BeFalse();
        _world.Bait[Rod].Should().Be(bait);
        _world.Xp.Take(xp.Count).Should().Equal(xp, "the bite's XP is not paid again");
        _world.Messages.Should().Contain(message => message.Contains(FishingFightLifecycle.SnappedMessage));
    }

    [Test]
    public void AnEscape_LosesTheFish_AndChangesNeitherTheBaitNorTheXp()
    {
        var lifecycle = Lifecycle(0, 99, 99);
        var fight = lifecycle.Bite(HopelessFish());
        fight.Engine.Move.Should().Be(FishMove.Run);
        var bait = _world.Bait[Rod];
        var xp = _world.Xp.ToList();

        fight.Engine.Perform(LineActionIds.GiveLine);
        var result = lifecycle.Settle(fight);

        fight.Engine.Ending.Should().Be(LineEnding.Escaped);
        result.Ending.Should().Be(LineEnding.Escaped);
        result.Message.Should().Be(FishingFightLifecycle.EscapedMessage);
        _world.FishCreated.Should().BeEmpty();
        _world.Busy.Should().BeFalse();
        _world.Bait[Rod].Should().Be(bait);
        _world.Xp.Take(xp.Count).Should().Equal(xp, "the bite's XP is not paid again");
    }

    [Test]
    public void TheXpAndBait_AreTheSameWhetherTheFishIsLandedOrLost()
    {
        var landed = new FakeFishingFightWorld();
        var lifecycle = new FishingFightLifecycle(landed, new ScriptedMinigameRandom(99, 99, 99, 99));
        var fight = lifecycle.Bite(Bite(level: 20, rank: 20));
        fight.Engine.Should().NotBeNull();

        var lost = new FakeFishingFightWorld();
        var lostLifecycle = new FishingFightLifecycle(lost, new ScriptedMinigameRandom(99, 99, 99, 99));
        var lostFight = lostLifecycle.Bite(Bite(level: 20, rank: 20));
        lostLifecycle.Abandon(lostFight, FishingFightEnd.WindowClosed);

        lost.Xp.Should().Equal(landed.Xp);
        lost.Bait.Should().BeEquivalentTo(landed.Bait);
        lost.PointAttempts.Should().BeEquivalentTo(landed.PointAttempts);
    }

    [Test]
    public void SettlingAFightThatIsStillGoing_DoesNothing()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        lifecycle.Settle(fight).Should().BeNull();

        lifecycle.IsActive(fight).Should().BeTrue();
        _world.Busy.Should().BeTrue();
        _world.FishCreated.Should().BeEmpty();
    }

    [Test]
    public void ClosingTheWindow_LosesTheFish_AsAnEscape()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        _world.Log.Clear();

        lifecycle.Abandon(fight, FishingFightEnd.WindowClosed);

        fight.Settled.Should().BeTrue();
        lifecycle.IsActive(fight).Should().BeFalse();
        _world.Busy.Should().BeFalse();
        _world.FishCreated.Should().BeEmpty();
        _world.Messages.Should().Contain(message => message.Contains("You let the fish go."));
        _world.Log.Should().NotContain("close", "the player already closed the window");
    }

    [Test]
    public void AbandoningTwice_OrAfterTheFightEnded_ChangesNothingMore()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        Reel(fight);
        Reel(fight);
        Reel(fight);
        lifecycle.Settle(fight);
        var messages = _world.Messages.Count;

        lifecycle.Abandon(fight, FishingFightEnd.WindowClosed);
        lifecycle.Abandon(fight, FishingFightEnd.Left);
        lifecycle.Abandon(null, FishingFightEnd.Left);

        _world.Messages.Should().HaveCount(messages);
        _world.FishCreated.Should().HaveCount(1, "closing the window after landing the fish does not take it back");
    }

    [Test]
    public void ALateLandedAction_AfterTheFightWasAbandoned_CannotCreateTheFish()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        Reel(fight);
        Reel(fight);
        Reel(fight);
        lifecycle.Abandon(fight, FishingFightEnd.Moved);

        lifecycle.Settle(fight).Should().BeNull();

        _world.FishCreated.Should().BeEmpty();
    }

    [Test]
    public void TheFightChecksOnceASecond_WhileTheAnglerStaysWatchingAndStill()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());

        for (var second = 0; second < 5; second++)
        {
            _world.ScheduledCount.Should().Be(1);
            _world.RunNextScheduled();
        }

        lifecycle.IsActive(fight).Should().BeTrue();
        _world.Busy.Should().BeTrue();
        _world.ScheduledCount.Should().Be(1);
    }

    [Test]
    public void MovingAwayFromWhereTheyCast_LosesTheFishAndClosesTheWindow()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        _world.Position = new Vector3(10.5f, 20f, 0f);

        _world.RunNextScheduled();

        fight.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        _world.WindowOpen.Should().BeFalse();
        _world.Messages.Should().Contain(message => message.Contains("You moved and the fish got away."));
        _world.ScheduledCount.Should().Be(0);
    }

    [Test]
    public void ARevalidatedFight_ThatStillHasItsAngler_GoesOn()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        var messages = _world.Messages.Count;

        lifecycle.Revalidate(fight).Should().BeTrue();

        fight.Settled.Should().BeFalse();
        _world.Busy.Should().BeTrue();
        _world.Messages.Should().HaveCount(messages);
    }

    [Test]
    public void AnAnglerWhoMovedOrFought_BetweenTwoChecks_LosesTheFishBeforeTheirNextActionResolves()
    {
        var lifecycle = Lifecycle();
        var moved = lifecycle.Bite(EasyFish());
        _world.Position = new Vector3(11f, 20f, 0f);

        lifecycle.Revalidate(moved).Should().BeFalse();

        moved.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        lifecycle.Settle(moved).Should().BeNull("the fish was lost before any action could land it");
        _world.FishCreated.Should().BeEmpty();

        _world = new FakeFishingFightWorld();
        lifecycle = Lifecycle();
        var fighting = lifecycle.Bite(EasyFish());
        _world.IsInCombat = true;

        lifecycle.Revalidate(fighting).Should().BeFalse();

        fighting.Settled.Should().BeTrue();
        _world.FishCreated.Should().BeEmpty();
    }

    [Test]
    public void ARevalidatedFightThatIsAlreadyOver_IsNotAGoingFight()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        lifecycle.Abandon(fight, FishingFightEnd.WindowClosed);

        lifecycle.Revalidate(fight).Should().BeFalse();
        lifecycle.Revalidate(null).Should().BeFalse();
    }

    [Test]
    public void GoingIntoCombat_LosesTheFish()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        _world.IsInCombat = true;

        _world.RunNextScheduled();

        fight.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        _world.WindowOpen.Should().BeFalse();
        _world.Messages.Should().Contain(message => message.Contains("The fight drew you away"));
    }

    [Test]
    public void Dying_LosesTheFishWithoutAMessage()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        var messages = _world.Messages.Count;
        _world.IsDead = true;

        _world.RunNextScheduled();

        fight.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        _world.Messages.Should().HaveCount(messages);
    }

    [Test]
    public void LoggingOut_LosesTheFish()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        var messages = _world.Messages.Count;
        _world.IsValid = false;

        _world.RunNextScheduled();

        fight.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        _world.FishCreated.Should().BeEmpty();
        _world.Messages.Should().HaveCount(messages);
        lifecycle.GetActive(Player).Should().BeNull();
    }

    [Test]
    public void AWindowThatIsNoLongerOpen_LosesTheFish()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        _world.WindowOpen = false;

        _world.RunNextScheduled();

        fight.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        _world.Messages.Should().Contain(message => message.Contains("You let the fish go."));
    }

    [Test]
    public void TakingTheRodOutOfTheHand_LosesTheFish_AtTheNextCheckAndAtTheNextAction()
    {
        var lifecycle = Lifecycle();
        var polled = lifecycle.Bite(EasyFish());
        _world.EquippedRod = 0;

        _world.RunNextScheduled();

        polled.Settled.Should().BeTrue();
        _world.Busy.Should().BeFalse();
        _world.WindowOpen.Should().BeFalse();
        _world.Messages.Should().Contain(message => message.Contains("You put the rod away and the fish got away."));
        _world.ScheduledCount.Should().Be(0);

        _world = new FakeFishingFightWorld();
        lifecycle = Lifecycle();
        var swapped = lifecycle.Bite(EasyFish());
        _world.EquippedRod = Rod + 1;

        lifecycle.Revalidate(swapped).Should().BeFalse("a different item in the hand is not the rod that hooked the fish");

        swapped.Settled.Should().BeTrue();
        lifecycle.Settle(swapped).Should().BeNull();
        _world.FishCreated.Should().BeEmpty();
    }

    [Test]
    public void AnotherActivityTakingTheBusyState_LosesTheFish()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        _world.OwnsActivity = false;

        _world.RunNextScheduled();

        fight.Settled.Should().BeTrue();
        _world.WindowOpen.Should().BeFalse();
        _world.Messages.Should().Contain(message => message.Contains("You stopped fishing and the fish got away."));
        _world.ScheduledCount.Should().Be(0);
        lifecycle.GetActive(Player).Should().BeNull();
    }

    [Test]
    public void ADeathTheCheckNeverSees_StillLosesTheFish_WithoutAMessage()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        var messages = _world.Messages.Count;
        _world.IsDead = false;

        lifecycle.Abandon(fight, FishingFightEnd.Died);

        fight.Settled.Should().BeTrue("the death event settles the fight even when a revive hides the death from the next check");
        _world.Busy.Should().BeFalse();
        _world.WindowOpen.Should().BeFalse();
        _world.FishCreated.Should().BeEmpty();
        _world.Messages.Should().HaveCount(messages);
        lifecycle.Revalidate(fight).Should().BeFalse();
        lifecycle.Settle(fight).Should().BeNull();
    }

    [Test]
    public void ADeathWithNoFightGoing_ChangesNothing()
    {
        var lifecycle = Lifecycle();

        lifecycle.Abandon(lifecycle.GetActive(Player), FishingFightEnd.Died);

        _world.Log.Should().BeEmpty();
    }

    [Test]
    public void TheChecksStopOnceTheFightIsSettled()
    {
        var lifecycle = Lifecycle();
        var fight = lifecycle.Bite(EasyFish());
        Reel(fight);
        Reel(fight);
        Reel(fight);
        lifecycle.Settle(fight);
        _world.IsInCombat = true;
        var messages = _world.Messages.Count;

        _world.RunNextScheduled();

        _world.Messages.Should().HaveCount(messages);
        _world.ScheduledCount.Should().Be(0);
        _world.FishCreated.Should().HaveCount(1);
    }

    [Test]
    public void ANewBite_WhileAFightIsGoing_LosesTheOldFishQuietlyAndOpensTheNewFight()
    {
        var lifecycle = Lifecycle();
        var first = lifecycle.Bite(EasyFish());

        var second = lifecycle.Bite(EasyFish());

        first.Settled.Should().BeTrue();
        second.Settled.Should().BeFalse();
        lifecycle.GetActive(Player).Should().Be(second);
        _world.Busy.Should().BeTrue();
        _world.Opened.Should().Equal(first, second);
        _world.Messages.Should().NotContain(message => message.Contains(FishingFightLifecycle.LostMessage));
    }

    [Test]
    public void TheFightIsBuiltFromTheFishsLevelAndRarityAndTheRodsTier()
    {
        var lifecycle = Lifecycle();

        var fight = lifecycle.Bite(Bite(level: 52, rank: 50, rarity: FishRarity.Rare, rod: FishingRodType.LuShang));

        var setup = fight.Engine.Setup;
        setup.Rarity.Should().Be(FishRarity.Rare);
        setup.FishLevel.Should().Be(52);
        setup.Rank.Should().Be(50);
        setup.RodTier.Should().Be(4);
        setup.TensionCap.Should().Be(28);
        fight.Engine.TensionCap.Should().Be(28);
        fight.Fish.Name.Should().Be("Test Fish");
        fight.Player.Should().Be(Player);
    }

    [Test]
    public void ABiteWithoutAFish_IsRefused()
    {
        var act = () => Lifecycle().Bite(null);

        act.Should().Throw<ArgumentNullException>();
    }
}
