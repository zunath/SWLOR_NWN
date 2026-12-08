#nullable enable
using System.Numerics;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using static SWLOR.NWN.API.NWScript.NWScript;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The walkmesh the AI tests give the idle and action code: an in-bounds random walk counts as one random walk command on the
/// engine, so the tests count walks the same way whatever walk points an area has. Nothing else is baked here.
/// </summary>
public sealed class RandomWalkWalkmesh : IWalkmeshService
{
    /// <summary>The return-home flag of each in-bounds random walk, in order.</summary>
    public List<bool> Walks { get; } = new();

    public void ActionRandomWalkInBounds(bool returnsHome)
    {
        Walks.Add(returnsHome);
        ActionRandomWalk();
    }

    public void LoadWalkmeshes() => throw new NotSupportedException();

    public void RetrieveWalkmeshes() => throw new NotSupportedException();

    public Location GetRandomLocation(uint area) => throw new NotSupportedException();

    public Location GetRandomPlaceableLocation(uint area) => throw new NotSupportedException();

    public IReadOnlyList<Vector3> GetPlaceableSpawnPoints(uint area) => throw new NotSupportedException();

    public WalkableGrid CreateWalkGrid(uint area) => throw new NotSupportedException();

    public bool CanWalkStraight(uint area, WalkableGrid grid, Vector3 from, Vector3 to) => throw new NotSupportedException();

    public ulong GetNoSpawnZonesAt(uint area, Vector3 position) => throw new NotSupportedException();

    public bool TryGetWalkPoint(uint area, int cellX, int cellY, ulong allowedZones, out Vector3 point) => throw new NotSupportedException();
}
