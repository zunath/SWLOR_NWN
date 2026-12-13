using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The player crew bonus (plan section 10, approved 2026-12-12): each crew station a player holds adds its share of
/// +40% to weapon damage, max hull and max shield; droids, the Helm and the astromech socket add nothing. Current hull
/// and shield keep their share of the maximum as seats fill and empty.
/// </summary>
public class SpaceCrewBonusTests
{
    private const uint Ship = 0x01000501;
    private const uint FirstCrew = 0x01000511;
    private const uint SecondCrew = 0x01000512;
    private const uint Astromech = 0x01000513;

    private static ShipHullEntry Hull(ShipSize size) => new()
    {
        Tag = "sd_test",
        Size = size,
        High = 6,
        StationHigh = size is ShipSize.Large or ShipSize.Capital ? 4 : 0,
        Mid = 5,
        StationMid = size is ShipSize.Large or ShipSize.Capital ? 3 : 0,
        Low = 5,
        StationLow = size is ShipSize.Large or ShipSize.Capital ? 3 : 0,
        Hull = 1000,
        Shield = 800,
        Capacitor = 60,
        CapacitorRegen = 2.5,
        Speed = 1.0,
        Defense = 8,
    };

    private static ShipStatResult Calculate(ShipSize size, int playerSeats) =>
        ShipStatCalculator.Calculate(Hull(size), Enumerable.Empty<ShipFittedModule>(), 10, 0, 0, playerCrewSeats: playerSeats);

    [TearDown]
    public void ClearSeats()
    {
        foreach (var crewMember in new[] { FirstCrew, SecondCrew, Astromech })
            SpaceCrew.ReleaseSeat(crewMember);
        SpaceCrew.ClearDroidCrew(Ship);
    }

    // The share

    [TestCase(ShipSize.Capital, 0, 0)]
    [TestCase(ShipSize.Capital, 1, 10)]
    [TestCase(ShipSize.Capital, 2, 20)]
    [TestCase(ShipSize.Capital, 3, 30)]
    [TestCase(ShipSize.Capital, 4, 40)]
    [TestCase(ShipSize.Capital, 9, 40)]
    [TestCase(ShipSize.Large, 1, 20)]
    [TestCase(ShipSize.Large, 2, 40)]
    [TestCase(ShipSize.Medium, 1, 0)]
    [TestCase(ShipSize.Small, 1, 0)]
    public void EachPlayerSeat_AddsItsShareOfFortyPercent(ShipSize size, int playerSeats, int expected)
    {
        ShipCrewSeats.GetCrewBonusPercent(size, playerSeats).Should().Be(expected);
    }

    [Test]
    public void AFullCrew_AddsTheWholeBonus_OnEveryHullWithCrewStations()
    {
        foreach (var size in new[] { ShipSize.Large, ShipSize.Capital })
        {
            ShipCrewSeats.GetCrewBonusPercent(size, ShipCrewSeats.GetStationSeats(size).Count)
                .Should().Be(ShipCrewSeats.FullCrewBonusPercent);
        }
    }

    // Players only

    [Test]
    public void PlayerSeats_CountPlayers_NotDroids()
    {
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = ShipCrewSeat.Gunner, Industry = 100 }).Should().BeTrue();
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = ShipCrewSeat.SecondGunner, Industry = 100 }).Should().BeTrue();
        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(0, "droid crew add nothing");

        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.Engineer, FirstCrew).Should().BeTrue();
        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.Sensors, SecondCrew).Should().BeTrue();

        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(2);
        ShipCrewSeats.GetCrewBonusPercent(ShipSize.Capital, SpaceCrew.GetPlayerSeatCount(Ship)).Should().Be(20);
    }

    [Test]
    public void TheAstromechSocket_IsNoCrewStation()
    {
        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.AstromechSocket, Astromech).Should().BeTrue();

        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(0);
        ShipCrewSeats.GetCrewBonusPercent(ShipSize.Small, 1).Should().Be(0);
    }

    [Test]
    public void ALeavingPlayer_TakesTheirShareAway()
    {
        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.Gunner, FirstCrew);
        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.Engineer, SecondCrew);
        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(2);

        SpaceCrew.ReleaseSeat(FirstCrew);

        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(1);
    }

    // Ship stats

    [TestCase(ShipSize.Capital, 0, 1000, 800)]
    [TestCase(ShipSize.Capital, 2, 1200, 960)]
    [TestCase(ShipSize.Capital, 4, 1400, 1120)]
    [TestCase(ShipSize.Large, 1, 1200, 960)]
    [TestCase(ShipSize.Large, 2, 1400, 1120)]
    [TestCase(ShipSize.Small, 1, 1000, 800)]
    public void TheBonus_MultipliesMaxHullAndShield(ShipSize size, int playerSeats, int maxHull, int maxShield)
    {
        var result = Calculate(size, playerSeats);

        result.MaxHull.Should().Be(maxHull);
        result.MaxShield.Should().Be(maxShield);
        result.CrewBonusPercent.Should().Be(ShipCrewSeats.GetCrewBonusPercent(size, playerSeats));
    }

    [Test]
    public void TheBonus_ComesAfterTheHullsOwnPercent()
    {
        var hull = Hull(ShipSize.Large);
        hull.HullPercent = 10;

        var result = ShipStatCalculator.Calculate(hull, Enumerable.Empty<ShipFittedModule>(), 10, 0, 0, playerCrewSeats: 2);

        result.MaxHull.Should().Be(1540, "1000 x 1.10 x 1.40");
    }

    [Test]
    public void TheBonus_RaisesTheWeaponsOwnDmg_AfterTheSizeMultiplier()
    {
        var step = new ShipModuleStep { Tag = "sm_test", Family = ShipModuleFamily.LaserCannon, Dmg = 20 };
        var target = new ShipStatus { Size = ShipSize.Large, Shield = 10 };

        var solo = ShipShotBuilder.BuildFor(step, new ShipStatus { Size = ShipSize.Capital }, target);
        var crewed = ShipShotBuilder.BuildFor(step, new ShipStatus { Size = ShipSize.Capital, CrewBonusPercent = 40 }, target);

        solo.Dmg.Should().Be(27, "20 x 1.35 for a Capital hull");
        crewed.Dmg.Should().Be(38, "20 x 1.35 x 1.40");
    }

    // Current hull and shield

    private static ShipStatus Flying(ShipSize size, int playerSeats)
    {
        var status = new ShipStatus();
        ShipStatCalculator.Apply(Calculate(size, playerSeats), status, fill: true);
        return status;
    }

    [Test]
    public void ASeatFilling_KeepsAFullShipFull()
    {
        var status = Flying(ShipSize.Capital, 0);

        ShipStatCalculator.Apply(Calculate(ShipSize.Capital, 4), status, fill: false);

        status.MaxHull.Should().Be(1400);
        status.Hull.Should().Be(1400);
        status.Shield.Should().Be(1120);
        status.CrewBonusPercent.Should().Be(40);
    }

    [Test]
    public void ASeatEmptying_DropsTheMaximums_AndCurrentFollows()
    {
        var status = Flying(ShipSize.Capital, 4);

        ShipStatCalculator.Apply(Calculate(ShipSize.Capital, 2), status, fill: false);

        status.MaxHull.Should().Be(1200);
        status.Hull.Should().Be(1200, "a full ship stays full: the maximum dropped and the hull came down with it");
        status.MaxShield.Should().Be(960);
        status.Shield.Should().Be(960);
        status.CrewBonusPercent.Should().Be(20);
    }

    [Test]
    public void ADamagedShip_KeepsItsShareOfTheMaximum()
    {
        var status = Flying(ShipSize.Capital, 4);
        status.Hull = 700;
        status.Shield = 560;

        ShipStatCalculator.Apply(Calculate(ShipSize.Capital, 0), status, fill: false);

        status.Hull.Should().Be(500, "half of 1000");
        status.Shield.Should().Be(400, "half of 800");
    }

    [TestCase(1)]
    [TestCase(333)]
    [TestCase(700)]
    [TestCase(1101)]
    [TestCase(1399)]
    public void LeavingAndRetakingASeat_NeverHeals(int hull)
    {
        var status = Flying(ShipSize.Capital, 4);
        status.Hull = hull;
        status.Shield = hull * 1120 / 1400;
        var shield = status.Shield;

        for (var round = 0; round < 5; round++)
        {
            ShipStatCalculator.Apply(Calculate(ShipSize.Capital, 3), status, fill: false);
            ShipStatCalculator.Apply(Calculate(ShipSize.Capital, 4), status, fill: false);
        }

        status.Hull.Should().BeInRange(1, hull);
        status.Shield.Should().BeLessThanOrEqualTo(shield);
    }

    [Test]
    public void ARecalculationWithTheSameCrew_StillOnlyClampsCurrent()
    {
        var status = Flying(ShipSize.Capital, 2);
        status.Hull = 600;

        ShipStatCalculator.Apply(Calculate(ShipSize.Capital, 2), status, fill: false);

        status.Hull.Should().Be(600);
    }

    [TestCase(0, 0, 0, 0)]
    [TestCase(5, 0, 10, 5)]
    [TestCase(1, 1400, 1000, 1)]
    [TestCase(1400, 1400, 1000, 1000)]
    [TestCase(1000, 1000, 1400, 1400)]
    [TestCase(700, 1400, 1000, 500)]
    public void KeepShare_KeepsTheShareRoundedDown_AtLeastOne(int current, int oldMaximum, int newMaximum, int expected)
    {
        ShipCrewSeats.KeepShare(current, oldMaximum, newMaximum).Should().Be(expected);
    }

    // What players read

    [Test]
    public void TheText_NamesTheBonusAndTheSeats()
    {
        ShipCrewSeats.GetCrewBonusText(ShipSize.Capital, 2).Should().Be("Crew bonus +20% damage, hull and shield (2 of 4 seats)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Large, 0).Should().Be("Crew bonus +0% damage, hull and shield (0 of 2 seats)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Medium, 0).Should().BeNull();
    }

    [Test]
    public void TheShipHud_ShowsACrewBonusRow_OnlyOnHullsWithCrewStations()
    {
        var capital = ShipHudRules.BuildStatRows(new ShipHudStats { Size = ShipSize.Capital, PlayerCrewSeats = 3 });
        var fighter = ShipHudRules.BuildStatRows(new ShipHudStats { Size = ShipSize.Small });

        var row = capital.Single(x => x.Label.StartsWith("Crew bonus"));
        row.Label.Should().Be("Crew bonus: damage, hull, shield (3 of 4 seats)");
        row.Value.Should().Be("+30%");
        capital.IndexOf(row).Should().Be(capital.FindIndex(x => x.Label.StartsWith("Hull Traits")) + 1);
        fighter.Should().NotContain(x => x.Label.StartsWith("Crew bonus"));
    }

    [Test]
    public void TheText_IsAscii()
    {
        var texts = new[]
        {
            ShipCrewSeats.GetCrewBonusText(ShipSize.Capital, 4),
            ShipHudRules.CrewBonusRow(ShipSize.Large, 1).Label,
            ShipHudRules.CrewBonusRow(ShipSize.Large, 1).Value,
        };

        foreach (var text in texts)
            text.All(c => c < 128).Should().BeTrue(text);
    }
}
