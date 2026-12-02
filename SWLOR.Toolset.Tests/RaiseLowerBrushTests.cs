using Avalonia.Headless.NUnit;
using FluentAssertions;
using NUnit.Framework;
using Nwn.Authoring.Areas.Tiles;
using Nwn.Authoring.Documents.Native;
using Nwn.Formats.Tilesets;
using SWLOR.Toolset.Domain.GameData.Lookups;
using SWLOR.Toolset.Domain.GameData.Resources;
using SWLOR.Toolset.Domain.GameData.Tilesets;
using SWLOR.Toolset.Domain.Render;
using SWLOR.Toolset.Domain.Workspace;
using SWLOR.Toolset.Editors;
using SWLOR.Toolset.Services;
using SWLOR.Toolset.Workspace;

namespace SWLOR.Toolset.Tests
{
    /// <summary>
    /// The tile palette's Raise/Lower brush in the area editor: armed from the palette, a left
    /// click raises the ground at a vertex and a right click lowers it, as in the reference toolset.
    /// Runs on prefabgridgrass, a rural (ttr01) area, so it needs a local NWN:EE install.
    /// </summary>
    [TestFixture]
    public sealed class RaiseLowerBrushTests
    {
        private const string AreaResRef = "prefabgridgrass";
        private string _moduleRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _moduleRoot = Path.Combine(Path.GetTempPath(), $"swlor-raise-lower-{Guid.NewGuid():N}");
            foreach (var folder in CorpusLocator.GffFolders)
                Directory.CreateDirectory(Path.Combine(_moduleRoot, folder));
            foreach (var folder in new[] { "are", "git", "gic" })
            {
                File.Copy(
                    Path.Combine(CorpusLocator.ModuleDirectory, folder, $"{AreaResRef}.{folder}.json"),
                    Path.Combine(_moduleRoot, folder, $"{AreaResRef}.{folder}.json"));
            }
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_moduleRoot))
                Directory.Delete(_moduleRoot, recursive: true);
        }

        [AvaloniaTest]
        public async Task TheBrushRaisesOnClickLowersOnRightClickAndExplainsARefusal()
        {
            var resources = BaseGameResources();
            if (resources == null)
            {
                Assert.Ignore("No local NWN:EE install; ttr01 is base-game data.");
                return;
            }

            await resources.InitializationTask;
            var catalog = new TilesetCatalog(resources);
            catalog.TryGetTileset("ttr01", out var tileset).Should().BeTrue();
            var editor = new AreaEditorViewModel(
                AreaResRef,
                new ModuleWorkspace(_moduleRoot),
                new LookupOptionProvider(new WorkspaceContext(_ => throw new NotSupportedException(), new OutputLogService())),
                gameCodeIndex: null,
                new OutputLogService(),
                tilesetCatalog: catalog,
                tileModelCache: new TileModelCache(resources),
                resourceIndex: resources,
                prompts: new StubPrompts());

            var brush = TilePaletteBuilder.Build(tileset).Categories
                .Single(category => category.Name == TilePaletteBuilder.TerrainCategoryName)
                .Entries.Single(entry => entry.IsElevation);
            editor.ArmTilePlacement(brush).Should().BeTrue();
            editor.TilePlacementTargetsVertex.Should().BeTrue();
            editor.TilePlacementUsesRightClick.Should().BeTrue("a right click lowers instead of disarming");
            editor.PlacementStatus.Should().Contain("right click lowers");

            var (column, row) = FlatGrassVertex(tileset, LoadArea());
            editor.CommitTilePlacement(column, row);

            editor.IsDirty.Should().BeTrue();
            editor.IsTilePlacementPending.Should().BeTrue("the brush stays armed between clicks");
            (await editor.TrySaveAsync()).Should().BeTrue();
            CellsAround(column, row).Select(cell => Raised(tileset, LoadArea(), cell)).Should().OnlyContain(raised => raised,
                "every cell meeting at the vertex now has a raised corner");

            editor.CommitTileSecondary(column, row);
            (await editor.TrySaveAsync()).Should().BeTrue();
            CellsAround(column, row).Select(cell => Raised(tileset, LoadArea(), cell)).Should().OnlyContain(raised => !raised,
                "the right click lowered the same ground back");

            editor.CommitTileSecondary(column, row);
            editor.SceneStatus.Should().Contain("already at the lowest level");
            editor.IsDirty.Should().BeFalse("a refused lower writes nothing");
        }

        private ResourceIndex? BaseGameResources()
        {
            var installPath = NwnInstallLocator.Locate(Environment.GetEnvironmentVariable("NWN_INSTALL_PATH"));
            if (installPath == null)
                return null;

            var repoRoot = Support.ToolsetCorpusPaths.RepositoryRoot ?? FindRepoRoot();
            return ResourceIndex.FromHakBuilderConfig(
                Path.Combine(repoRoot, "Build", "hakbuilder.json"),
                Path.Combine(repoRoot, "SWLOR_Haks"),
                KeyBifCatalog.Load(Path.Combine(installPath, "data")));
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

        private AreDocument LoadArea() => AreDocument.Parse(
            File.ReadAllBytes(Path.Combine(_moduleRoot, "are", $"{AreaResRef}.are.json")));

        private static (int Column, int Row)[] CellsAround(int column, int row) =>
            new[] { (column, row), (column - 1, row), (column, row - 1), (column - 1, row - 1) };

        private static bool Raised(TilesetDefinition tileset, AreDocument area, (int Column, int Row) cell)
        {
            var state = AreaTiles.StateAt(area, cell.Column, cell.Row)!.Value;
            var tile = tileset.Tiles[state.TileId];
            return state.HeightLevel > 0 || tile.TopLeftHeight > 0 || tile.TopRightHeight > 0 ||
                   tile.BottomLeftHeight > 0 || tile.BottomRightHeight > 0;
        }

        /// <summary>An inner vertex whose four cells are flat, open grass at level 0.</summary>
        private static (int Column, int Row) FlatGrassVertex(TilesetDefinition tileset, AreDocument area)
        {
            bool FlatGrass((int Column, int Row) cell)
            {
                if (AreaTiles.StateAt(area, cell.Column, cell.Row) is not { HeightLevel: 0 } state)
                    return false;
                var tile = tileset.Tiles[state.TileId];
                return !Raised(tileset, area, cell) &&
                       new[] { tile.TopLeft, tile.TopRight, tile.BottomLeft, tile.BottomRight }
                           .All(terrain => terrain.Equals("Grass", StringComparison.OrdinalIgnoreCase)) &&
                       new[] { tile.Top, tile.Right, tile.Bottom, tile.Left }.All(string.IsNullOrEmpty);
            }

            for (var row = 1; row < AreaTiles.Height(area); row++)
            for (var column = 1; column < AreaTiles.Width(area); column++)
            {
                if (CellsAround(column, row).All(FlatGrass))
                    return (column, row);
            }

            throw new AssertionException("prefabgridgrass has no flat grass vertex to raise");
        }

        private sealed class StubPrompts : IEditorPromptService
        {
            public Task<UnsavedChangesChoice> ConfirmCloseAsync(string name) =>
                Task.FromResult(UnsavedChangesChoice.Cancel);

            public Task<ExternalChangeChoice> ConfirmExternalChangeAsync(string path) =>
                Task.FromResult(ExternalChangeChoice.Cancel);

            public Task<string?> PromptForTextAsync(
                string headline, string message, string initialValue, string confirmLabel) =>
                Task.FromResult<string?>(null);

            public Task<bool> ConfirmDestructiveAsync(string headline, string message, string confirmLabel) =>
                Task.FromResult(false);
        }
    }
}
