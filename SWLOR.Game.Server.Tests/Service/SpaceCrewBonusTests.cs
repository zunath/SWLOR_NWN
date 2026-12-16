using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The crew bonus (plan section 10, approved 2026-12-12): each crew station a player holds adds its share of +40% to
/// weapon damage, max hull and max shield, and a droid at a station adds that share times its base effectiveness; the
/// Helm and the astromech socket add nothing. Current hull and shield keep their share of the maximum as seats fill
/// and empty.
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

    private static ShipStatResult Calculate(ShipSize size, double crewShare) =>
        ShipStatCalculator.Calculate(Hull(size), Enumerable.Empty<ShipFittedModule>(), 10, 0, 0, crewShare: crewShare);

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

    // Players and droids

    [Test]
    public void TheCrewShare_CountsPlayersWhole_AndDroidsAtTheirEffectiveness()
    {
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = ShipCrewSeat.Gunner, Industry = 100 }).Should().BeTrue();
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = ShipCrewSeat.SecondGunner, Industry = 100 }).Should().BeTrue();
        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(0, "droids hold their seats apart from players");
        SpaceCrew.GetCrewBonusShare(Ship, ShipSize.Capital).Should().BeApproximately(1.0, 1e-9, "two best Gunner droids at 50% each");

        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.Engineer, FirstCrew).Should().BeTrue();
        SpaceCrew.AssignSeat(Ship, ShipCrewSeat.Sensors, SecondCrew).Should().BeTrue();

        SpaceCrew.GetPlayerSeatCount(Ship).Should().Be(2);
        SpaceCrew.GetDroidStationCount(Ship, ShipSize.Capital).Should().Be(2);
        ShipCrewSeats.GetCrewBonusPercent(ShipSize.Capital, SpaceCrew.GetCrewBonusShare(Ship, ShipSize.Capital))
            .Should().Be(30, "2 players and two 50% droids: 3 of 4 stations' worth");
    }

    [TestCase(ShipSize.Large, ShipCrewSeat.Gunner, 0, 5)]
    [TestCase(ShipSize.Large, ShipCrewSeat.Gunner, 60, 8)]
    [TestCase(ShipSize.Large, ShipCrewSeat.Gunner, 100, 10)]
    [TestCase(ShipSize.Large, ShipCrewSeat.Engineer, 60, 11)]
    [TestCase(ShipSize.Large, ShipCrewSeat.Engineer, 100, 15)]
    [TestCase(ShipSize.Capital, ShipCrewSeat.Gunner, 60, 4)]
    [TestCase(ShipSize.Capital, ShipCrewSeat.Sensors, 100, 7)]
    public void ADroid_AddsAPlayersShare_TimesItsBaseEffectiveness(ShipSize size, ShipCrewSeat seat, int industry, int expected)
    {
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = seat, Industry = industry }).Should().BeTrue();

        ShipCrewSeats.GetCrewBonusPercent(size, SpaceCrew.GetCrewBonusShare(Ship, size)).Should().Be(expected);
    }

    [Test]
    public void ADroidsShare_IsItsBaseEffectiveness_NeverRaisedByMoraleOrLeadership()
    {
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = ShipCrewSeat.Gunner, Industry = 60 });

        DroidCrewRules.SeatEffectiveness(ShipCrewSeat.Gunner, 60, 1.2).Should().BeGreaterThan(0.4, "morale raises the seat");
        SpaceCrew.GetCrewBonusShare(Ship, ShipSize.Large).Should().BeApproximately(0.4, 1e-9, "the crew bonus takes the base");
        ShipCrewSeats.GetDroidCrewShare(1.4).Should().Be(1.0, "a droid never counts for more than a player");
    }

    [Test]
    public void ADroidAtAStationTheHullLacks_AddsNothing()
    {
        SpaceCrew.AssignDroidSeat(Ship, new ShipDroidCrew { Seat = ShipCrewSeat.Sensors, Industry = 100 }).Should().BeTrue();

        SpaceCrew.GetDroidStationCount(Ship, ShipSize.Large).Should().Be(0, "a Large hull has only the Gunner and Engineer stations");
        SpaceCrew.GetCrewBonusShare(Ship, ShipSize.Large).Should().Be(0);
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
    [TestCase(ShipSize.Large, 0.4, 1080, 864)]
    [TestCase(ShipSize.Large, 1.4, 1280, 1024)]
    [TestCase(ShipSize.Small, 1, 1000, 800)]
    public void TheBonus_MultipliesMaxHullAndShield(ShipSize size, double crewShare, int maxHull, int maxShield)
    {
        var result = Calculate(size, crewShare);

        result.MaxHull.Should().Be(maxHull);
        result.MaxShield.Should().Be(maxShield);
        result.CrewBonusPercent.Should().Be(ShipCrewSeats.GetCrewBonusPercent(size, crewShare));
    }

    [Test]
    public void TheBonus_ComesAfterTheHullsOwnPercent()
    {
        var hull = Hull(ShipSize.Large);
        hull.HullPercent = 10;

        var result = ShipStatCalculator.Calculate(hull, Enumerable.Empty<ShipFittedModule>(), 10, 0, 0, crewShare: 2);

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

    private static ShipStatus Flying(ShipSize size, double crewShare)
    {
        var status = new ShipStatus();
        ShipStatCalculator.Apply(Calculate(size, crewShare), status, fill: true);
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

    // An Engineer whose station slot holds a large Hull Plating: leaving drops the maximum by more than half, so the
    // at-least-1 floor kicks in, and retaking must not multiply that 1 back up into a heal.
    private static ShipStatResult CalculateWithStationPlating(bool engineerAboard) =>
        ShipStatCalculator.Calculate(Hull(ShipSize.Large), new[]
            {
                new ShipFittedModule
                {
                    Row = ShipModulePowerType.Low,
                    Slot = 5,
                    Step = new ShipModuleStep { Tag = "sm_test", Row = ShipModulePowerType.Low, Hull = 1000 },
                },
            }, 10, 0, 0,
            stationEffectiveness: _ => engineerAboard ? 1.0 : 0.0,
            crewShare: engineerAboard ? 1 : 0);

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(7)]
    [TestCase(1000)]
    public void LeavingAndRetakingAStationWithPassives_NeverHeals(int hull)
    {
        var status = new ShipStatus();
        ShipStatCalculator.Apply(CalculateWithStationPlating(true), status, fill: true);
        status.MaxHull.Should().BeGreaterThan(2000, "the station's plating and the crew bonus more than double the hull's 1000");
        status.Hull = hull;

        for (var round = 0; round < 5; round++)
        {
            ShipStatCalculator.Apply(CalculateWithStationPlating(false), status, fill: false);
            status.MaxHull.Should().Be(1000, "the plating works only while the Engineer is aboard");
            status.Hull.Should().BeGreaterThanOrEqualTo(1);
            ShipStatCalculator.Apply(CalculateWithStationPlating(true), status, fill: false);
        }

        status.Hull.Should().BeInRange(1, hull);
        status.Hull.Should().BeGreaterThanOrEqualTo(hull - 1, "rounding loses at most a point over every change");
    }

    [Test]
    public void TheCarry_CountsOnlyWhileTheHullIsStillTheValueItSet()
    {
        var carry = ShipCrewSeats.KeepShare(1, 2400, 1000, null);
        carry.Value.Should().Be(1);
        carry.Exact.Should().BeApproximately(1000.0 / 2400, 1e-9);

        ShipCrewSeats.KeepShare(1, 1000, 2400, carry).Value.Should().Be(1, "the true share of 1 in 2400 is still 1");
        ShipCrewSeats.KeepShare(10, 1000, 2400, carry).Value.Should().Be(24, "the hull was repaired since: the carry no longer counts");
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
        ShipCrewSeats.GetCrewBonusText(ShipSize.Capital, 2, 0, 2).Should().Be("Crew bonus +20% damage, hull and shield (2 of 4 seats)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Large, 0, 0, 0).Should().Be("Crew bonus +0% damage, hull and shield (0 of 2 seats)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Large, 0, 1, 0.4).Should().Be("Crew bonus +8% damage, hull and shield (1 of 2 seats, 1 droid)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Large, 1, 1, 1.4).Should().Be("Crew bonus +28% damage, hull and shield (2 of 2 seats, 1 droid)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Capital, 1, 2, 2.0).Should().Be("Crew bonus +20% damage, hull and shield (3 of 4 seats, 2 droids)");
        ShipCrewSeats.GetCrewBonusText(ShipSize.Medium, 0, 0, 0).Should().BeNull();
    }

    [Test]
    public void TheShipHud_ShowsACrewBonusRow_OnlyOnHullsWithCrewStations()
    {
        var capital = ShipHudRules.BuildStatRows(new ShipHudStats { Size = ShipSize.Capital, PlayerCrewSeats = 3, CrewBonusShare = 3 });
        var fighter = ShipHudRules.BuildStatRows(new ShipHudStats { Size = ShipSize.Small });

        var row = capital.Single(x => x.Label.StartsWith("Crew bonus"));
        row.Label.Should().Be("Crew bonus: damage, hull, shield");
        row.Value.Should().Be("+30%");
        capital.IndexOf(row).Should().Be(capital.FindIndex(x => x.Label.StartsWith("Hull Traits")) + 1);
        capital[capital.IndexOf(row) + 1].Should().BeEquivalentTo(new ShipHudStatRow("Crew stations", "3 of 4"));
        fighter.Should().NotContain(x => x.Label.StartsWith("Crew"));

        var droidRows = ShipHudRules.CrewBonusRows(ShipSize.Large, 0, 1, 0.4);
        droidRows[0].Value.Should().Be("+8%");
        droidRows[1].Value.Should().Be("1 of 2, 1 droid");
    }

    [Test]
    public void TheCrewStationsValue_FitsTheValueColumn_OnTheLargestCrew()
    {
        ShipHudRules.CrewBonusRows(ShipSize.Capital, 1, 3, 2.5)[1].Value
            .Should().Be("4 of 4, 3 droids")
            .And.HaveLength(ShipHudRules.HullTraitsValueLength);
    }

    [Test]
    public void TheText_IsAscii()
    {
        var texts = new[]
        {
            ShipCrewSeats.GetCrewBonusText(ShipSize.Capital, 2, 2, 3.0),
            ShipHudRules.CrewBonusRows(ShipSize.Large, 1, 1, 1.4)[0].Label,
            ShipHudRules.CrewBonusRows(ShipSize.Large, 1, 1, 1.4)[0].Value,
            ShipHudRules.CrewBonusRows(ShipSize.Large, 1, 1, 1.4)[1].Value,
        };

        foreach (var text in texts)
            text.All(c => c < 128).Should().BeTrue(text);
    }
}
