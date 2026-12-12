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
        source.Should().Contain("var reachable = GetDerelictReachablePoints(interior, template, entrance, CanWalkStraight);");
    }
}
