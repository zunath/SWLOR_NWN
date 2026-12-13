using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SpawnService;
using SWLOR.Game.Server.Service.StationService;

namespace SWLOR.Game.Server.Tests.Service;

public class SpawnExclusionRulesTests
{
    [Test]
    public void AnExcludedSpawn_WaitsForItsNextRespawn_AtLeastAMinuteAway()
    {
        var now = new System.DateTime(2026, 11, 3, 12, 0, 0, System.DateTimeKind.Utc);

        SpawnExclusionRules.GetExcludedRetryTime(now, 10).Should().Be(now.AddMinutes(10));
        SpawnExclusionRules.GetExcludedRetryTime(now, 0).Should().Be(now.AddMinutes(1), "a spawn with no delay must not retry every heartbeat");
    }

    [Test]
    public void AnExcludedSpawn_StaysQueuedInsteadOfCountingAsAFailure()
    {
        var spawn = File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", "Service", "Spawn.cs"));
        var excluded = spawn.IndexOf("if (spawnResult.WasExcluded)", System.StringComparison.Ordinal);
        var failure = spawn.IndexOf("queuedSpawn.FailureCount++;", System.StringComparison.Ordinal);

        excluded.Should().BeGreaterThan(0);
        excluded.Should().BeLessThan(failure, "exclusion retries at the next respawn before any failure is counted, so the spawn is never dropped");
        spawn.Substring(excluded, failure - excluded).Should().Contain("SpawnExclusionRules.GetExcludedRetryTime(now, detail.RespawnDelayMinutes)");
    }

    [Test]
    public void ARandomPlaceable_DrawsFromThePointsThatLeaveRoomToWalkAroundIt()
    {
        var spawn = File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", "Service", "Spawn.cs"));
        var start = spawn.IndexOf("private static bool TryGetSpawnPosition(", System.StringComparison.Ordinal);
        var end = spawn.IndexOf("private static bool HasActiveRareSpawn(", System.StringComparison.Ordinal);
        start.Should().BeGreaterThan(0);

        spawn.Substring(start, end - start).Should().Contain("? Walkmesh.GetRandomPlaceableLocation(detail.Area)",
            "a resource node or terminal placed at random, in a player city or not, must not seal a narrow passage");
    }

    private static Func<Vector3> Sequence(params Vector3[] candidates)
    {
        var queue = new Queue<Vector3>(candidates);
        return () => queue.Dequeue();
    }

    private static SpawnExclusionZone BuildingAt(float x, float y)
    {
        return new SpawnExclusionZone(new List<Vector2> { new(x, y) }, null, 0f);
    }

    private static SpawnExclusionZone CityHallAt(float x, float y, int cityLevel, float shorterSideMeters)
    {
        var radius = SpawnExclusionRules.GetSettledRadius(cityLevel, shorterSideMeters);
        return new SpawnExclusionZone(new List<Vector2>(), new Vector2(x, y), radius);
    }

    // The buffer around buildings

    [Test]
    public void IsLegal_InsideTheBuffer_IsIllegal()
    {
        var zone = BuildingAt(100, 100);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(100, 100, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(114.9f, 100, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(100, 85.1f, 0)).Should().BeFalse();
    }

    [Test]
    public void IsLegal_ExactlyAtTheBufferEdge_IsLegal()
    {
        var zone = BuildingAt(100, 100);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(115, 100, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(100, 85, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(115.1f, 100, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_BufferIsFifteenMeters()
    {
        SpawnExclusionRules.BuildingBufferMeters.Should().Be(15f);
    }

    [Test]
    public void IsLegal_MeasuresHorizontalDistanceOnly()
    {
        var zone = BuildingAt(100, 100);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(105, 100, 40)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(120, 100, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_MeasuresAcrossTheDiagonal()
    {
        var zone = BuildingAt(100, 100);

        // 10 m on each axis is 14.14 m away: inside. 11 m on each axis is 15.56 m away: outside.
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(110, 110, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(111, 111, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_AnyStructureCanExcludeAPosition()
    {
        var zone = new SpawnExclusionZone(
            new List<Vector2> { new(10, 10), new(200, 200), new(300, 50) },
            null,
            0f);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(205, 195, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(100, 100, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_WithNoZone_AnyPositionIsLegal()
    {
        SpawnExclusionRules.IsLegal(SpawnExclusionZone.None, SpawnExclusionClass.Hostile, new Vector3(0, 0, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(SpawnExclusionZone.None, SpawnExclusionClass.Hostile, new Vector3(160, 160, 0)).Should().BeTrue();
    }

    // The Settled zone

    [TestCase(1, 10f)]
    [TestCase(2, 20f)]
    [TestCase(3, 30f)]
    [TestCase(4, 40f)]
    [TestCase(5, 50f)]
    public void GetSettledRadius_IsTenMetersPerLevelInALargeArea(int level, float expected)
    {
        // 21 of the 29 areas open to cities are 32 tiles across.
        var shorterSide = SpawnExclusionRules.GetShorterSideMeters(32, 32);

        SpawnExclusionRules.GetSettledRadius(level, shorterSide).Should().Be(expected);
    }

    [TestCase(1, 10f)]
    [TestCase(2, 20f)]
    [TestCase(3, 25f)]
    [TestCase(4, 25f)]
    [TestCase(5, 25f)]
    public void GetSettledRadius_AHundredMeterSide_CapsAtAQuarter(int level, float expected)
    {
        var shorterSide = SpawnExclusionRules.GetShorterSideMeters(10, 16);

        shorterSide.Should().Be(100f);
        SpawnExclusionRules.GetSettledRadius(level, shorterSide).Should().Be(expected);
    }

    [TestCase(1, 10f)]
    [TestCase(2, 20f)]
    [TestCase(3, 22.5f)]
    [TestCase(5, 22.5f)]
    public void GetSettledRadius_ANinetyMeterSide_CapsAtAQuarter(int level, float expected)
    {
        var shorterSide = SpawnExclusionRules.GetShorterSideMeters(9, 16);

        shorterSide.Should().Be(90f);
        SpawnExclusionRules.GetSettledRadius(level, shorterSide).Should().Be(expected);
    }

    [Test]
    public void GetShorterSideMeters_UsesTheShorterDimensionInTenMeterTiles()
    {
        SpawnExclusionRules.GetShorterSideMeters(16, 10).Should().Be(100f);
        SpawnExclusionRules.GetShorterSideMeters(10, 16).Should().Be(100f);
        SpawnExclusionRules.GetShorterSideMeters(24, 24).Should().Be(240f);
    }

    [Test]
    public void GetSettledRadius_AMetropolisOnALargeAreaCoversUnderEightPercent()
    {
        var shorterSide = SpawnExclusionRules.GetShorterSideMeters(32, 32);
        var radius = SpawnExclusionRules.GetSettledRadius(5, shorterSide);

        var covered = MathF.PI * radius * radius / (shorterSide * shorterSide);

        covered.Should().BeLessThan(0.08f);
    }

    [Test]
    public void GetSettledRadius_NeverCoversMoreThanAFifthOfAnyArea()
    {
        foreach (var tiles in new[] { 9, 10, 12, 16, 24, 32 })
        {
            var shorterSide = SpawnExclusionRules.GetShorterSideMeters(tiles, tiles);
            var radius = SpawnExclusionRules.GetSettledRadius(5, shorterSide);

            (MathF.PI * radius * radius / (shorterSide * shorterSide)).Should().BeLessThan(0.2f);
        }
    }

    [Test]
    public void GetSettledRadius_ALevelBelowOne_HasNoZone()
    {
        SpawnExclusionRules.GetSettledRadius(0, 320f).Should().Be(0f);
        SpawnExclusionRules.GetSettledRadius(-3, 320f).Should().Be(0f);
    }

    [Test]
    public void IsLegal_InsideTheSettledZone_IsIllegal()
    {
        var zone = CityHallAt(160, 160, 3, 320f);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(160, 160, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(189.9f, 160, 0)).Should().BeFalse();
    }

    [Test]
    public void IsLegal_ExactlyAtTheSettledEdge_IsLegal()
    {
        var zone = CityHallAt(160, 160, 3, 320f);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(190, 160, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(160, 130, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_TheSettledZoneGrowsWithTheCityLevel()
    {
        var position = new Vector3(185, 160, 0);

        SpawnExclusionRules.IsLegal(CityHallAt(160, 160, 2, 320f), SpawnExclusionClass.Hostile, position).Should().BeTrue();
        SpawnExclusionRules.IsLegal(CityHallAt(160, 160, 3, 320f), SpawnExclusionClass.Hostile, position).Should().BeFalse();
    }

    [Test]
    public void IsLegal_TheSettledZoneShrinksToTheAreaCap()
    {
        // A level 5 city on a 100 m side keeps 25 m clear, not 50.
        var zone = CityHallAt(50, 50, 5, 100f);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(70, 50, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(75, 50, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_BufferAndSettledZoneBothApply()
    {
        var zone = new SpawnExclusionZone(new List<Vector2> { new(60, 160) }, new Vector2(160, 160), 20f);

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(170, 160, 0)).Should().BeFalse("it is inside the Settled zone");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(70, 160, 0)).Should().BeFalse("it is inside a building's buffer");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(110, 160, 0)).Should().BeTrue();
    }

    // Which structures count

    [TestCase(StructureType.CityHall)]
    [TestCase(StructureType.Bank)]
    [TestCase(StructureType.Cantina)]
    [TestCase(StructureType.MedicalCenter)]
    [TestCase(StructureType.Starport)]
    [TestCase(StructureType.LabStyle1)]
    [TestCase(StructureType.DuelingRing)]
    [TestCase(StructureType.Corral)]
    [TestCase(StructureType.MarketStall)]
    [TestCase(StructureType.TravelersLodge)]
    [TestCase(StructureType.SmallHouseStyle1)]
    [TestCase(StructureType.MediumHouseStyle3)]
    [TestCase(StructureType.LargeHouseStyle4)]
    public void IsQualifyingStructure_BuildingsAndHouses_Count(StructureType type)
    {
        SpawnExclusionRules.IsQualifyingStructure(type).Should().BeTrue();
    }

    [TestCase(StructureType.Invalid)]
    [TestCase(StructureType.Campfire)]
    [TestCase(StructureType.Fountain)]
    [TestCase(StructureType.LampPost)]
    [TestCase(StructureType.MiningWell)]
    [TestCase(StructureType.Jukebox)]
    [TestCase(StructureType.StationCore)]
    [TestCase(StructureType.Shipyard)]
    [TestCase(StructureType.JumpBeacon)]
    public void IsQualifyingStructure_DecorationsAndOtherStructures_DoNotCount(StructureType type)
    {
        SpawnExclusionRules.IsQualifyingStructure(type).Should().BeFalse();
    }

    [Test]
    public void QualifyingStructures_IncludeEveryHouse()
    {
        var houses = Enum.GetValues<StructureType>()
            .Where(t => t.ToString().Contains("House", StringComparison.Ordinal) && (int)t >= 5000)
            .ToList();

        houses.Should().HaveCount(12);
        houses.Should().OnlyContain(t => SpawnExclusionRules.IsQualifyingStructure(t));
    }

    [Test]
    public void QualifyingStructures_IncludeEveryCityBuilding()
    {
        // A building is a structure restricted to cities that has an interior layout. A station core stands on a
        // station deck, which has no hostile spawns. A new building must be added to SpawnExclusionRules.
        var buildings = Enum.GetValues<StructureType>()
            .Where(t => t != StructureType.StationCore)
            .Select(t => (Type: t, Attribute: t.GetAttribute<StructureType, StructureAttribute>()))
            .Where(x => x.Attribute.RestrictedPropertyTypes == PropertyType.City &&
                        x.Attribute.LayoutType != PropertyLayoutType.Invalid)
            .Select(x => x.Type)
            .ToList();

        buildings.Should().NotBeEmpty();
        buildings.Where(t => !SpawnExclusionRules.IsQualifyingStructure(t)).Should().BeEmpty();
    }

    // Working structures that stand in the open: restricted to cities like a building, but with no interior layout.
    private static readonly StructureType[] OutdoorCityStructures = { StructureType.DuelingRing, StructureType.Corral, StructureType.MarketStall, StructureType.TravelersLodge };

    [Test]
    public void QualifyingStructures_AreAllBuildings()
    {
        // Decorations carry no interior layout and are not restricted to cities, so none may sneak into the set.
        foreach (var type in SpawnExclusionRules.QualifyingStructures)
        {
            var attribute = type.GetAttribute<StructureType, StructureAttribute>();

            if (!OutdoorCityStructures.Contains(type))
                attribute.LayoutType.Should().NotBe(PropertyLayoutType.Invalid, $"{type} must be a building");
            attribute.RestrictedPropertyTypes.Should().Be(PropertyType.City, $"{type} must be a city structure");
        }
    }

    [Test]
    public void QualifyingStructures_IncludeEveryOutdoorCityStructure()
    {
        OutdoorCityStructures.Should().OnlyContain(t => SpawnExclusionRules.IsQualifyingStructure(t));
    }

    // Picking a legal position

    [Test]
    public void TryPickLegalPosition_TakesTheFirstLegalCandidate()
    {
        var zone = BuildingAt(100, 100);

        var picked = SpawnExclusionRules.TryPickLegalPosition(
            zone,
            SpawnExclusionClass.Hostile,
            Sequence(new Vector3(105, 100, 0), new Vector3(110, 100, 0), new Vector3(200, 100, 0), new Vector3(300, 100, 0)),
            10,
            out var position);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(200, 100, 0));
    }

    [Test]
    public void TryPickLegalPosition_WhenEveryCandidateIsIllegal_ReturnsFalse()
    {
        var zone = BuildingAt(100, 100);
        var calls = 0;

        var picked = SpawnExclusionRules.TryPickLegalPosition(
            zone,
            SpawnExclusionClass.Hostile,
            () =>
            {
                calls++;
                return new Vector3(101, 100, 0);
            },
            SpawnSpacing.MaximumAttempts,
            out var position);

        picked.Should().BeFalse();
        position.Should().Be(Vector3.Zero);
        calls.Should().Be(SpawnSpacing.MaximumAttempts);
    }

    [Test]
    public void TryPickLegalPosition_StopsDrawingAtTheFirstLegalCandidate()
    {
        var calls = 0;

        SpawnExclusionRules.TryPickLegalPosition(
            BuildingAt(100, 100),
            SpawnExclusionClass.Hostile,
            () =>
            {
                calls++;
                return new Vector3(300, 300, 0);
            },
            10,
            out _);

        calls.Should().Be(1);
    }

    [Test]
    public void TryPickLegalPosition_StopsAfterTheGivenAttempts()
    {
        var calls = 0;

        SpawnExclusionRules.TryPickLegalPosition(
            BuildingAt(100, 100),
            SpawnExclusionClass.Hostile,
            () =>
            {
                calls++;
                return new Vector3(100, 100, 0);
            },
            3,
            out _);

        calls.Should().Be(3);
    }

    [Test]
    public void TryPickLegalPosition_DrawsAtLeastOnce()
    {
        var picked = SpawnExclusionRules.TryPickLegalPosition(
            SpawnExclusionZone.None,
            SpawnExclusionClass.Hostile,
            Sequence(new Vector3(7, 8, 0)),
            0,
            out var position);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(7, 8, 0));
    }

    [Test]
    public void TryPickLegalPosition_WithNoZone_TakesTheFirstCandidate()
    {
        var picked = SpawnExclusionRules.TryPickLegalPosition(
            SpawnExclusionZone.None,
            SpawnExclusionClass.Hostile,
            Sequence(new Vector3(1, 1, 0), new Vector3(2, 2, 0)),
            10,
            out var position);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(1, 1, 0));
    }

    [Test]
    public void TryPickLegalPosition_Placeable_SkipsALegalCandidateWithoutRoom()
    {
        var zone = BuildingAt(100, 100);
        var occupied = new List<Vector3> { new(200, 200, 0) };

        SpawnExclusionRules.TryPickLegalPosition(
            zone,
            SpawnExclusionClass.ResourceNode,
            Sequence(new Vector3(202, 200, 0), new Vector3(105, 100, 0), new Vector3(260, 200, 0)),
            10,
            out var position,
            occupied);

        position.Should().Be(new Vector3(260, 200, 0));
    }

    [Test]
    public void TryPickLegalPosition_Placeable_WhenNoLegalCandidateHasRoom_UsesTheMostOpenLegalOne()
    {
        var zone = BuildingAt(100, 100);
        var occupied = new List<Vector3> { new(200, 200, 0), new(206, 200, 0) };

        // The candidate at (103, 100) is the most open of all but sits in the building's buffer, so it is not eligible.
        var picked = SpawnExclusionRules.TryPickLegalPosition(
            zone,
            SpawnExclusionClass.ResourceNode,
            Sequence(new Vector3(201, 200, 0), new Vector3(103, 100, 0), new Vector3(203, 200, 0), new Vector3(205, 200, 0)),
            4,
            out var position,
            occupied);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(203, 200, 0));
    }

    [Test]
    public void TryPickLegalPosition_Placeable_WhenEveryCandidateIsIllegal_ReturnsFalse()
    {
        var zone = BuildingAt(100, 100);
        var occupied = new List<Vector3> { new(300, 300, 0) };

        var picked = SpawnExclusionRules.TryPickLegalPosition(
            zone,
            SpawnExclusionClass.ResourceNode,
            Sequence(new Vector3(100, 100, 0), new Vector3(101, 101, 0)),
            2,
            out _,
            occupied);

        picked.Should().BeFalse();
    }

    [Test]
    public void TryPickLegalPosition_Placeable_WithNoZone_MatchesTheExistingSpacing()
    {
        var occupied = new List<Vector3> { new(20, 20, 0), new(26, 20, 0) };
        var candidates = new[] { new Vector3(21, 20, 0), new Vector3(23, 20, 0), new Vector3(25, 20, 0) };

        var expected = SpawnSpacing.PickSpacedPosition(Sequence(candidates), occupied, maximumAttempts: 3);
        SpawnExclusionRules.TryPickLegalPosition(
            SpawnExclusionZone.None,
            SpawnExclusionClass.ResourceNode,
            Sequence(candidates),
            3,
            out var position,
            occupied);

        position.Should().Be(expected);
    }

    // Quest-critical spawns

    [Test]
    public void GetQuestCriticalPosition_OutsideTheZone_StaysPut()
    {
        var zone = BuildingAt(100, 100);
        var original = new Vector3(200, 200, 3);

        var position = SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, new[] { new Vector3(210, 200, 0) });

        position.Should().Be(original);
    }

    [Test]
    public void GetQuestCriticalPosition_InsideTheZone_MovesToTheNearestLegalWalkablePoint()
    {
        var zone = BuildingAt(100, 100);
        var original = new Vector3(105, 100, 0);
        var walkable = new[]
        {
            new Vector3(110, 100, 1),   // inside the buffer
            new Vector3(130, 100, 2),   // legal, 25 m away
            new Vector3(120, 100, 4),   // legal, 15 m away and the nearest
            new Vector3(100, 140, 5),   // legal, 40 m away
        };

        var position = SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, walkable);

        position.Should().Be(new Vector3(120, 100, 4));
    }

    [Test]
    public void GetQuestCriticalPosition_AcceptsAPointExactlyAtTheSearchLimit()
    {
        var zone = BuildingAt(100, 100);
        var original = new Vector3(100, 100, 0);

        var position = SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, new[] { new Vector3(100, 140, 0) });

        // 40 m from the original, but the building buffer reaches only 15 m.
        position.Should().Be(new Vector3(100, 140, 0));
    }

    [Test]
    public void GetQuestCriticalPosition_IgnoresPointsBeyondTheSearchLimit()
    {
        var zone = BuildingAt(100, 100);
        var original = new Vector3(100, 100, 0);

        var position = SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, new[] { new Vector3(100, 140.5f, 0) });

        position.Should().Be(original);
    }

    [Test]
    public void GetQuestCriticalPosition_WhenNoWalkablePointIsLegal_KeepsTheOriginalPoint()
    {
        var zone = BuildingAt(100, 100);
        var original = new Vector3(100, 100, 7);
        var walkable = new[] { new Vector3(105, 100, 0), new Vector3(90, 100, 0), new Vector3(100, 110, 0) };

        var position = SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, walkable);

        position.Should().Be(original);
    }

    [Test]
    public void GetQuestCriticalPosition_WithNoWalkablePoints_KeepsTheOriginalPoint()
    {
        var zone = BuildingAt(100, 100);
        var original = new Vector3(100, 100, 7);

        SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, new List<Vector3>()).Should().Be(original);
    }

    [Test]
    public void GetQuestCriticalPosition_AlsoLeavesTheSettledZone()
    {
        var zone = CityHallAt(160, 160, 3, 320f);
        var original = new Vector3(165, 160, 0);
        var walkable = new[] { new Vector3(170, 160, 0), new Vector3(192, 160, 0), new Vector3(200, 160, 0) };

        var position = SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Hostile, original, walkable);

        position.Should().Be(new Vector3(192, 160, 0));
    }

    [Test]
    public void GetQuestCriticalPosition_SearchLimitIsFortyMeters()
    {
        SpawnExclusionRules.QuestCriticalSearchMeters.Should().Be(40f);
    }

    [Test]
    public void GetQuestCriticalPosition_ResourceNode_OnlyLeavesTheBuffer()
    {
        var zone = new SpawnExclusionZone(new List<Vector2> { new(160, 160) }, new Vector2(160, 160), 30f);
        var insideSettledOutsideBuffer = new Vector3(180, 160, 0);
        var insideBuffer = new Vector3(165, 160, 0);
        var walkable = new[] { new Vector3(176, 160, 3), new Vector3(200, 160, 0) };

        SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.ResourceNode, insideSettledOutsideBuffer, walkable)
            .Should().Be(insideSettledOutsideBuffer);
        SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.ResourceNode, insideBuffer, walkable)
            .Should().Be(new Vector3(176, 160, 3));
    }

    [Test]
    public void GetQuestCriticalPosition_Other_NeverMoves()
    {
        var zone = new SpawnExclusionZone(new List<Vector2> { new(160, 160) }, new Vector2(160, 160), 30f);
        var original = new Vector3(162, 160, 0);

        SpawnExclusionRules.GetQuestCriticalPosition(zone, SpawnExclusionClass.Other, original, new[] { new Vector3(240, 160, 0) })
            .Should().Be(original);
    }

    // Which spawns each class excludes

    private static SpawnExclusionZone CityWithHallAndHouse()
    {
        // City Hall at (160, 160) with a level 3 Settled radius of 30 m, and a house at (60, 160).
        return new SpawnExclusionZone(
            new List<Vector2> { new(160, 160), new(60, 160) },
            new Vector2(160, 160),
            30f);
    }

    [Test]
    public void IsLegal_Hostile_KeepsTheBufferAndStaysOutOfTheSettledZone()
    {
        var zone = CityWithHallAndHouse();

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(70, 160, 0)).Should().BeFalse("it is in a house's buffer");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(185, 160, 0)).Should().BeFalse("it is in the Settled zone");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(110, 160, 0)).Should().BeTrue();
    }

    [Test]
    public void IsLegal_ResourceNode_KeepsTheBufferButMayStandInTheSettledZone()
    {
        var zone = CityWithHallAndHouse();

        // 25 m from City Hall: inside the Settled zone, outside the City Hall's 15 m buffer.
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(185, 160, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(70, 160, 0)).Should().BeFalse("it is in a house's buffer");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(165, 160, 0)).Should().BeFalse("it is in City Hall's buffer");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(174.9f, 160, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(175, 160, 0)).Should().BeTrue("it is on the buffer edge");
    }

    [Test]
    public void IsLegal_Other_IsNeverExcluded()
    {
        var zone = CityWithHallAndHouse();

        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Other, new Vector3(160, 160, 0)).Should().BeTrue("it is on City Hall");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Other, new Vector3(61, 160, 0)).Should().BeTrue("it is on a house");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Other, new Vector3(185, 160, 0)).Should().BeTrue("it is in the Settled zone");
    }

    [Test]
    public void TryPickLegalPosition_Other_TakesTheFirstCandidateWhereverItIs()
    {
        var picked = SpawnExclusionRules.TryPickLegalPosition(
            CityWithHallAndHouse(),
            SpawnExclusionClass.Other,
            Sequence(new Vector3(160, 160, 0), new Vector3(300, 300, 0)),
            10,
            out var position);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(160, 160, 0));
    }

    [Test]
    public void TryPickLegalPosition_Other_PlaceableStillKeepsItsSpacing()
    {
        var occupied = new List<Vector3> { new(160, 160, 0) };

        SpawnExclusionRules.TryPickLegalPosition(
            CityWithHallAndHouse(),
            SpawnExclusionClass.Other,
            Sequence(new Vector3(162, 160, 0), new Vector3(180, 160, 0)),
            10,
            out var position,
            occupied);

        position.Should().Be(new Vector3(180, 160, 0));
    }

    [Test]
    public void TryPickLegalPosition_ResourceNode_AcceptsACandidateInTheSettledZone()
    {
        var picked = SpawnExclusionRules.TryPickLegalPosition(
            CityWithHallAndHouse(),
            SpawnExclusionClass.ResourceNode,
            Sequence(new Vector3(165, 160, 0), new Vector3(185, 160, 0), new Vector3(300, 300, 0)),
            10,
            out var position);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(185, 160, 0));
    }

    [Test]
    public void TryPickLegalPosition_Hostile_SkipsACandidateInTheSettledZone()
    {
        var picked = SpawnExclusionRules.TryPickLegalPosition(
            CityWithHallAndHouse(),
            SpawnExclusionClass.Hostile,
            Sequence(new Vector3(185, 160, 0), new Vector3(300, 300, 0)),
            10,
            out var position);

        picked.Should().BeTrue();
        position.Should().Be(new Vector3(300, 300, 0));
    }

    // Fixed spawns

    private static Func<IEnumerable<Vector3>> Walkable(params Vector3[] points)
    {
        return () => points;
    }

    private static Func<IEnumerable<Vector3>> WalkableNeverNeeded()
    {
        return () => throw new InvalidOperationException("The walkable points were not needed.");
    }

    [TestCase(SpawnExclusionClass.Hostile)]
    [TestCase(SpawnExclusionClass.ResourceNode)]
    [TestCase(SpawnExclusionClass.Other)]
    public void TryResolveFixedPosition_OutsideTheZones_KeepsItsPoint(SpawnExclusionClass spawnClass)
    {
        var original = new Vector3(300, 300, 2);

        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), spawnClass, original, false, WalkableNeverNeeded(), out var position);

        spawn.Should().BeTrue();
        position.Should().Be(original);
    }

    [Test]
    public void TryResolveFixedPosition_Hostile_InsideTheSettledZone_IsSkipped()
    {
        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.Hostile, new Vector3(185, 160, 0), false, WalkableNeverNeeded(), out _);

        spawn.Should().BeFalse();
    }

    [Test]
    public void TryResolveFixedPosition_Hostile_InsideABuffer_IsSkipped()
    {
        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.Hostile, new Vector3(70, 160, 0), false, WalkableNeverNeeded(), out _);

        spawn.Should().BeFalse();
    }

    [Test]
    public void TryResolveFixedPosition_ResourceNode_InsideABuffer_IsSkipped()
    {
        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.ResourceNode, new Vector3(70, 160, 0), false, WalkableNeverNeeded(), out _);

        spawn.Should().BeFalse();
    }

    [Test]
    public void TryResolveFixedPosition_ResourceNode_InsideTheSettledZoneOnly_Spawns()
    {
        var original = new Vector3(185, 160, 0);

        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.ResourceNode, original, false, WalkableNeverNeeded(), out var position);

        spawn.Should().BeTrue();
        position.Should().Be(original);
    }

    [TestCase(160f, 160f)]
    [TestCase(61f, 160f)]
    [TestCase(185f, 160f)]
    public void TryResolveFixedPosition_Other_SpawnsWhereItIsEvenInsideEveryZone(float x, float y)
    {
        var original = new Vector3(x, y, 1);

        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.Other, original, false, WalkableNeverNeeded(), out var position);

        spawn.Should().BeTrue();
        position.Should().Be(original);
    }

    [Test]
    public void TryResolveFixedPosition_QuestCriticalHostile_MovesOutOfTheZone()
    {
        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(),
            SpawnExclusionClass.Hostile,
            new Vector3(165, 160, 0),
            true,
            Walkable(new Vector3(170, 160, 0), new Vector3(200, 160, 4), new Vector3(220, 160, 0)),
            out var position);

        spawn.Should().BeTrue();
        position.Should().Be(new Vector3(200, 160, 4));
    }

    [Test]
    public void TryResolveFixedPosition_QuestCriticalHostile_WithNowhereToGo_KeepsItsPoint()
    {
        var original = new Vector3(165, 160, 0);

        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.Hostile, original, true, Walkable(new Vector3(170, 160, 0)), out var position);

        spawn.Should().BeTrue();
        position.Should().Be(original);
    }

    [Test]
    public void TryResolveFixedPosition_QuestCriticalOther_NeverMoves()
    {
        var original = new Vector3(165, 160, 0);

        var spawn = SpawnExclusionRules.TryResolveFixedPosition(
            CityWithHallAndHouse(), SpawnExclusionClass.Other, original, true, WalkableNeverNeeded(), out var position);

        spawn.Should().BeTrue();
        position.Should().Be(original);
    }

    // Classifying a spawn

    [TestCase(0)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    [TestCase(7)]
    public void GetCreatureClass_ACreatureOutsideTheHostileFaction_IsOther(int factionId)
    {
        SpawnExclusionRules.GetCreatureClass(factionId).Should().Be(SpawnExclusionClass.Other);
    }

    [Test]
    public void GetCreatureClass_ACreatureInTheHostileFaction_IsHostile()
    {
        SpawnExclusionRules.GetCreatureClass(SpawnExclusionRules.HostileFactionId).Should().Be(SpawnExclusionClass.Hostile);
    }

    [Test]
    public void GetPlaceableClass_HarvestAndScavengeNodes_AreResourceNodes()
    {
        SpawnExclusionRules.GetPlaceableClass(true, false, false).Should().Be(SpawnExclusionClass.ResourceNode);
        SpawnExclusionRules.GetPlaceableClass(false, true, false).Should().Be(SpawnExclusionClass.ResourceNode);
        SpawnExclusionRules.GetPlaceableClass(true, true, false).Should().Be(SpawnExclusionClass.ResourceNode);
    }

    [Test]
    public void GetPlaceableClass_Asteroids_AreResourceNodes()
    {
        // Random asteroids keep clear of the player stations standing in their space area.
        SpawnExclusionRules.GetPlaceableClass(false, false, true).Should().Be(SpawnExclusionClass.ResourceNode);
    }

    [Test]
    public void GetPlaceableClass_AnyOtherPlaceable_IsOther()
    {
        // Fishing points, slicing terminals and the like carry neither loot table.
        SpawnExclusionRules.GetPlaceableClass(false, false, false).Should().Be(SpawnExclusionClass.Other);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void GetPlaceableClass_AGroundNode_KeepsTheClassItHadBeforeAsteroidsCounted(bool harvest, bool scavenge)
    {
        // Ground placeables never carry an asteroid loot table, so they classify exactly as before: a resource node
        // when they carry a harvesting or scavenging loot table, otherwise Other.
        var before = harvest || scavenge ? SpawnExclusionClass.ResourceNode : SpawnExclusionClass.Other;

        SpawnExclusionRules.GetPlaceableClass(harvest, scavenge, false).Should().Be(before);
    }

    // Space areas with a player station

    [Test]
    public void ChooseZone_APlayerCity_KeepsItsOwnZoneAndNeverReadsStationExteriors()
    {
        var city = CityWithHallAndHouse();

        var zone = SpawnExclusionRules.ChooseZone(
            true,
            () => city,
            () => throw new AssertionException("a player city's zone never reads the station exteriors"));

        zone.Should().BeSameAs(city, "a ground player city keeps exactly the zone it had before stations counted");
    }

    [Test]
    public void ChooseZone_AnAreaWithoutAStation_HasNoZone()
    {
        var zone = SpawnExclusionRules.ChooseZone(
            false,
            () => throw new AssertionException("only a player property area has a city zone"),
            () => new List<Vector2>());

        zone.Should().BeSameAs(SpawnExclusionZone.None);
    }

    [Test]
    public void ChooseZone_AStationInSpace_KeepsHostilesAndAsteroidsOffItsExteriorAndDock()
    {
        var exterior = new Vector2(160, 160);
        var dock = new Vector2(160, 190);

        var zone = SpawnExclusionRules.ChooseZone(false, () => throw new AssertionException("not a property area"), () => new List<Vector2> { exterior, dock });

        zone.SettledCenter.Should().BeNull("a station in space has no Settled zone");
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(165, 160, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Hostile, new Vector3(160, 196, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.ResourceNode, new Vector3(160, 140, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(zone, SpawnExclusionClass.Other, new Vector3(160, 160, 0)).Should().BeTrue();
    }

    [Test]
    public void ChooseZone_ReadsTheStationsAgainOnEveryCall()
    {
        // A station placed, moved, removed or levelled counts from the next spawn on: nothing is cached.
        var stations = new List<Vector2> { new(50, 50) };
        var first = SpawnExclusionRules.ChooseZone(false, () => SpawnExclusionZone.None, () => stations.ToList());
        stations[0] = new Vector2(250, 250);
        var moved = SpawnExclusionRules.ChooseZone(false, () => SpawnExclusionZone.None, () => stations.ToList());
        stations.Clear();
        var removed = SpawnExclusionRules.ChooseZone(false, () => SpawnExclusionZone.None, () => stations.ToList());

        SpawnExclusionRules.IsLegal(first, SpawnExclusionClass.ResourceNode, new Vector3(50, 55, 0)).Should().BeFalse();
        SpawnExclusionRules.IsLegal(moved, SpawnExclusionClass.ResourceNode, new Vector3(50, 55, 0)).Should().BeTrue();
        SpawnExclusionRules.IsLegal(moved, SpawnExclusionClass.ResourceNode, new Vector3(250, 255, 0)).Should().BeFalse();
        removed.Should().BeSameAs(SpawnExclusionZone.None);
    }

    [Test]
    public void SpawnExclusion_ReadsASpaceAreasStationsLiveWithoutACache()
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", "Service", "SpawnExclusion.cs"));
        var start = source.IndexOf("private static SpawnExclusionZone GetZone(", System.StringComparison.Ordinal);
        var end = source.IndexOf("private static SpawnExclusionZone GetCityZone(", System.StringComparison.Ordinal);
        start.Should().BeGreaterThan(0);
        end.Should().BeGreaterThan(start);

        var getZone = source.Substring(start, end - start);
        getZone.Should().Contain("() => Station.GetExteriorPositions(area)");
        getZone.Should().NotContain("_zonesByCityId", "only a city's zone is cached; a space area's follows its stations at once");
    }

    [Test]
    public void TheBuffer_ClearsTheLargestStationHullAndAnAsteroid()
    {
        // Measured horizontally from each model's origin over all its mesh vertices: the station exterior's hull
        // (c_station3.mdl) reaches 3.9 m at scale 1, and the asteroid model every asteroid blueprint uses (ast1.mdl)
        // reaches 2.82 m. The exterior is scaled by the city level, so the largest hull is the level 5 one.
        const float hullRadiusAtScaleOne = 3.9f;
        const float asteroidRadius = 2.82f;
        var largestHull = hullRadiusAtScaleOne * StationTuning.ExteriorScaleByLevel.Max();

        (largestHull + asteroidRadius).Should().BeLessThanOrEqualTo(SpawnExclusionRules.BuildingBufferMeters,
            "an asteroid at the buffer's edge must not touch the largest station hull");
    }

    [Test]
    public void TheMeasuredModels_AreTheStationExteriorAndEveryAsteroid()
    {
        const int stationExteriorAppearance = 31478; // c_station3
        const int asteroidAppearance = 1068; // ast1
        var utp = Path.Combine(FindRepositoryRoot().FullName, "Module", "utp");

        AppearanceOf(Path.Combine(utp, StationTuning.ExteriorResref + ".utp.json")).Should().Be(stationExteriorAppearance);

        var asteroids = Directory.GetFiles(utp, "*.utp.json")
            .Where(path => File.ReadAllText(path, Encoding.Latin1).Contains("\"" + SpawnExclusion.AsteroidLootTableVariable + "\""))
            .ToList();
        asteroids.Should().NotBeEmpty();
        asteroids.Select(AppearanceOf).Should().OnlyContain(appearance => appearance == asteroidAppearance,
            "the buffer was sized for the ast1 asteroid model; a larger asteroid needs the buffer checked again");
    }

    private static int AppearanceOf(string utpPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(utpPath, Encoding.Latin1));
        return document.RootElement.GetProperty("Appearance").GetProperty("value").GetInt32();
    }

    [Test]
    public void HostileFactionId_IsTheOnlyFactionInTheModuleThatDislikesPlayers()
    {
        var path = Path.Combine(FindRepositoryRoot().FullName, "Module", "fac", "repute.fac.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path, Encoding.Latin1));

        var factions = document.RootElement.GetProperty("FactionList").GetProperty("value").EnumerateArray()
            .Select(f => f.GetProperty("FactionName").GetProperty("value").GetString())
            .ToList();

        // A faction's Id is its position in the list. Faction 0 is the player faction.
        factions[SpawnExclusionRules.HostileFactionId].Should().Be("Hostile");

        // FactionID1 is the player faction here, FactionID2 the faction giving the opinion, and FactionRep its opinion.
        var dislikePlayers = document.RootElement.GetProperty("RepList").GetProperty("value").EnumerateArray()
            .Where(r => r.GetProperty("FactionID1").GetProperty("value").GetInt32() == 0 &&
                        r.GetProperty("FactionRep").GetProperty("value").GetInt32() < 11)
            .Select(r => r.GetProperty("FactionID2").GetProperty("value").GetInt32())
            .ToList();

        dislikePlayers.Should().BeEquivalentTo(new[] { SpawnExclusionRules.HostileFactionId });
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return directory;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }
}
