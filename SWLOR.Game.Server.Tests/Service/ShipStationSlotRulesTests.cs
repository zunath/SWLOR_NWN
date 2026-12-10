using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// What Ship Management and the launch tell a player about crew-station slots (plan section 10, "Station slots need
/// their seat"). Bug report 2026-12-10: a Republic Hammerhead fitted with twelve modules showed only its two Helm
/// launchers to a solo pilot, with nothing saying that slots 3-4 of each row belong to the Gunner and Engineer.
/// </summary>
public class ShipStationSlotRulesTests
{
    private static ShipHullEntry Hull(ShipSize size, int high, int stationHigh, int mid, int stationMid, int low, int stationLow) => new()
    {
        Tag = "sd_test",
        Size = size,
        High = high,
        StationHigh = stationHigh,
        Mid = mid,
        StationMid = stationMid,
        Low = low,
        StationLow = stationLow,
    };

    // Starships (Revamp): the Republic Hammerhead (Frigate) and Republic Thranta (Cruiser) rows.
    private static ShipHullEntry Hammerhead() => Hull(ShipSize.Large, 4, 2, 4, 2, 4, 2);
    private static ShipHullEntry Thranta() => Hull(ShipSize.Capital, 6, 4, 5, 3, 5, 3);
    private static ShipHullEntry Fighter() => Hull(ShipSize.Small, 2, 0, 2, 0, 2, 0);

    private static ShipStatus Status(ShipHullEntry hull)
    {
        var status = new ShipStatus { Size = hull.Size, SlotTags = ShipStatCalculator.BuildSlotTags(hull) };
        for (var slot = 1; slot <= hull.High; slot++)
            status.HighPowerModules[slot] = new ShipStatus.ShipStatusModule { ItemTag = "sm_weapon" };
        for (var slot = 1; slot <= hull.Mid; slot++)
            status.MidPowerModules[slot] = new ShipStatus.ShipStatusModule { ItemTag = "sm_mid" };
        for (var slot = 1; slot <= hull.Low; slot++)
            status.LowPowerModules[slot] = new ShipStatus.ShipStatusModule { ItemTag = "sm_low" };
        return status;
    }

    [Test]
    public void HammerheadSummaryNamesSlotsThreeAndFourOfEveryRow()
    {
        var hull = Hammerhead();

        ShipStationSlotRules.GetStationSummary(hull.Size, ShipStatCalculator.BuildSlotTags(hull))
            .Should().Be("Crew stations (offline until crewed): High 3-4 Gunner; Mid 3-4 Engineer; Low 3-4 Engineer.");
    }

    [Test]
    public void CapitalSummarySplitsGunnersAndSensors()
    {
        var hull = Thranta();

        ShipStationSlotRules.GetStationSummary(hull.Size, ShipStatCalculator.BuildSlotTags(hull))
            .Should().Be("Crew stations (offline until crewed): High 3-4 Gunner, 5-6 Second Gunner; Mid 3-4 Engineer, 5 Sensors; Low 3-5 Engineer.");
    }

    [Test]
    public void SoloHullHasNoSummary()
    {
        var hull = Fighter();

        ShipStationSlotRules.GetStationSummary(hull.Size, ShipStatCalculator.BuildSlotTags(hull)).Should().BeEmpty();
        ShipStationSlotRules.GetStationSummary(ShipSize.Large, null).Should().BeEmpty();
    }

    [Test]
    public void StationSlotTooltipAddsItsSeat()
    {
        var hull = Hammerhead();
        var tags = ShipStatCalculator.BuildSlotTags(hull);

        ShipStationSlotRules.GetSlotTooltip("Light Laser", hull.Size, tags, ShipStatCalculator.GetHotbarSlot(ShipModulePowerType.High, 3))
            .Should().Be("Light Laser\nGunner station: works only while crew or a droid takes it.");
        ShipStationSlotRules.GetSlotTooltip(string.Empty, hull.Size, tags, ShipStatCalculator.GetHotbarSlot(ShipModulePowerType.Low, 4))
            .Should().Be("Engineer station: works only while crew or a droid takes it.");
    }

    [Test]
    public void HelmSlotTooltipIsUnchanged()
    {
        var hull = Hammerhead();
        var tags = ShipStatCalculator.BuildSlotTags(hull);

        ShipStationSlotRules.GetSlotTooltip("Missile Launcher", hull.Size, tags, ShipStatCalculator.GetHotbarSlot(ShipModulePowerType.High, 1))
            .Should().Be("Missile Launcher");
        ShipStationSlotRules.GetSlotTooltip(string.Empty, hull.Size, tags, ShipStatCalculator.GetHotbarSlot(ShipModulePowerType.Mid, 2))
            .Should().BeEmpty();
    }

    [Test]
    public void InstallNoticeOnlyForStationSlots()
    {
        var hull = Hammerhead();
        var tags = ShipStatCalculator.BuildSlotTags(hull);

        ShipStationSlotRules.GetInstallNotice(hull.Size, tags, ShipStatCalculator.GetHotbarSlot(ShipModulePowerType.High, 2))
            .Should().BeEmpty();
        ShipStationSlotRules.GetInstallNotice(hull.Size, tags, ShipStatCalculator.GetHotbarSlot(ShipModulePowerType.High, 4))
            .Should().StartWith("This slot belongs to the Gunner station.");
    }

    [Test]
    public void SoloHammerheadLaunchNamesGunnerAndEngineer()
    {
        var status = Status(Hammerhead());

        var seats = ShipStationSlotRules.GetUncrewedSeats(status, _ => false);

        seats.Should().BeEquivalentTo(new[] { ShipCrewSeat.Gunner, ShipCrewSeat.Engineer });
        ShipStationSlotRules.GetUncrewedLaunchNotice(seats)
            .Should().StartWith("Nobody works the Gunner or Engineer stations, so the modules there stay offline.");
    }

    [Test]
    public void CrewedOrEmptySeatsAreNotNamed()
    {
        var status = Status(Hammerhead());
        status.LowPowerModules.Remove(3);
        status.LowPowerModules.Remove(4);
        status.MidPowerModules.Remove(3);
        status.MidPowerModules.Remove(4);

        ShipStationSlotRules.GetUncrewedSeats(status, seat => seat == ShipCrewSeat.Gunner).Should().BeEmpty();
        ShipStationSlotRules.GetUncrewedSeats(status, _ => false).Should().Equal(ShipCrewSeat.Gunner);
        ShipStationSlotRules.GetUncrewedLaunchNotice(new[] { ShipCrewSeat.Gunner })
            .Should().StartWith("Nobody works the Gunner station, so");
        ShipStationSlotRules.GetUncrewedLaunchNotice(new List<ShipCrewSeat>()).Should().BeEmpty();
    }

    [Test]
    public void SoloHullNeverWarns()
    {
        ShipStationSlotRules.GetUncrewedSeats(Status(Fighter()), _ => false).Should().BeEmpty();
    }

    [Test]
    public void CapitalLaunchListsEverySeatInOrder()
    {
        ShipStationSlotRules.GetUncrewedLaunchNotice(new[]
            {
                ShipCrewSeat.Sensors, ShipCrewSeat.Gunner, ShipCrewSeat.Engineer, ShipCrewSeat.SecondGunner,
            })
            .Should().StartWith("Nobody works the Gunner, Second Gunner, Engineer or Sensors stations,");
    }
}
