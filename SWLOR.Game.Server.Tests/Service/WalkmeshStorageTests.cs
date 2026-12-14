using System.Numerics;
using System.Text.RegularExpressions;
using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Tests.Service;

public sealed class WalkmeshStorageTests
{
    [Test]
    public void AreaWalkmesh_RoundTripKeepsAnAreaWithoutPlaceablePointsApartFromAnEmptyList()
    {
        var points = new List<Vector3> { new(2f, 4f, 0.5f), new(6f, 8f, 1.25f) };
        var withoutTable = JsonConvert.DeserializeObject<AreaWalkmesh>(
            JsonConvert.SerializeObject(new AreaWalkmesh("veles_sewers", points, null)))!;
        var emptyTable = JsonConvert.DeserializeObject<AreaWalkmesh>(
            JsonConvert.SerializeObject(new AreaWalkmesh("veles_sewers", points, new List<Vector3>())))!;

        withoutTable.Id.Should().Be("veles_sewers");
        withoutTable.WalkPoints.Should().Equal(points);
        withoutTable.PlaceableSpawnPoints.Should().BeNull("an area without a spawn table works its points out on its first placeable spawn");
        emptyTable.PlaceableSpawnPoints.Should().NotBeNull().And.BeEmpty();
    }

    [Test]
    public void ModuleCache_HoldsNoAreaPoints()
    {
        var json = JsonConvert.SerializeObject(new ModuleCache
        {
            LastModuleMTime = 1765500000,
            WalkmeshBakeVersion = 3,
            WalkmeshAreaResrefs = new List<string> { "veles_sewers", "veles_exterior" },
        });

        json.Should().NotContain("WalkmeshesByArea").And.NotContain("PlaceableSpawnPointsByArea");
        JsonConvert.DeserializeObject<ModuleCache>(json)!.Id.Should().Be(ModuleCache.RecordId);
    }

    [Test]
    public void GameCode_NeverReadsTheWholeModuleCacheRecord()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server")))
            root = root.Parent;

        root.Should().NotBeNull();
        var wholeRecordRead = new Regex(@"DB\.(Get|GetRawJson|Search|SearchRawJson)<ModuleCache>");
        var offenders = Directory
            .EnumerateFiles(Path.Combine(root!.FullName, "SWLOR.Game.Server"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => wholeRecordRead.IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(root.FullName, path))
            .ToList();

        offenders.Should().BeEmpty("older module cache records hold every area's points, and reading one whole at startup can pass the Redis timeout");
    }
}
