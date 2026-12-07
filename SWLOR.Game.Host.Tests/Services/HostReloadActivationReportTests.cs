using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Host.Services;

namespace SWLOR.Game.Host.Tests.Services;

[TestFixture]
public class HostReloadActivationReportTests
{
    [Test]
    public void A_reload_takes_the_failed_steps_of_the_build_it_replaced_and_of_the_build_it_activated_in_report_order()
    {
        var report = new HostReloadActivationReport();
        report.ReportFailedSteps(3, ["Game.Spawns.CarrySpawns", " "]);
        report.ReportFailedSteps(4, ["Game.Cache.Rerun", "Game.Spawns.CarrySpawns"]);

        report.Take(3, 4).Should().Equal(new[] { "Game.Spawns.CarrySpawns", "Game.Cache.Rerun" }, "each step is named once, blanks are dropped");
    }

    [Test]
    public void A_report_of_another_generation_is_not_the_reloads_and_every_report_is_read_once()
    {
        var report = new HostReloadActivationReport();
        report.ReportFailedSteps(1, ["Game.Stale.Step"]);
        report.ReportFailedSteps(4, ["Game.Cache.Rerun"]);

        report.Take(3, 4).Should().Equal("Game.Cache.Rerun");
        report.Take(3, 4).Should().BeEmpty("the reload took the report");
        report.Take(1, null).Should().BeEmpty("the stale report was forgotten with the rest");
    }

    [Test]
    public void The_report_keeps_its_own_copy_of_the_step_names()
    {
        var report = new HostReloadActivationReport();
        var steps = new List<string> { "Game.Cache.Rerun" };
        report.ReportFailedSteps(2, steps);
        steps[0] = "changed";

        report.Take(1, 2).Should().Equal("Game.Cache.Rerun");
        var nothing = () => report.ReportFailedSteps(2, null!);
        nothing.Should().Throw<ArgumentNullException>();
    }
}
