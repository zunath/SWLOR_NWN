using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.SpawnService;

namespace SWLOR.Game.Server.Tests.Service;

public class DerelictReachabilityTests
{
    private const float Step = 2f;

    // A 40 x 40 m deck at height 0 with a sunken pit (cells 14-17 on both axes) 3.3 m below it, like the Throne Yacht's
    // bridge: every cell is a walk point, but nothing steps between the deck and the pit.
    private static readonly RandomWalkDestination.TryGetWalkPoint Deck = (int x, int y, out Vector3 point) =>
    {
        point = new Vector3(x * Step, y * Step, IsPit(x, y) ? -3.3f : 0f);
        return x >= 1 && y >= 1 && x <= 19 && y <= 19;
    };

    private static bool IsPit(int x, int y) => x >= 14 && x <= 17 && y >= 14 && y <= 17;

    private static bool CanStep(Vector3 from, Vector3 to) => MathF.Abs(from.Z - to.Z) <= 1f;

    [Test]
    public void TheFlood_ReachesTheDeckButNotTheSunkenPit()
    {
        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4.3f, 4.1f, 0f), Deck, CanStep);

        reachable.Should().ContainKey((10, 10));
        reachable.Should().ContainKey((19, 19));
        reachable.Should().NotContainKey((15, 15));
        reachable.Should().HaveCount(19 * 19 - 16);
    }

    [Test]
    public void ASpotInThePit_IsNotReachable()
    {
        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, CanStep);

        DerelictReachability.IsReachable(reachable, Step, new Vector3(30f, 30f, -3.3f), CanStep).Should().BeFalse();
        DerelictReachability.IsReachable(reachable, Step, new Vector3(20f, 20f, 0f), CanStep).Should().BeTrue();
    }

    [Test]
    public void ASpotBesideAWalkPoint_IsReachableOnlyByAStraightWalk()
    {
        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, CanStep);

        DerelictReachability.IsReachable(reachable, Step, new Vector3(20.6f, 19.7f, 0f), CanStep).Should().BeTrue();
        DerelictReachability.IsReachable(reachable, Step, new Vector3(20.6f, 19.7f, 0f), (_, _) => false).Should().BeFalse();
    }

    [Test]
    public void AWalledOffRoom_IsNotReachable()
    {
        // A wall along x = 21 m with no gap: nothing walks across it.
        static bool Walled(Vector3 from, Vector3 to) => (from.X < 21f) == (to.X < 21f);

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, Walled);

        reachable.Should().ContainKey((10, 5));
        reachable.Should().NotContainKey((11, 5));
    }

    [Test]
    public void ADoor_IsNearTheWalksThroughItsDoorway()
    {
        var doors = new[] { new Vector3(21f, 10f, 0f) };

        DerelictReachability.IsNearAnyDoor(new Vector3(20f, 10f, 0f), new Vector3(22f, 10f, 0f), doors, DerelictReachability.DoorMeters).Should().BeTrue();
        DerelictReachability.IsNearAnyDoor(new Vector3(20f, 14f, 0f), new Vector3(22f, 14f, 0f), doors, DerelictReachability.DoorMeters).Should().BeFalse();
        DerelictReachability.IsNearAnyDoor(new Vector3(20f, 10f, 0f), new Vector3(20f, 10f, 0f), doors, DerelictReachability.DoorMeters).Should().BeTrue();
        DerelictReachability.IsNearAnyDoor(new Vector3(20f, 10f, 0f), new Vector3(22f, 10f, 0f), Array.Empty<Vector3>(), DerelictReachability.DoorMeters).Should().BeFalse();
    }

    // A wall along x = 21 m whose only doorway, at y = 10 m, holds a door. The ground carries the walk through the
    // doorway; the engine's full straight-walk test also counts the closed door's own walkmesh as a wall.
    private static readonly Vector3[] _doorway = { new(21f, 10f, 0f) };
    private static bool GroundCarries(Vector3 from, Vector3 to) =>
        (from.X < 21f) == (to.X < 21f) || MathF.Abs(from.Y - 10f) < 0.1f && MathF.Abs(to.Y - 10f) < 0.1f;
    private static bool FullWalkTest(Vector3 from, Vector3 to) =>
        GroundCarries(from, to) && !DerelictReachability.IsNearAnyDoor(from, to, _doorway, DerelictReachability.DoorMeters);

    [Test]
    public void ARoomBehindALockedDoor_IsNotReachable()
    {
        bool CanWalk(Vector3 from, Vector3 to) =>
            DerelictReachability.CanBoardersWalk(from, to, _doorway, Array.Empty<Vector3>(), GroundCarries, FullWalkTest);

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, CanWalk);

        reachable.Should().ContainKey((10, 3));
        reachable.Should().NotContainKey((11, 3));
        reachable.Should().NotContainKey((11, 5));
        reachable.Should().NotContainKey((19, 19));
    }

    [Test]
    public void ARoomBehindAClosedDoorBoardersOpen_IsReachable()
    {
        bool CanWalk(Vector3 from, Vector3 to) =>
            DerelictReachability.CanBoardersWalk(from, to, Array.Empty<Vector3>(), _doorway, GroundCarries, FullWalkTest);

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, CanWalk);

        reachable.Should().ContainKey((11, 5));
        reachable.Should().ContainKey((19, 19));
    }

    [Test]
    public void AClosedDoor_StillLeavesTheWallBesideItSolid()
    {
        bool CanWalk(Vector3 from, Vector3 to) =>
            DerelictReachability.CanBoardersWalk(from, to, Array.Empty<Vector3>(), _doorway, GroundCarries, FullWalkTest);

        CanWalk(new Vector3(20f, 10f, 0f), new Vector3(22f, 10f, 0f)).Should().BeTrue();
        CanWalk(new Vector3(20f, 12f, 0f), new Vector3(22f, 12f, 0f)).Should().BeFalse();
    }

    [Test]
    public void ADoorwayTooNarrowForAWalkPoint_JoinsTheRoomsOnEitherSide()
    {
        // A wall two meters thick along x = 22 m (lattice column 11) with a doorway at y = 10 m. Its frame leaves no
        // standing room, so the column has no walk point at all, the doorway's included, like the Throne Yacht's bridge door.
        static bool WithWall(int x, int y, out Vector3 point) => Deck(x, y, out point) && x != 11;
        static bool ThroughTheDoorway(Vector3 from, Vector3 to) =>
            MathF.Max(from.X, to.X) < 21f || MathF.Min(from.X, to.X) > 23f ||
            MathF.Abs(from.Y - 10f) < 0.1f && MathF.Abs(to.Y - 10f) < 0.1f;

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), WithWall, ThroughTheDoorway);

        reachable.Should().ContainKey((12, 5));
        reachable.Should().ContainKey((19, 2));
        reachable.Should().NotContainKey((11, 5));
    }

    [Test]
    public void AWallTooThickForAWalkPoint_StillBlocksWithoutADoorway()
    {
        static bool WithWall(int x, int y, out Vector3 point) => Deck(x, y, out point) && x != 11;
        static bool Walled(Vector3 from, Vector3 to) => MathF.Max(from.X, to.X) < 21f || MathF.Min(from.X, to.X) > 23f;

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), WithWall, Walled);

        reachable.Should().ContainKey((10, 10));
        reachable.Should().NotContainKey((12, 5));
    }

    [Test]
    public void AnArrivalWithNoWalkPointBesideIt_ReachesNothing()
    {
        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(100f, 100f, 0f), Deck, CanStep);

        reachable.Should().BeEmpty();
    }

    [Test]
    public void DerelictSpawns_AreCheckedForReach()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        directory.Should().NotBeNull();
        var source = File.ReadAllText(Path.Combine(directory!.FullName, "SWLOR.Game.Server", "Service", "SpaceDerelicts.cs"));

        source.Should().Contain("!isReachable(position)");
        source.Should().Contain("(GetLocked(obj) ? lockedDoors : openableDoors).Add(GetPosition(obj));");
        source.Should().Contain("DerelictReachability.CanBoardersWalk(from, to, lockedDoors, openableDoors,");
        source.Should().Contain("PickDerelictSpot(interior, template, entrance, anchors, 2f, used, IsReachableClearOfDoors)");
        source.Should().Contain("var floor = GetDerelictReachablePoints(interior, template, entrance, CanWalkStraight);");
        // Every placeable that can block a passage is followed by a fresh flood around what stands.
        source.Should().Contain("(int x, int y, out Vector3 point) => floor.TryGetValue((x, y), out point), CanWalkStraight);");
        var dressing = source.IndexOf("foreach (var resref in plan.Dressing)", StringComparison.Ordinal);
        var enemies = source.IndexOf("foreach (var resref in plan.Enemies)", StringComparison.Ordinal);
        var terminals = source.IndexOf("foreach (var resref in plan.Terminals)", StringComparison.Ordinal);
        var strongbox = source.IndexOf("var strongboxSpot", StringComparison.Ordinal);
        source.IndexOf("FloodAroundPlaced();", dressing, StringComparison.Ordinal).Should().BeInRange(dressing, enemies);
        source.IndexOf("FloodAroundPlaced();", terminals, StringComparison.Ordinal).Should().BeInRange(terminals, strongbox);
        source.Substring(terminals, strongbox - terminals).Should().Contain("used, IsReachableClearOfDoors) is { } spot)");
    }
}
