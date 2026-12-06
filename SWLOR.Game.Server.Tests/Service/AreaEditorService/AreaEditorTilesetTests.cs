using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTilesetTests
{
    /// <summary>Checks that a well-formed set file parses into the editor's view of it.</summary>
    [Test]
    public void Parse_ReadsTerrainsCrossersTilesAndDefault()
    {
        var tileset = AreaEditorTestTileset.Create();

        tileset.IsUsable.Should().BeTrue();
        tileset.ResRef.Should().Be("tst01");
        tileset.Name.Should().Be("Test Land");
        tileset.TileCount.Should().Be(AreaEditorTestTileset.TileCountWithCliffs);
        tileset.Terrains.Should().Equal("Grass", "Water");
        tileset.Crossers.Should().Equal("Road");
        tileset.CanChangeHeight.Should().BeTrue();
        tileset.DefaultTile.Should().Be(new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0));
    }

    /// <summary>Checks that tileset without cliff pieces cannot change height.</summary>
    [Test]
    public void Parse_WithoutCliffTiles_CannotChangeHeight()
    {
        var tileset = AreaEditorTestTileset.Create(withCliffs: false);

        tileset.CanChangeHeight.Should().BeFalse();
        tileset.TileCount.Should().Be(AreaEditorTestTileset.TileCountWithoutCliffs);
    }

    /// <summary>Checks the palette is split into tile, feature and group entries and terrain brushes are skipped.</summary>
    [Test]
    public void Parse_BuildsPaletteEntries()
    {
        var tileset = AreaEditorTestTileset.Create();

        tileset.Entries.Count(e => e.Kind == AreaEditorPaletteKind.Tile).Should().Be(AreaEditorTestTileset.TileCountWithCliffs);
        tileset.Entries.Count(e => e.Kind == AreaEditorPaletteKind.Feature).Should().Be(1);
        tileset.Entries.Count(e => e.Kind == AreaEditorPaletteKind.Group).Should().Be(1);

        var feature = AreaEditorTestTileset.Feature(tileset);
        feature.Kind.Should().Be(AreaEditorPaletteKind.Feature);
        feature.Columns.Should().Be(2);
        feature.Rows.Should().Be(1);
        feature.TileIds.Should().Equal(0, 1);

        var group = AreaEditorTestTileset.Group(tileset);
        group.Kind.Should().Be(AreaEditorPaletteKind.Group);
        group.Columns.Should().Be(2);
        group.Rows.Should().Be(2);
        group.TileIds.Should().Equal(0, 1, 2, -1);
    }

    /// <summary>Checks icons are the lower-cased ImageMap2D of the first real tile, or empty.</summary>
    [Test]
    public void Parse_EntryIconIsLowerCasedImageMapOfFirstTile()
    {
        var tileset = AreaEditorTestTileset.Create();

        AreaEditorTestTileset.Feature(tileset).Icon.Should().Be("tgr_solid");
        tileset.Entries.First(e => e.Kind == AreaEditorPaletteKind.Tile && e.TileIds[0] == AreaEditorTestTileset.Water)
            .Icon.Should().Be("twa_solid");
        tileset.Entries.First(e => e.Kind == AreaEditorPaletteKind.Tile && e.TileIds[0] == AreaEditorTestTileset.WaterOneCorner)
            .Icon.Should().BeEmpty();
    }

    /// <summary>Checks the name falls back from the unlocalized name to the string table to the set name to the resref.</summary>
    [Test]
    public void Parse_NameFallbackOrder()
    {
        var withDisplay = AreaEditorTileset.Parse("abc", AreaEditorTestTileset.BuildSetText(generalExtra: "DisplayName=77"), id => id == 77 ? "From Tlk" : "");
        withDisplay.Name.Should().Be("From Tlk");

        var blankResolve = AreaEditorTileset.Parse("abc", AreaEditorTestTileset.BuildSetText(generalExtra: "DisplayName=77"), id => "  ");
        blankResolve.Name.Should().Be("TST01");

        var throwingResolve = AreaEditorTileset.Parse("abc", AreaEditorTestTileset.BuildSetText(generalExtra: "DisplayName=77"), id => throw new InvalidOperationException());
        throwingResolve.Name.Should().Be("TST01");

        var unlocalizedWins = AreaEditorTileset.Parse("abc", AreaEditorTestTileset.BuildSetText(generalExtra: "UnlocalizedName=Wins\nDisplayName=77"), id => "From Tlk");
        unlocalizedWins.Name.Should().Be("Wins");

        var noNames = AreaEditorTileset.Parse("ABC", "[GENERAL]\nFloor=Grass\n");
        noNames.Name.Should().Be("abc");
    }

    /// <summary>Checks malformed or empty text yields an unusable tileset rather than throwing.</summary>
    [Test]
    public void Parse_MalformedText_IsUnusableNotAnException()
    {
        foreach (var text in new[] { null, "", "   ", "garbage with no sections", "[[[ ]]\n=\n[TILE0]\nTopLeft", "[GENERAL]\nName=\n[TILE0]\nModel=x" })
        {
            var tileset = AreaEditorTileset.Parse("bad", text);

            tileset.IsUsable.Should().BeFalse($"text was '{text}'");
            tileset.DefaultTile.Should().BeNull();
            tileset.Entries.Should().NotBeNull();
            tileset.Terrains.Should().NotBeNull();
        }

        AreaEditorTileset.FromDefinition("bad", null).IsUsable.Should().BeFalse();
        AreaEditorTileset.Parse(null, null).ResRef.Should().BeEmpty();
    }
}
