using System.Collections.Generic;
using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.SpawnService;

namespace SWLOR.Game.Server.Tests.Service;

public class RandomWalkDestinationTests
{
    private const float Step = 2f;

    // A 130 x 150 m field whose walk points keep 6 m from the west, south and east edges, like the Ruined Farmlands.
    private static RandomWalkDestination.TryGetWalkPoint Farmland() => Cells((x, y) => x >= 3 && y >= 3 && x <= 62 && y <= 74);

    private static RandomWalkDestination.TryGetWalkPoint Cells(Func<int, int, bool> isWalkPoint) =>
        (int x, int y, out Vector3 point) =>
        {
            point = new Vector3(x * Step, y * Step, 5f);
            return isWalkPoint(x, y);
        };

    // Every destination the picker can return, by refusing each one it has already returned.
    private static List<Vector3> AllDestinations(RandomWalkDestination.TryGetWalkPoint walkPoints, Vector3 from)
    {
        var destinations = new List<Vector3>();
        var accepted = new HashSet<(int, int)>();
        while (RandomWalkDestination.TryPick(Step, from, count => count - 1,
                   (int x, int y, out Vector3 point) => walkPoints(x, y, out point) && !accepted.Contains((x, y)),
                   out var destination))
        {
            destinations.Add(destination);
            accepted.Add(((int)MathF.Round(destination.X / Step), (int)MathF.Round(destination.Y / Step)));
        }

        return destinations;
    }

    [TestCase(129.9f, 83f, TestName = "From the east edge line beside the large rock")]
    [TestCase(0f, 60f, TestName = "From the west edge line")]
    [TestCase(60f, 0f, TestName = "From the south edge line")]
    [TestCase(124f, 84f, TestName = "From the walk point nearest the east edge")]
    public void Destinations_AreWalkPointsOffTheOpenEdges(float x, float y)
    {
        var destinations = AllDestinations(Farmland(), new Vector3(x, y, 5f));

        destinations.Should().NotBeEmpty();
        destinations.Should().OnlyContain(p => p.X >= 6f && p.Y >= 6f && p.X <= 124f,
            "a Thune heading to a spot nearer an open edge hangs over the void");
    }

    [Test]
    public void Destinations_StayWithinTheSearchRadiusAndMoveTheCreature()
    {
        var from = new Vector3(65f, 75f, 5f);

        var destinations = AllDestinations(Farmland(), from);

        destinations.Should().HaveCountGreaterThan(60);
        destinations.Should().OnlyContain(p =>
            Vector2.Distance(new Vector2(p.X, p.Y), new Vector2(from.X, from.Y)) >= RandomWalkDestination.MinimumDistance &&
            Vector2.Distance(new Vector2(p.X, p.Y), new Vector2(from.X, from.Y)) <= RandomWalkDestination.SearchRadius);
        destinations.Should().Contain(p => p.X < from.X).And.Contain(p => p.X > from.X)
            .And.Contain(p => p.Y < from.Y).And.Contain(p => p.Y > from.Y);
    }

    [Test]
    public void TryPick_SkipsCellsThatAreNoWalkPoint()
    {
        var walkPoints = Cells((x, y) => (x, y) == (35, 35));

        AllDestinations(walkPoints, new Vector3(66f, 66f, 5f)).Should().Equal(new Vector3(70f, 70f, 5f));
    }

    [Test]
    public void TryPick_WithNoWalkPointInRange_StaysPut()
    {
        var walkPoints = Cells((x, y) => (x, y) == (5, 5) || (x, y) == (40, 40));

        RandomWalkDestination.TryPick(Step, new Vector3(40f, 40f, 5f), _ => 0, walkPoints, out _).Should().BeFalse(
            "a creature with nowhere to walk stays put rather than taking the engine walk past the map edge");
        RandomWalkDestination.TryPick(Step, new Vector3(10.5f, 10f, 5f), _ => 0, walkPoints, out _).Should().BeFalse(
            "the only walk point in range is too close to count as a walk");
    }

    [Test]
    public void TryPick_ReturnsTheWalkPointOnTheGround()
    {
        RandomWalkDestination.TryGetWalkPoint raised = (int x, int y, out Vector3 point) =>
        {
            point = new Vector3(x * Step, y * Step, 7.25f);
            return (x, y) == (15, 15);
        };

        RandomWalkDestination.TryPick(Step, new Vector3(25f, 30f, 5f), _ => 0, raised, out var destination).Should().BeTrue();
        destination.Should().Be(new Vector3(30f, 30f, 7.25f));
    }

    [Test]
    public void TryPick_WithALeash_KeepsTheWalkInsideTheHomeRadius()
    {
        var home = new Vector3(60f, 60f, 5f);
        var from = new Vector3(72f, 60f, 5f);
        var destinations = new List<Vector3>();
        var accepted = new HashSet<(int, int)>();
        var walkPoints = Farmland();
        while (RandomWalkDestination.TryPick(Step, from, count => count - 1,
                   (int x, int y, out Vector3 point) => walkPoints(x, y, out point) && !accepted.Contains((x, y)),
                   out var destination, home, 15f))
        {
            destinations.Add(destination);
            accepted.Add(((int)MathF.Round(destination.X / Step), (int)MathF.Round(destination.Y / Step)));
        }

        destinations.Should().NotBeEmpty().And.OnlyContain(p => Vector3.Distance(p, home) <= 15f,
            "the AI does not interrupt a walk to send a creature home, so the walk must end inside its leash");
        destinations.Should().Contain(p => p.X > from.X, "the leash still leaves room to walk away from home");
    }

    [Test]
    public void TryPick_PrefersAWalkPointItCanWalkToInAStraightLine()
    {
        // A rock east of the creature: walk points past it are reached only by walking around it.
        var from = new Vector3(60f, 60f, 5f);
        bool Straight(Vector3 start, Vector3 end) => end.X <= start.X;

        for (var first = 0; first < 60; first++)
        {
            var calls = 0;
            RandomWalkDestination.TryPick(Step, from, count => calls++ == 0 ? first % count : 0, Farmland(),
                out var destination, canWalkStraight: Straight).Should().BeTrue();
            destination.X.Should().BeLessThanOrEqualTo(from.X, "a walk around the rock ran along the map edge past it");
        }
    }

    [Test]
    public void TryPick_WithNoStraightWalkLeft_WalksAroundTheObstacle()
    {
        var from = new Vector3(60f, 60f, 5f);

        RandomWalkDestination.TryPick(Step, from, _ => 0, Farmland(), out var destination,
            canWalkStraight: (_, _) => false).Should().BeTrue("a creature boxed in by obstacles still wanders");
        Vector2.Distance(new Vector2(destination.X, destination.Y), new Vector2(from.X, from.Y))
            .Should().BeInRange(RandomWalkDestination.MinimumDistance, RandomWalkDestination.SearchRadius);
    }

    [Test]
    public void TryPick_TriesEachCellOnce()
    {
        var tried = new List<(int, int)>();
        RandomWalkDestination.TryPick(Step, new Vector3(50f, 50f, 5f), _ => 0, (int x, int y, out Vector3 point) =>
        {
            tried.Add((x, y));
            point = default;
            return false;
        }, out _).Should().BeFalse();

        tried.Should().OnlyHaveUniqueItems().And.HaveCountGreaterThan(60);
    }
}
