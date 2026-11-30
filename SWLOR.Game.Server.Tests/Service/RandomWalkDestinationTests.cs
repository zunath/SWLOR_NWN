using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.SpawnService;

namespace SWLOR.Game.Server.Tests.Service;

public class RandomWalkDestinationTests
{
    private const float Step = 2f;

    // A 130 x 150 m area whose spawn points keep 6 m from the west, south and east edges, like the Ruined Farmlands.
    private static Dictionary<(int X, int Y), Vector3> FarmlandLattice()
    {
        var points = new List<Vector3>();
        for (var x = 6; x <= 124; x += 2)
        for (var y = 6; y <= 148; y += 2)
            points.Add(new Vector3(x, y, 5f));

        return RandomWalkDestination.BuildLattice(points, Step);
    }

    private static List<Vector3> AllDestinations(IReadOnlyDictionary<(int X, int Y), Vector3> lattice, Vector3 from)
    {
        var destinations = new List<Vector3>();
        for (var index = 0; ; index++)
        {
            var current = index;
            var exhausted = false;
            if (!RandomWalkDestination.TryPick(lattice, Step, from, count =>
                {
                    exhausted = current >= count;
                    return Math.Min(current, count - 1);
                }, out var destination) || exhausted)
                return destinations;

            destinations.Add(destination);
        }
    }

    [TestCase(129.9f, 83f, TestName = "From the east edge line beside the large rock")]
    [TestCase(0f, 60f, TestName = "From the west edge line")]
    [TestCase(60f, 0f, TestName = "From the south edge line")]
    [TestCase(124f, 84f, TestName = "From the spawn point nearest the east edge")]
    public void Destinations_AreSpawnPointsOffTheOpenEdges(float x, float y)
    {
        var destinations = AllDestinations(FarmlandLattice(), new Vector3(x, y, 5f));

        destinations.Should().NotBeEmpty();
        destinations.Should().OnlyContain(p => p.X >= 6f && p.Y >= 6f && p.X <= 124f,
            "a Thune heading to a spot nearer an open edge hangs over the void");
    }

    [Test]
    public void Destinations_StayWithinTheSearchRadiusAndMoveTheCreature()
    {
        var from = new Vector3(65f, 75f, 5f);

        var destinations = AllDestinations(FarmlandLattice(), from);

        destinations.Should().NotBeEmpty();
        destinations.Should().OnlyContain(p =>
            Vector2.Distance(new Vector2(p.X, p.Y), new Vector2(from.X, from.Y)) >= RandomWalkDestination.MinimumDistance &&
            Vector2.Distance(new Vector2(p.X, p.Y), new Vector2(from.X, from.Y)) <= RandomWalkDestination.SearchRadius);
        destinations.Should().Contain(p => p.X < from.X).And.Contain(p => p.X > from.X)
            .And.Contain(p => p.Y < from.Y).And.Contain(p => p.Y > from.Y);
    }

    [Test]
    public void Destinations_SkipCellsWithoutASpawnPoint()
    {
        var lattice = RandomWalkDestination.BuildLattice(new[] { new Vector3(70f, 70f, 5f), new Vector3(90f, 90f, 5f) }, Step);

        AllDestinations(lattice, new Vector3(66f, 66f, 5f)).Should().Equal(new Vector3(70f, 70f, 5f));
    }

    [Test]
    public void TryPick_WithNoSpawnPointInRange_HeadsForTheNearestWithinTheFallbackRadius()
    {
        var lattice = RandomWalkDestination.BuildLattice(new[] { new Vector3(10f, 10f, 5f), new Vector3(46f, 46f, 5f) }, Step);

        RandomWalkDestination.TryPick(lattice, Step, new Vector3(26f, 26f, 5f), _ => 0, out var destination).Should().BeTrue();
        destination.Should().Be(new Vector3(10f, 10f, 5f));
    }

    [Test]
    public void TryPick_WithNoSpawnPointWithinTheFallbackRadius_ReturnsFalse()
    {
        var lattice = RandomWalkDestination.BuildLattice(new[] { new Vector3(70f, 70f, 5f) }, Step);

        RandomWalkDestination.TryPick(lattice, Step, new Vector3(25f, 25f, 5f), _ => 0, out _).Should().BeFalse(
            "a creature with no spawn point nearby stays put rather than taking the engine walk past the map edge");
    }

    [Test]
    public void TryPick_KeepsTheSpawnPointHeight()
    {
        var lattice = RandomWalkDestination.BuildLattice(new[] { new Vector3(30f, 30f, 7.25f) }, Step);

        RandomWalkDestination.TryPick(lattice, Step, new Vector3(25f, 30f, 5f), _ => 0, out var destination).Should().BeTrue();
        destination.Should().Be(new Vector3(30f, 30f, 7.25f));
    }
}
