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
    public void ALockedDoor_BlocksTheWalksThroughItsDoorway()
    {
        var doors = new[] { new Vector3(21f, 10f, 0f) };

        DerelictReachability.CrossesLockedDoor(new Vector3(20f, 10f, 0f), new Vector3(22f, 10f, 0f), doors).Should().BeTrue();
        DerelictReachability.CrossesLockedDoor(new Vector3(20f, 14f, 0f), new Vector3(22f, 14f, 0f), doors).Should().BeFalse();
        DerelictReachability.CrossesLockedDoor(new Vector3(20f, 10f, 0f), new Vector3(20f, 10f, 0f), doors).Should().BeTrue();
        DerelictReachability.CrossesLockedDoor(new Vector3(20f, 10f, 0f), new Vector3(22f, 10f, 0f), Array.Empty<Vector3>()).Should().BeFalse();
    }

    [Test]
    public void ARoomBehindALockedDoor_IsNotReachable()
    {
        // A wall along x = 21 m whose only doorway, at y = 10 m, has a locked door.
        var doors = new[] { new Vector3(21f, 10f, 0f) };
        bool ThroughTheDoorway(Vector3 from, Vector3 to) =>
            ((from.X < 21f) == (to.X < 21f) || MathF.Abs(from.Y - 10f) < 0.1f && MathF.Abs(to.Y - 10f) < 0.1f) &&
            !DerelictReachability.CrossesLockedDoor(from, to, doors);

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, ThroughTheDoorway);

        reachable.Should().ContainKey((10, 3));
        reachable.Should().NotContainKey((11, 3));
        reachable.Should().NotContainKey((11, 5));
        reachable.Should().NotContainKey((19, 19));
    }

    [Test]
    public void TheSameRoomWithItsDoorUnlocked_IsReachable()
    {
        static bool ThroughTheDoorway(Vector3 from, Vector3 to) =>
            (from.X < 21f) == (to.X < 21f) || MathF.Abs(from.Y - 10f) < 0.1f && MathF.Abs(to.Y - 10f) < 0.1f;

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), Deck, ThroughTheDoorway);

        reachable.Should().ContainKey((11, 5));
        reachable.Should().ContainKey((19, 19));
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
    public void ADoorwayBetweenTwoLatticeRows_IsCrossedByAKnightsMove()
    {
        // The same thick wall with a doorway 1 m wide centred at y = 11 m, between two lattice rows, like the Throne
        // Yacht's bridge door: no straight or diagonal lattice line crosses the wall inside the doorway.
        static bool WithWall(int x, int y, out Vector3 point) => Deck(x, y, out point) && x != 11;
        static bool ThroughTheDoorway(Vector3 from, Vector3 to)
        {
            if (MathF.Max(from.X, to.X) < 21f || MathF.Min(from.X, to.X) > 23f)
                return true;

            var crossing = from.Y + (22f - from.X) / (to.X - from.X) * (to.Y - from.Y);
            return MathF.Abs(crossing - 11f) < 0.5f;
        }

        var reachable = DerelictReachability.FindReachablePoints(Step, new Vector3(4f, 4f, 0f), WithWall, ThroughTheDoorway);

        reachable.Should().ContainKey((12, 6));
        reachable.Should().ContainKey((19, 19));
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
    public void APlaceable_CanBeWalkedUpToFromAReachedPointBesideIt()
    {
        var reachable = new Dictionary<(int X, int Y), Vector3> { [(5, 5)] = new(10f, 10f, 0f) };

        DerelictReachability.CanWalkUpTo(reachable, new Vector3(12f, 12f, 0f), DerelictReachability.TerminalStandMeters, CanStep).Should().BeTrue();
        DerelictReachability.CanWalkUpTo(reachable, new Vector3(14f, 10f, 0f), DerelictReachability.TerminalStandMeters, CanStep).Should().BeFalse();
        DerelictReachability.CanWalkUpTo(new Dictionary<(int X, int Y), Vector3>(), new Vector3(10f, 10f, 0f),
            DerelictReachability.TerminalStandMeters, CanStep).Should().BeFalse();
    }

    [Test]
    public void APlaceable_IsNotWalkedUpToAcrossAnObstruction()
    {
        // The reached point is 2 m from the placeable, but a crate spanning x = 10.6 to 11.4 m stands between them.
        var reachable = new Dictionary<(int X, int Y), Vector3> { [(5, 5)] = new(10f, 10f, 0f) };
        static bool PastTheCrate(Vector3 from, Vector3 to) => MathF.Max(from.X, to.X) < 10.6f;

        DerelictReachability.CanWalkUpTo(reachable, new Vector3(12f, 10f, 0f), DerelictReachability.TerminalStandMeters, PastTheCrate)
            .Should().BeFalse();
        DerelictReachability.CanWalkUpTo(reachable, new Vector3(12f, 10f, 0f), DerelictReachability.TerminalStandMeters, CanStep)
            .Should().BeTrue();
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
        source.Should().Contain("!DerelictReachability.CrossesLockedDoor(from, to, lockedDoors) && Walkmesh.CanWalkStraight(interior, grid, from, to)");
        source.Should().Contain("var floor = GetDerelictReachablePoints(interior, template, entrance, CanWalkStraight);");
        // Every placeable that can block a passage is followed by a fresh flood around what stands.
        source.Should().Contain("(int x, int y, out Vector3 point) => floor.TryGetValue((x, y), out point), CanWalkStraight);");
        var dressing = source.IndexOf("foreach (var resref in plan.Dressing)", StringComparison.Ordinal);
        var enemies = source.IndexOf("foreach (var resref in plan.Enemies)", StringComparison.Ordinal);
        var terminals = source.IndexOf("foreach (var resref in plan.Terminals)", StringComparison.Ordinal);
        var strongbox = source.IndexOf("var strongboxCandidates", StringComparison.Ordinal);
        // The terminals and the strongbox go before the enemies, so no crate strands an enemy.
        dressing.Should().BeLessThan(terminals);
        terminals.Should().BeLessThan(strongbox);
        strongbox.Should().BeLessThan(enemies);
        source.IndexOf("if (!FloodAroundPlaced())", dressing, StringComparison.Ordinal).Should().BeInRange(dressing, terminals);
        source.IndexOf("if (FloodAroundPlaced() && (reachable.Count == 0 ||", terminals, StringComparison.Ordinal).Should().BeInRange(terminals, strongbox);
        source.IndexOf("if (FloodAroundPlaced() && (reachable.Count == 0 || CanWalkUpToGoals(candidate)))", strongbox, StringComparison.Ordinal)
            .Should().BeInRange(strongbox, enemies);
        // A flood a placed blocker empties fails closed: the blocker is taken away, never the old flood trusted past it.
        source.Should().Contain("if (around.Count == 0)").And.NotContain("checked against the last flood");
        source.Substring(dressing, terminals - dressing).Should().Contain("DestroyObject(piece);");
        // A terminal boarders can no longer walk up to, or that cuts them off from an earlier one, is taken away again.
        source.Substring(terminals, strongbox - terminals).Should()
            .Contain("terminalSpots.Append(spot).All(x => DerelictReachability.CanWalkUpTo(reachable, x, DerelictReachability.TerminalStandMeters, CanWalkStraight))")
            .And.Contain("DestroyObject(terminal);");
    }
}
