using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A destroyed ship's wreck must leave its loot container clickable: a player reported a small fighter's wreck
/// covering the loot so it could not be opened without a Salvager.
/// </summary>
public class ShipWreckPlacementTests
{
    private const float AreaSize = 320f;
    private static readonly Vector3 Ship = new(160f, 160f, 2f);

    [TestCase(ShipSize.Small)]
    [TestCase(ShipSize.Medium)]
    [TestCase(ShipSize.Large)]
    [TestCase(ShipSize.Capital)]
    public void GetPosition_LeavesTheLootContainerClearOfTheWreck(ShipSize size)
    {
        var radius = (size == ShipSize.Capital ? ShipWreckPlacement.CapitalWreckRadius : ShipWreckPlacement.WreckRadius) *
                     ShipWreckPlacement.Scale(size);

        var position = ShipWreckPlacement.GetPosition(Ship, 0f, size, AreaSize, AreaSize);

        Vector2.Distance(new Vector2(position.X, position.Y), new Vector2(Ship.X, Ship.Y))
            .Should().BeApproximately(radius + ShipWreckPlacement.LootClearance, 0.001f);
        position.Z.Should().Be(Ship.Z);
    }

    [Test]
    public void GetPosition_IsBehindTheShip()
    {
        // Facing 90 is north (+Y), so behind is south.
        var position = ShipWreckPlacement.GetPosition(Ship, 90f, ShipSize.Small, AreaSize, AreaSize);

        position.X.Should().BeApproximately(Ship.X, 0.001f);
        position.Y.Should().BeApproximately(Ship.Y - ShipWreckPlacement.Offset(ShipSize.Small), 0.001f);
    }

    [Test]
    public void GetPosition_GoesAheadWhenBehindWouldLeaveTheArea()
    {
        var nearSouthEdge = new Vector3(160f, 1f, 0f);

        var position = ShipWreckPlacement.GetPosition(nearSouthEdge, 90f, ShipSize.Large, AreaSize, AreaSize);

        position.Y.Should().BeApproximately(nearSouthEdge.Y + ShipWreckPlacement.Offset(ShipSize.Large), 0.001f);
    }

    [TestCase(135f)]
    [TestCase(45f)]
    [TestCase(225f)]
    [TestCase(315f)]
    public void GetPosition_KeepsTheFullClearanceWhenTheShipDiesInACorner(float facing)
    {
        // A corner can rule out both behind and ahead; a side direction must then keep the whole distance.
        var corner = new Vector3(0.3f, 0.3f, 0f);
        var loot = new Vector2(ShipWreckPlacement.EdgeMargin, ShipWreckPlacement.EdgeMargin);

        var position = ShipWreckPlacement.GetPosition(corner, facing, ShipSize.Capital, AreaSize, AreaSize);

        Vector2.Distance(new Vector2(position.X, position.Y), loot)
            .Should().BeApproximately(ShipWreckPlacement.Offset(ShipSize.Capital), 0.001f);
        position.X.Should().BeInRange(ShipWreckPlacement.EdgeMargin, AreaSize - ShipWreckPlacement.EdgeMargin);
        position.Y.Should().BeInRange(ShipWreckPlacement.EdgeMargin, AreaSize - ShipWreckPlacement.EdgeMargin);
    }

    [Test]
    public void GetPosition_StaysInsideAnAreaTooSmallForEitherSide()
    {
        var position = ShipWreckPlacement.GetPosition(new Vector3(3f, 3f, 0f), 0f, ShipSize.Capital, 6f, 6f);

        position.X.Should().BeInRange(ShipWreckPlacement.EdgeMargin, 6f - ShipWreckPlacement.EdgeMargin);
        position.Y.Should().BeInRange(ShipWreckPlacement.EdgeMargin, 6f - ShipWreckPlacement.EdgeMargin);
    }

    [Test]
    public void Scale_GrowsWithTheShip()
    {
        ShipWreckPlacement.Scale(ShipSize.Small).Should().BeLessThan(ShipWreckPlacement.Scale(ShipSize.Medium));
        ShipWreckPlacement.Scale(ShipSize.Medium).Should().BeLessThan(ShipWreckPlacement.Scale(ShipSize.Large));
        ShipWreckPlacement.Scale(ShipSize.Large).Should().BeLessThan(ShipWreckPlacement.Scale(ShipSize.Capital));
        ShipWreckPlacement.Scale(ShipSize.Capital).Should().Be(1f);
    }
}
