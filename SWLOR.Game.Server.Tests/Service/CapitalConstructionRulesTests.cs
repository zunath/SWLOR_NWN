using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.CraftService.Research;
using SWLOR.Game.Server.Service.StationService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Capital construction at a station Shipyard: work-days paid from a per-job escrow, one UTC day at a time, pausing when the escrow
/// cannot pay a day, the Shipyard droid's build speed, a lost Shipyard, the login file checks and the test command's gating.
/// </summary>
public class CapitalConstructionRulesTests
{
    private static readonly DateTime Monday = new(2026, 12, 14, 9, 30, 0, DateTimeKind.Utc);

    private static CapitalConstructionJob NewJob(bool advanced = false, string buildingId = "shipyard-1")
    {
        var job = new CapitalConstructionJob { PlayerId = "builder", ShipyardBuildingId = buildingId, HullName = "Hull" };
        CapitalConstructionRules.Initialize(job, advanced, Monday);
        return job;
    }

    private static void Deposit(CapitalConstructionJob job, long amount, DateTime now, int droid = 0) =>
        CapitalConstructionRules.CreditDeposit(job, Guid.NewGuid().ToString(), amount, now, droid, out _);

    [Test]
    public void TheTuning_MatchesTheApprovedDesign()
    {
        CapitalConstructionRules.WorkDays(false).Should().Be(7);
        CapitalConstructionRules.WorkDays(true).Should().Be(10);
        CapitalConstructionRules.DailyCharge(false).Should().Be(705000);
        CapitalConstructionRules.DailyCharge(true).Should().Be(994000);
        CapitalConstructionRules.TotalCharge(false).Should().Be(4935000);
        CapitalConstructionRules.TotalCharge(true).Should().Be(9940000);
    }

    [Test]
    public void ANewJob_WaitsPausedWithNothingInEscrow()
    {
        var job = NewJob();

        job.Status.Should().Be(CapitalConstructionStatus.Paused);
        job.RequiredProgress.Should().Be(700);
        job.DailyCharge.Should().Be(705000);
        job.Escrow.Should().Be(0);
        CapitalConstructionRules.StillNeeded(job).Should().Be(4935000);

        CapitalConstructionRules.Advance(job, Monday.AddDays(5), 0).Changed.Should().BeFalse("nothing pays a day");
        job.Progress.Should().Be(0);
    }

    [Test]
    public void AJobWithNoShipyard_StartsUnassigned()
    {
        NewJob(buildingId: string.Empty).Status.Should().Be(CapitalConstructionStatus.Unassigned);
    }

    [Test]
    public void ADepositCoveringADay_StartsItTodayAndItCountsAtTheNextUtcMidnight()
    {
        var job = NewJob();
        Deposit(job, 705000, Monday);

        job.Status.Should().Be(CapitalConstructionStatus.Building);
        job.DayStartedUtc.Should().Be(Monday.Date);
        job.Escrow.Should().Be(0);
        job.TotalCharged.Should().Be(705000);
        job.Progress.Should().Be(0, "a day adds its progress when it ends");

        CapitalConstructionRules.Advance(job, Monday.Date.AddDays(1).AddSeconds(-1), 0).DaysWorked.Should().Be(0);
        var result = CapitalConstructionRules.Advance(job, Monday.Date.AddDays(1), 0);
        result.DaysWorked.Should().Be(1);
        result.Paused.Should().BeTrue("the escrow is empty");
        job.Progress.Should().Be(100);
        job.Status.Should().Be(CapitalConstructionStatus.Paused);
    }

    [Test]
    public void AShortEscrow_PausesTheJobAndADepositThatCoversADayResumesIt()
    {
        var job = NewJob();
        Deposit(job, 705000 + 400000, Monday);

        CapitalConstructionRules.Advance(job, Monday.AddDays(1), 0);
        job.Status.Should().Be(CapitalConstructionStatus.Paused, "400,000 does not pay a 705,000 day");
        job.Escrow.Should().Be(400000);
        job.Progress.Should().Be(100);

        // Days pass with nothing paid: nothing is worked or charged.
        CapitalConstructionRules.Advance(job, Monday.AddDays(4), 0).Changed.Should().BeFalse();

        Deposit(job, 305000, Monday.AddDays(4));
        job.Status.Should().Be(CapitalConstructionStatus.Building);
        job.DayStartedUtc.Should().Be(Monday.AddDays(4).Date);
        job.Escrow.Should().Be(0);
    }

    [Test]
    public void AFullyFundedStandardHull_FinishesSevenDaysAfterTheFirstDayStarts()
    {
        var job = NewJob();
        Deposit(job, CapitalConstructionRules.StillNeeded(job), Monday);
        CapitalConstructionRules.StillNeeded(job).Should().Be(0);

        CapitalConstructionRules.Advance(job, Monday.AddDays(6), 0);
        job.Status.Should().Be(CapitalConstructionStatus.Building);
        job.Progress.Should().Be(600);

        var result = CapitalConstructionRules.Advance(job, Monday.AddDays(7), 0);
        result.Completed.Should().BeTrue();
        job.Status.Should().Be(CapitalConstructionStatus.Complete);
        job.Progress.Should().Be(700);
        job.CompletedUtc.Should().Be(Monday.Date.AddDays(7));
        job.TotalCharged.Should().Be(4935000);
        job.Escrow.Should().Be(0);
    }

    [Test]
    public void DaysCountThroughDowntime_OneLateReadWorksEveryPaidDay()
    {
        var job = NewJob(advanced: true);
        Deposit(job, 9940000, Monday);

        var result = CapitalConstructionRules.Advance(job, Monday.AddDays(30), 0);
        result.DaysWorked.Should().Be(10);
        result.DaysCharged.Should().Be(9, "the first day was charged at the deposit");
        result.Completed.Should().BeTrue();
        job.CompletedUtc.Should().Be(Monday.Date.AddDays(10), "the hull finished when its last day ended, not when it was read");
        job.TotalCharged.Should().Be(9940000);
    }

    [Test]
    public void ADroid_AddsProgressPerDayButNotToTheTotalCharge()
    {
        var job = NewJob();
        Deposit(job, 4935000, Monday, droid: 30);

        job.DayCredit.Should().Be(130);
        job.DayCharge.Should().Be(916500, "a day's charge follows the progress it adds");

        // 130 a day: 700 takes five full days and a 50-hundredths sixth.
        CapitalConstructionRules.Advance(job, Monday.AddDays(5), 30);
        job.Progress.Should().Be(650);
        job.DayCredit.Should().Be(50);
        job.DayCharge.Should().Be(352500);

        CapitalConstructionRules.Advance(job, Monday.AddDays(6), 30).Completed.Should().BeTrue();
        job.TotalCharged.Should().Be(4935000);
        job.Escrow.Should().Be(0);
    }

    [Test]
    public void TheDroidIsReadAtEachDaysStart()
    {
        var job = NewJob();
        Deposit(job, 4935000, Monday, droid: 0);
        job.DayCredit.Should().Be(100);

        // The droid arrives mid-day: the day in progress keeps its rate, the next day takes the new one.
        CapitalConstructionRules.Advance(job, Monday.AddHours(3), 30);
        job.DayCredit.Should().Be(100);
        CapitalConstructionRules.Advance(job, Monday.AddDays(1), 30);
        job.Progress.Should().Be(100);
        job.DayCredit.Should().Be(130);
    }

    [Test]
    public void Deposits_AreCappedAtWhatTheHullStillNeeds()
    {
        var job = NewJob();
        CapitalConstructionRules.GetDepositProblem(job, 0, 0, 10_000_000).Should().NotBeEmpty();
        CapitalConstructionRules.GetDepositProblem(job, 4935001, 0, 10_000_000).Should().Contain("4,935,000");
        CapitalConstructionRules.GetDepositProblem(job, 4935000, 0, 10_000_000).Should().BeEmpty();
        CapitalConstructionRules.GetDepositProblem(job, 1000, 4935000, 10_000_000).Should().Contain("already holds", "an earlier deposit is still on its way");
        CapitalConstructionRules.GetDepositProblem(job, 1000, 0, 999).Should().Contain("do not have");
        CapitalConstructionRules.GetDepositProblem(null, 1000, 0, 10_000).Should().Contain("no longer exists");
        var claiming = NewJob();
        claiming.DeliverySequence = 7;
        CapitalConstructionRules.GetDepositProblem(claiming, 1000, 0, 10_000).Should().Contain("no longer exists",
            "a job whose claim or cancel is waiting on its character file takes no deposit");

        CapitalConstructionRules.CreditDeposit(job, "a", 4000000, Monday, 0, out var firstExcess).Should().BeTrue();
        firstExcess.Should().Be(0);
        CapitalConstructionRules.CreditDeposit(job, "b", 4000000, Monday, 0, out var excess).Should().BeTrue();
        excess.Should().Be(3065000, "two deposits made together never overfill the escrow");
        (job.Escrow + job.TotalCharged).Should().Be(4935000);
        CapitalConstructionRules.StillNeeded(job).Should().Be(0);
    }

    [Test]
    public void ADeposit_IsCreditedOnce()
    {
        var job = NewJob();
        CapitalConstructionRules.CreditDeposit(job, "same", 100000, Monday, 0, out _).Should().BeTrue();
        CapitalConstructionRules.CreditDeposit(job, "same", 100000, Monday, 0, out _).Should().BeFalse();
        job.Escrow.Should().Be(100000);
    }

    [Test]
    public void ACreditRetriedAfterAStop_ReturnsTheSameExcess()
    {
        var job = NewJob();
        CapitalConstructionRules.CreditDeposit(job, "a", 4000000, Monday, 0, out _);
        CapitalConstructionRules.CreditDeposit(job, "b", 4000000, Monday, 0, out var excess).Should().BeTrue();
        excess.Should().Be(3065000);

        CapitalConstructionRules.CreditDeposit(job, "b", 4000000, Monday, 0, out var retried).Should().BeFalse();
        retried.Should().Be(3065000, "the depositor is still owed what the first credit returned");
        (job.Escrow + job.TotalCharged).Should().Be(4935000);
    }

    [Test]
    public void ADepositForAFinishedHull_ComesBackWhole()
    {
        var job = NewJob();
        Deposit(job, 4935000, Monday);
        CapitalConstructionRules.Advance(job, Monday.AddDays(8), 0);
        job.Status.Should().Be(CapitalConstructionStatus.Complete);

        CapitalConstructionRules.GetDepositProblem(job, 1000, 0, 10_000).Should().Contain("finished");
        CapitalConstructionRules.CreditDeposit(job, "late", 1000, Monday.AddDays(8), 0, out var excess);
        excess.Should().Be(1000);
        job.Escrow.Should().Be(0);
    }

    [Test]
    public void ALostShipyard_ReturnsTheDayInProgressAndTheBuilderResumesWithNoSecondFee()
    {
        var job = NewJob();
        Deposit(job, 2 * 705000, Monday);
        CapitalConstructionRules.Advance(job, Monday.AddDays(1), 0);
        job.Progress.Should().Be(100);
        job.Escrow.Should().Be(0);
        job.DayCharge.Should().Be(705000);

        CapitalConstructionRules.Unassign(job);
        job.Status.Should().Be(CapitalConstructionStatus.Unassigned);
        job.ShipyardBuildingId.Should().BeEmpty();
        job.Escrow.Should().Be(705000, "the day in progress is not worked, so its charge goes back");
        job.TotalCharged.Should().Be(705000);
        job.Progress.Should().Be(100, "the paid day that ended stays done");

        CapitalConstructionRules.Advance(job, Monday.AddDays(5), 0).Changed.Should().BeFalse("an unassigned job does not move");

        CapitalConstructionRules.Resume(job, "shipyard-2", "station-2", "Second", Monday.AddDays(5), 0).Should().BeTrue();
        job.ShipyardBuildingId.Should().Be("shipyard-2");
        job.StationName.Should().Be("Second");
        job.Status.Should().Be(CapitalConstructionStatus.Building, "the escrow covers a day");
        job.DayStartedUtc.Should().Be(Monday.AddDays(5).Date);

        CapitalConstructionRules.Resume(job, "shipyard-3", "station-3", "Third", Monday.AddDays(5), 0).Should().BeFalse();
    }

    [Test]
    public void AFinishedHull_IsNotUnassigned()
    {
        var job = NewJob();
        Deposit(job, 4935000, Monday);
        CapitalConstructionRules.Advance(job, Monday.AddDays(7), 0);

        CapitalConstructionRules.Unassign(job);
        job.Status.Should().Be(CapitalConstructionStatus.Complete);
        job.ShipyardBuildingId.Should().Be("shipyard-1");
    }

    [Test]
    public void ShiftBack_MovesOnlyARunningDaysClock()
    {
        var job = NewJob();
        CapitalConstructionRules.ShiftBack(job, 1).Should().BeFalse("a paused job has no day running");

        Deposit(job, 3 * 705000, Monday);
        CapitalConstructionRules.ShiftBack(job, 2).Should().BeTrue();
        var result = CapitalConstructionRules.Advance(job, Monday, 0);
        result.DaysWorked.Should().Be(2);
        job.Progress.Should().Be(200);
        job.Status.Should().Be(CapitalConstructionStatus.Building);
        job.DayStartedUtc.Should().Be(Monday.Date);

        CapitalConstructionRules.ShiftBack(job, 0).Should().BeFalse();
    }

    [TestCase(5, 0, 0, ResearchJobFileState.StartNotInFile)]
    [TestCase(5, 0, 5, ResearchJobFileState.Current)]
    [TestCase(5, 8, 7, ResearchJobFileState.DeliveryNotInFile)]
    [TestCase(5, 8, 8, ResearchJobFileState.DeliveredInFile)]
    public void AtLogin_ComparesTheJobWithTheLoadedFile(int start, int delivery, int loaded, ResearchJobFileState expected)
    {
        var job = NewJob();
        job.StartSequence = start;
        job.DeliverySequence = delivery;
        CapitalConstructionRules.AtLogin(job, loaded).Should().Be(expected);
    }

    [Test]
    public void TheStatus_TellsWhatTheNextDayCosts()
    {
        var job = NewJob();
        Deposit(job, 400000, Monday);
        CapitalConstructionRules.DescribeStatus(job, 0).Should().Contain("705,000").And.Contain("400,000");
        CapitalConstructionRules.DescribeStatus(job, 30).Should().Contain("916,500");
        CapitalConstructionRules.DaysLeft(job, 0).Should().Be(7);
        CapitalConstructionRules.DaysLeft(job, 30).Should().Be(6);
        CapitalConstructionRules.FormatWorkDays(650).Should().Be("6.50");
    }

    // Quick craft and the test command

    [Test]
    public void QuickCraft_RefusesShipyardRecipes()
    {
        var recipe = new RecipeDetail { Level = 1 };
        recipe.Requirements.Add(new RecipeShipyardRequirement());

        var eligibility = QuickCraftRules.Evaluate(recipe, "Engineering", 50, true);
        eligibility.IsEligible.Should().BeFalse();
        eligibility.Reason.Should().Be(QuickCraftRules.ShipyardRefusal);
    }

    [TestCase(ServerEnvironmentType.Production, true)]
    [TestCase(ServerEnvironmentType.Production, false)]
    [TestCase(ServerEnvironmentType.Test, false)]
    [TestCase(ServerEnvironmentType.Development, false)]
    public void TheShipyardDayCommand_IsMissingOutsideAnExplicitTestOrDevServer(ServerEnvironmentType environment, bool isExplicit)
    {
        ShipyardTestChatCommand.IsAvailable(environment, isExplicit).Should().BeFalse();
        new ShipyardTestChatCommand().BuildChatCommands(environment, isExplicit).Should().BeEmpty();
    }

    [TestCase(ServerEnvironmentType.Test)]
    [TestCase(ServerEnvironmentType.Development)]
    public void TheShipyardDayCommand_ExistsOnAnExplicitTestOrDevServer(ServerEnvironmentType environment)
    {
        var commands = new ShipyardTestChatCommand().BuildChatCommands(environment, true);
        commands.Keys.Should().Equal("shipyardday");
        commands["shipyardday"].Authorization.Should().Be(AuthorizationLevel.Admin);
        commands["shipyardday"].AvailableToAllOnTestEnvironment.Should().BeTrue();
    }

    [TestCase(new string[0], true, 1)]
    [TestCase(new[] { "3" }, true, 3)]
    [TestCase(new[] { "30" }, true, 30)]
    [TestCase(new[] { "31" }, false, 0)]
    [TestCase(new[] { "0" }, false, 0)]
    [TestCase(new[] { "two" }, false, 0)]
    public void TheShipyardDayCommand_TakesOneToThirtyDays(string[] args, bool valid, int days)
    {
        ShipyardTestChatCommand.TryParseDays(args, out var parsed).Should().Be(valid);
        if (valid)
            parsed.Should().Be(days);
    }

    [TestCase("Ship Deed: Czerka Armored Transport", "Czerka Armored Transport")]
    [TestCase("Republic Hammerhead", "Republic Hammerhead")]
    [TestCase("", "")]
    [TestCase(null, "")]
    public void HullName_DropsTheDeedPrefix(string deedName, string expected)
    {
        CapitalConstructionRules.HullName(deedName).Should().Be(expected);
    }
}
