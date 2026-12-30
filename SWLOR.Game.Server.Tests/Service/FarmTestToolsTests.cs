using System;
using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.Game.Server.Service.FarmingService;
using SWLOR.Game.Server.Service.LivestockService;

namespace SWLOR.Game.Server.Tests.Service;

// Guards the test-server farming shortcut: skipping hours moves every farming clock by the same amount, so the normal rules
// see that time as passed, and the command is open to every tester on the test server only.
public class FarmTestToolsTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private static GardenPlot PlantedPlot(int growHours) => new()
    {
        Crop = (CropType)1,
        PlantedUtc = Now,
        TendReadyUtc = FarmingRules.GetTendReadyUtc(Now, growHours),
        RipeUtc = FarmingRules.GetRipeUtc(Now, growHours),
        WitherUtc = FarmingRules.GetWitherUtc(FarmingRules.GetRipeUtc(Now, growHours)),
        LastProcessedUtc = Now,
    };

    [TestCase(12)]
    [TestCase(24)]
    public void Age_ADefaultSkip_RipensEveryCropWithoutWitheringIt(int growHours)
    {
        var plot = PlantedPlot(growHours);

        FarmTestTools.Age(plot, TimeSpan.FromHours(FarmTestTools.DefaultSkipHours));

        FarmingRules.GetStage(plot, Now).Should().Be(GardenPlotStage.Ripe);
        plot.PlantedUtc.Should().Be(Now.AddHours(-24));
        plot.LastProcessedUtc.Should().Be(Now.AddHours(-24));
        (plot.WitherUtc - plot.RipeUtc).Should().Be(TimeSpan.FromHours(FarmingRules.WitherHours));
    }

    [Test]
    public void Age_ThreeFeedingsAndSkips_GrowsAnAnimalUp()
    {
        var animal = LivestockRules.PlaceYoung((LivestockType)1, Now, "p", "k", "c");

        foreach (var hours in new[] { 20, 20, 32 })
        {
            LivestockRules.CanFeedAt(animal, Now).Should().BeTrue();
            LivestockRules.ApplyFeeding(animal, Now);
            FarmTestTools.Age(animal, TimeSpan.FromHours(hours));
        }

        LivestockRules.IsAdult(animal, Now).Should().BeTrue();
        LivestockRules.HasWanderedOff(animal, Now).Should().BeFalse();
    }

    [Test]
    public void Age_AnAnimal_MovesEveryClockAndLeavesUnsetOnesUnset()
    {
        var animal = new Livestock { PlacedUtc = Now, LastCollectedUtc = Now, NoProductsUntilUtc = Now.AddHours(5), LastProcessedUtc = Now };

        FarmTestTools.Age(animal, TimeSpan.FromHours(6));

        animal.LastFedUtc.Should().BeNull();
        animal.LastCollectedUtc.Should().Be(Now.AddHours(-6));
        animal.NoProductsUntilUtc.Should().Be(Now.AddHours(-1));
        animal.PlacedUtc.Should().Be(Now.AddHours(-6));
    }

    [Test]
    public void Age_AVatBatchAndAFarmhand_MovesTheirClocks()
    {
        var job = new FermentationJob { StartedUtc = Now, CompleteUtc = Now.AddHours(48) };
        var farmhand = new Farmhand { LastProcessedUtc = Now };

        FarmTestTools.Age(job, TimeSpan.FromHours(48));
        FarmTestTools.Age(farmhand, TimeSpan.FromHours(48));

        job.StartedUtc.Should().Be(Now.AddHours(-48));
        job.CompleteUtc.Should().Be(Now);
        farmhand.LastProcessedUtc.Should().Be(Now.AddHours(-48));
    }

    [Test]
    public void Describe_ReportsTheFarmAndTheLosses()
    {
        var ripe = PlantedPlot(12);
        FarmTestTools.Age(ripe, TimeSpan.FromHours(12));

        var text = FarmTestTools.Describe(12, new List<GardenPlot> { ripe, PlantedPlot(24) }, new List<Livestock> { new() { PlacedUtc = Now } },
            new List<FermentationJob>(), 1, 2, Now);

        text.Should().Be("Skipped 12 hours of your farming time. Crops: 1 ripe, 1 growing. Animals: 0 adult, 1 young. " +
                         "Vat batches: 0 ready, 0 running. Withered in that time: 1. Wandered off unfed: 2.");
    }

    [TestCase(new string[0], true, 24)]
    [TestCase(new[] { "1" }, true, 1)]
    [TestCase(new[] { "72" }, true, 72)]
    [TestCase(new[] { "0" }, false, 0)]
    [TestCase(new[] { "73" }, false, 0)]
    [TestCase(new[] { "-5" }, false, 0)]
    [TestCase(new[] { "two" }, false, 0)]
    [TestCase(new[] { "5", "5" }, false, 0)]
    public void TryParseHours_AcceptsOneNumberInRange(string[] args, bool valid, int expected)
    {
        FarmTestTools.TryParseHours(args, out var hours).Should().Be(valid);
        if (valid)
            hours.Should().Be(expected);
    }

    [TestCase(ServerEnvironmentType.Test)]
    [TestCase(ServerEnvironmentType.Development)]
    public void Commands_OnANamedTestOrDevServer_AreOpenToEveryTester(ServerEnvironmentType environment)
    {
        var commands = new FarmTestChatCommand().BuildChatCommands(environment, true);

        foreach (var name in new[] { "farmskip", "fskip" })
        {
            commands.Should().ContainKey(name);
            commands[name].Authorization.Should().Be(AuthorizationLevel.Admin);
            commands[name].AvailableToAllOnTestEnvironment.Should().BeTrue();
        }
    }

    [TestCase(ServerEnvironmentType.Production, true)]
    [TestCase(ServerEnvironmentType.Test, false)]
    [TestCase(ServerEnvironmentType.Development, false)]
    public void Commands_OnProductionOrAnUnnamedEnvironment_DoNotExist(ServerEnvironmentType environment, bool isExplicit)
    {
        new FarmTestChatCommand().BuildChatCommands(environment, isExplicit).Should().BeEmpty();
    }
}
