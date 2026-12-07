using FluentAssertions;
using NUnit.Framework;
using Nwn.Authoring.Areas.Tiles;
using Nwn.Formats.Tilesets;
using SWLOR.Toolset.Domain.GameData.Lookups;
using SWLOR.Toolset.Domain.GameData.Resources;
using SWLOR.Toolset.Domain.GameData.Tilesets;

namespace SWLOR.Toolset.Tests
{
    /// <summary>
    /// Raising ground on the base-game rural tileset (ttr01) builds its cliff pieces around the raised
    /// tile, as the reference toolset does, instead of lifting one tile and leaving open seams.
    /// </summary>
    public class TileElevationTests
    {
        private const string Rural = "ttr01";

        private static TilesetDefinition? RuralTileset()
        {
            var installPath = NwnInstallLocator.Locate(Environment.GetEnvironmentVariable("NWN_INSTALL_PATH"));
            if (installPath == null)
                return null;

            var repoRoot = Support.ToolsetCorpusPaths.RepositoryRoot ?? FindRepoRoot();
            var index = ResourceIndex.FromHakBuilderConfig(
                Path.Combine(repoRoot, "Build", "hakbuilder.json"),
                Path.Combine(repoRoot, "SWLOR_Haks"),
                KeyBifCatalog.Load(Path.Combine(installPath, "data")));
            return new TilesetCatalog(index).TryGetTileset(Rural, out var tileset) ? tileset : null;
        }

        private static string FindRepoRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "Build", "hakbuilder.json")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new DirectoryNotFoundException("repo root not found");
        }

        [Test]
        public void RaisingAGrassVertexSurroundsItWithRuralCliffPieces()
        {
            var tileset = RuralTileset();
            if (tileset == null)
            {
                Assert.Ignore("No local NWN:EE install; ttr01 is base-game data.");
                return;
            }

            var flat = TilePainter.FindSolidTile(tileset, "Grass")!.Value;
            var grid = new Dictionary<(int, int), PlacedTileState>();
            for (var row = 0; row < 5; row++)
            for (var column = 0; column < 5; column++)
                grid[(column, row)] = new PlacedTileState(flat.TileId, flat.Orientation, 0);

            var changes = TilePainter.AdjustVertexElevation(
                tileset, 5, 5, (column, row) => grid.TryGetValue((column, row), out var tile) ? tile : null, 2, 2, 1);

            changes.Should().NotBeNull("ttr01 has cliff pieces for grass");
            foreach (var change in changes!)
                grid[(change.Col, change.Row)] = new PlacedTileState(change.TileId, change.Orientation, change.HeightLevel);

            changes.Select(change => (change.Col, change.Row)).Should().BeEquivalentTo(
                new[] { (1, 1), (2, 1), (1, 2), (2, 2) },
                "only the four cells meeting at the raised vertex change");
            foreach (var (column, row) in new[] { (1, 1), (2, 1), (1, 2), (2, 2) })
            {
                var definition = tileset.Tiles[grid[(column, row)].TileId];
                new[] { definition.TopLeftHeight, definition.TopRightHeight, definition.BottomLeftHeight, definition.BottomRightHeight }
                    .Should().Contain(1, $"({column},{row}) is a cliff piece");
            }

            AssertVerticesAgree(tileset, grid, 5, 5);

            var lowered = TilePainter.AdjustVertexElevation(
                tileset, 5, 5, (column, row) => grid.TryGetValue((column, row), out var tile) ? tile : null, 2, 2, -1);
            lowered.Should().NotBeNull();
            foreach (var change in lowered!)
                grid[(change.Col, change.Row)] = new PlacedTileState(change.TileId, change.Orientation, change.HeightLevel);
            grid.Values.Should().OnlyContain(tile => tile.HeightLevel == 0 &&
                tileset.Tiles[tile.TileId].TopLeftHeight == 0 && tileset.Tiles[tile.TileId].TopRightHeight == 0 &&
                tileset.Tiles[tile.TileId].BottomLeftHeight == 0 && tileset.Tiles[tile.TileId].BottomRightHeight == 0,
                "lowering the same vertex settles the ground flat again");
        }

        private static void AssertVerticesAgree(
            TilesetDefinition tileset, IReadOnlyDictionary<(int, int), PlacedTileState> grid, int width, int height)
        {
            var seen = new Dictionary<(int, int), int>();
            for (var row = 0; row < height; row++)
            for (var column = 0; column < width; column++)
            {
                var tile = grid[(column, row)];
                var definition = tileset.Tiles[tile.TileId];
                foreach (var (corner, vertex) in new[]
                         {
                             (TileCorner.SouthWest, (column, row)), (TileCorner.SouthEast, (column + 1, row)),
                             (TileCorner.NorthWest, (column, row + 1)), (TileCorner.NorthEast, (column + 1, row + 1))
                         })
                {
                    var absolute = tile.HeightLevel + TileAdjacency.WorldCornerHeight(definition, tile.Orientation, corner);
                    if (seen.TryGetValue(vertex, out var earlier))
                        absolute.Should().Be(earlier, $"every cell meeting at vertex {vertex} agrees on its height");
                    else
                        seen[vertex] = absolute;
                }
            }
        }
    }
}
