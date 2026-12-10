using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Tests.Service;

// Guards the incubator's outcome odds and recipe progress, which the incubator window shows to players
// and the mutation roll relies on.
public class IncubationProjectionTests
{
    // The mutation checks read only the weekday overrides this instance keeps, so no service is needed.
    private static readonly IBeastIncubationService Incubation = new BeastIncubationService(null!, null!, null!, null!, null!, null!, null!, null!, null!);

    private static MutationDetail EnzymeMutation(BeastType target, int weight, Action<MutationRequirementEnzyme> configure)
    {
        var enzyme = new MutationRequirementEnzyme();
        configure(enzyme);
        return new MutationDetail(target)
        {
            Weight = weight,
            Requirements = new List<IMutationRequirement> { enzyme }
        };
    }

    private static BeastDetail Beast(params MutationDetail[] mutations)
    {
        return new BeastDetail { Name = "Test beast", PossibleMutations = mutations.ToList() };
    }

    private static IncubationJob Job(int stage, int mutationChance, Action<IncubationJob> configure = null)
    {
        var job = new IncubationJob
        {
            BeastDNAType = BeastType.Blastail,
            CurrentStage = stage,
            MutationChance = mutationChance
        };
        configure?.Invoke(job);
        return job;
    }

    [Test]
    public void GetOutcomes_SplitsMutationChanceByWeight()
    {
        var beast = Beast(
            EnzymeMutation(BeastType.ArmourbackSpineguard, 90, e => e.LyaseEnzymeColors[EnzymeColorType.Orange] = 1),
            EnzymeMutation(BeastType.MustardlashSlime, 10, e => e.LyaseEnzymeColors[EnzymeColorType.Orange] = 1));
        var job = Job(3, 200, j => j.LyaseColors[EnzymeColorType.Orange] = 1);

        var outcomes = IncubationProjection.GetOutcomes(Incubation, beast, job, true);

        outcomes.Should().HaveCount(3);
        outcomes.Single(x => x.Type == BeastType.ArmourbackSpineguard).Percent.Should().BeApproximately(18f, 0.001f);
        outcomes.Single(x => x.Type == BeastType.MustardlashSlime).Percent.Should().BeApproximately(2f, 0.001f);
        outcomes.Single(x => x.Type == BeastType.Blastail).Percent.Should().BeApproximately(80f, 0.001f);
    }

    [Test]
    public void GetOutcomes_MutationNotAllowed_KeepsTheDnaBeast()
    {
        var beast = Beast(EnzymeMutation(BeastType.ArmourbackSpineguard, 90, e => e.LyaseEnzymeColors[EnzymeColorType.Orange] = 1));
        var job = Job(3, 380, j => j.LyaseColors[EnzymeColorType.Orange] = 1);

        var outcomes = IncubationProjection.GetOutcomes(Incubation, beast, job, false);

        outcomes.Should().ContainSingle().Which.Should().Be(new IncubationOutcome(BeastType.Blastail, 100f));
    }

    [Test]
    public void GetOutcomes_NoRecipeMet_KeepsTheDnaBeast()
    {
        var beast = Beast(EnzymeMutation(BeastType.ArmourbackSpineguard, 90, e => e.LyaseEnzymeColors[EnzymeColorType.Orange] = 2));
        var job = Job(3, 380, j => j.LyaseColors[EnzymeColorType.Orange] = 1);

        var outcomes = IncubationProjection.GetOutcomes(Incubation, beast, job, true);

        outcomes.Should().ContainSingle().Which.Percent.Should().Be(100f);
    }

    [Test]
    public void Evaluate_CountsTheEnzymeWaitingInTheSlot()
    {
        var mutation = EnzymeMutation(BeastType.ArmourbackSpineguard, 90, e => e.LyaseEnzymeColors[EnzymeColorType.Orange] = 2);
        var job = Job(1, 0, j => j.LyaseColors[EnzymeColorType.Orange] = 1);

        var projection = IncubationProjection.Create(Incubation, job, EnzymeColorType.Orange, EnzymeColorType.Invalid, EnzymeColorType.Invalid, 0, true);
        var report = projection.Evaluate(mutation, DayOfWeek.Monday);

        report.IsReady.Should().BeTrue();
        report.Lines.Should().ContainSingle().Which.Should().Be(new MutationRequirementLine("orange lyase 2/2", true, false));
        report.Summary.Should().Be("Requirements met");
    }

    [Test]
    public void Evaluate_ListsWhatIsMissingWhileStagesRemain()
    {
        var mutation = EnzymeMutation(BeastType.ArmourbackSpineguard, 90, e => e.IsomeraseEnzymeColors[EnzymeColorType.Yellow] = 2);
        var job = Job(1, 0, j => j.IsomeraseColors[EnzymeColorType.Yellow] = 1);

        var projection = IncubationProjection.Create(Incubation, job, EnzymeColorType.Invalid, EnzymeColorType.Invalid, EnzymeColorType.Invalid, 0, true);
        var report = projection.Evaluate(mutation, DayOfWeek.Monday);

        report.IsReady.Should().BeFalse();
        report.Summary.Should().Be("1 more enzyme needed");
    }

    [Test]
    public void Evaluate_TooFewStagesLeft_IsOutOfReach()
    {
        var mutation = EnzymeMutation(BeastType.ArmourbackSpineguard, 90, e => e.IsomeraseEnzymeColors[EnzymeColorType.Yellow] = 3);
        var job = Job(2, 0);

        var projection = IncubationProjection.Create(Incubation, job, EnzymeColorType.Invalid, EnzymeColorType.Invalid, EnzymeColorType.Invalid, 0, true);
        var report = projection.Evaluate(mutation, DayOfWeek.Monday);

        report.Summary.Should().Be("Out of reach for this job");
    }

    [Test]
    public void Evaluate_WrongDay_IsWaitableNotMissing()
    {
        var mutation = new MutationDetail(BeastType.CoppercoilMirelisk)
        {
            Weight = 90,
            Requirements = new List<IMutationRequirement> { new MutationRequirementDayOfWeek(DayOfWeek.Thursday, DayOfWeek.Wednesday) }
        };
        var report = IncubationProjection
            .Create(Incubation, Job(3, 100), EnzymeColorType.Invalid, EnzymeColorType.Invalid, EnzymeColorType.Invalid, 100, false)
            .Evaluate(mutation, DayOfWeek.Monday);

        report.IsReady.Should().BeFalse();
        report.Lines.Should().ContainSingle()
            .Which.Should().Be(new MutationRequirementLine("Complete Wed/Thu (UTC)", false, true));
        report.Summary.Should().Be("Enzymes met - wait for the day");
    }

    [Test]
    public void DayOfWeekRequirement_SaysServerTime()
    {
        BeastIncubationService.GetRequirementDescription(new MutationRequirementDayOfWeek(DayOfWeek.Monday))
            .Should().Be("Only on Monday (server time, UTC)");
    }

    [Test]
    public void IncubationJob_SavedBeforeTheOptionExisted_StillAllowsMutation()
    {
        new IncubationJob().IsMutationSuppressed.Should().BeFalse();
    }

    [Test]
    public void DayOfWeekRequirement_ListsDaysInWeekOrder()
    {
        new MutationRequirementDayOfWeek(DayOfWeek.Thursday, DayOfWeek.Wednesday).DescribeDays()
            .Should().Be("Wednesday or Thursday");
    }

    [Test]
    public void ApplyStage_UnderTheStageCap_AddsEverything()
    {
        IncubationProjection.ApplyStage(250, 65).Should().Be((315, 65, 0));
    }

    [Test]
    public void ApplyStage_PastTheStageCap_ReportsTheExcessAsOverCap()
    {
        // A 6.5% primary and a 4.5% secondary on one stat: the stage adds 10.0% and loses 1.0%.
        IncubationProjection.ApplyStage(250, 110).Should().Be((350, 100, 10));
    }

    [Test]
    public void ApplyStage_NearFullPurity_CountsWhatTheFullPurityCapDiscards()
    {
        IncubationProjection.ApplyStage(960, 70).Should().Be((1000, 40, 30));
    }

    [Test]
    public void ApplyStage_NoEnzymeValue_ChangesNothing()
    {
        IncubationProjection.ApplyStage(400, 0).Should().Be((400, 0, 0));
    }

    [Test]
    public void ApplyStage_Bonus_IsNotLimitedByTheStageCap()
    {
        // Erratic Genius's 8% lands on top of a full 10% stage; only the stage's own excess is lost.
        IncubationProjection.ApplyStage(0, 110, 80).Should().Be((180, 180, 10));
    }

    [Test]
    public void ApplyStage_BonusPastFullPurity_CountsTheLostBonusAsOverCap()
    {
        IncubationProjection.ApplyStage(950, 50, 80).Should().Be((1000, 50, 80));
    }

    [Test]
    public void FormatPurityRow_UnderTheCap_ShowsTheGainOnly()
    {
        IncubationProjection.FormatPurityRow("Tip.", (315, 65, 0)).Should().Be(("31.5% (+6.5)", string.Empty, "Tip."));
    }

    [Test]
    public void FormatPurityRow_PastTheCap_TooltipGivesWhatWasOfferedKeptAndLost()
    {
        IncubationProjection.FormatPurityRow("Tip.", (350, 100, 10)).Should().Be((
            "35.0% (+10.0)",
            "1.0 over",
            "Tip. Enzymes offer +11.0, the caps keep +10.0, 1.0 is lost."));
    }

    [Test]
    public void FormatResistanceSummaryRow_AveragesEveryColumn_AndTotalsTheLossInTheTooltip()
    {
        var stages = new List<(int, int, int)> { (350, 100, 16) };
        stages.AddRange(Enumerable.Repeat((100, 30, 0), 7));

        IncubationProjection.FormatResistanceSummaryRow(stages).Should().Be((
            "13.1% (+3.9)",
            "0.2 over",
            "Average of the eight resistance purities. In all, enzymes offer +32.6, the caps keep +31.0, 1.6 is lost."));
    }

    [Test]
    public void FormatResistanceSummaryRow_LossTooSmallToRound_StillShows()
    {
        var stages = new List<(int, int, int)> { (100, 100, 1) };
        stages.AddRange(Enumerable.Repeat((100, 0, 0), 7));

        IncubationProjection.FormatResistanceSummaryRow(stages).OverCap.Should().Be("<0.1 over");
    }

    [Test]
    public void FormatResistanceSummaryRow_NothingLost_KeepsThePlainTooltip()
    {
        var stages = Enumerable.Repeat((100, 0, 0), 8).ToList();

        IncubationProjection.FormatResistanceSummaryRow(stages).Should().Be((
            "10.0%",
            string.Empty,
            "Average of the eight resistance purities. Use Show resistances to see each one."));
    }

    [Test]
    public void OverCapTooltips_WorstCase_FitOneLine()
    {
        // Tooltips never wrap. Three 9.9 primaries on one stat offer 29.7; 115 characters is about 800 pixels,
        // which fits a 1280-wide screen from a purity row's name.
        const int budget = 115;
        foreach (var stat in Enum.GetValues<IncubationStatType>().Where(IncubationProjection.IsKnownStat))
        {
            var tooltip = IncubationProjection.FormatPurityRow(IncubationProjection.GetStatTooltip(stat), (1000, 100, 197)).Tooltip;
            tooltip.Length.Should().BeLessThanOrEqualTo(budget, tooltip);
        }

        var summary = IncubationProjection.FormatResistanceSummaryRow(Enumerable.Repeat((1000, 100, 197), 8).ToList()).Tooltip;
        summary.Length.Should().BeLessThanOrEqualTo(budget, summary);
    }

    [Test]
    public void FormatMutationChance_PastTheCap_SaysHowMuchIsLost()
    {
        IncubationProjection.FormatMutationChance((180, 180, 10)).Should().Be("Chance: 18.0% (+18.0, 1.0 over cap)");
    }

    [Test]
    public void FormatMutationChance_UnderTheCap_ShowsThisStagesGain()
    {
        IncubationProjection.FormatMutationChance((150, 50, 0)).Should().Be("Chance: 15.0% (+5.0 this stage)");
        IncubationProjection.FormatMutationChance((150, 0, 0)).Should().Be("Chance: 15.0%");
    }

    [Test]
    public void DayOfWeekRequirement_ShortNames_AreSlashSeparated()
    {
        new MutationRequirementDayOfWeek(DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Wednesday).DescribeDays(true)
            .Should().Be("Mon/Wed/Fri");
    }

    [Test]
    public void FormatEnzymeStats_PutsTwoStatsOnALine()
    {
        IncubationProjection.FormatEnzymeStats(new[]
            {
                (IncubationStatType.TraumaResistancePurity, 99),
                (IncubationStatType.PhysicalDefensePurity, 99),
                (IncubationStatType.MindResistancePurity, 49),
                (IncubationStatType.ForceDefensePurity, 49),
                (IncubationStatType.DisruptionResistancePurity, 49),
            })
            .Should().Be("Trau+9.9 PDef+9.9\nMind+4.9 FDef+4.9\nDisr+4.9");
    }

    [Test]
    public void FormatEnzymeStats_XPPenaltySharesALineLikeAnyOtherStat()
    {
        IncubationProjection.FormatEnzymeStats(new[]
            {
                (IncubationStatType.XPPenalty, 99),
                (IncubationStatType.MindResistancePurity, 99),
                (IncubationStatType.TraumaResistancePurity, 49),
                (IncubationStatType.ElectricalResistancePurity, 49),
                (IncubationStatType.PhysicalDefensePurity, 49),
            })
            .Should().Be("XP pen+9.9 Mind+9.9\nTrau+4.9 Elec+4.9\nPDef+4.9");
    }

    [Test]
    public void FormatEnzymeStats_NoStats_SaysSo()
    {
        IncubationProjection.FormatEnzymeStats(Array.Empty<(IncubationStatType, int)>()).Should().Be("No stats");
    }

    [Test]
    public void FormatEnzymeStats_AnyTwoStats_FitOneLineOfTheSlot()
    {
        // The widest line checked in the client, "XP pen+9.9 Mind+9.9", is 19 characters.
        var stats = Enum.GetValues<IncubationStatType>().Where(IncubationProjection.IsKnownStat).ToList();
        foreach (var first in stats)
        foreach (var second in stats.Where(x => x != first))
        {
            var line = IncubationProjection.FormatEnzymeStats(new[] { (first, 99), (second, 99) });
            line.Should().NotContain("\n");
            line.Length.Should().BeLessThanOrEqualTo(19, line);
        }
    }
}
