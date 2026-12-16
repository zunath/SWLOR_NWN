using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTilesetTests
{
    /// <summary>
    /// Checks a crosser that only sloping tiles carry is not offered to draw: it is how the tileset names
    /// the slopes of raised ground, which come from Raise and Lower. The road, on level tiles, stays.
    /// </summary>
    [Test]
    public void Parse_CrosserOnlyOnSlopingTiles_IsNotOffered()
    {
        var tileset = AreaEditorTestTileset.Create(withSlopeCrosser: true);

        tileset.Definition.Crossers.Select(crosser => crosser.Name)
            .Should().Equal("Road", AreaEditorTestTileset.SlopeCrosser);
        tileset.Crossers.Should().Equal("Road");
        tileset.CrosserTiles.Keys.Should().Equal("Road");
        tileset.CanChangeHeight.Should().BeTrue();
    }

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

    /// <summary>Checks a single tile's icon is its lower-cased ImageMap2D, or empty, and a small piece's is its first tile's.</summary>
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

    /// <summary>
    /// Checks a block of tiles is pictured by its middle tile, which is what tells one block from another,
    /// and by its first tile with a picture when the middle is a hole or has no picture.
    /// </summary>
    [TestCase("0,0,0,0,1,0,0,0,0", "twa_solid", Description = "the middle tile")]
    [TestCase("1,0,0,0,-1,0,0,0,0", "twa_solid", Description = "a hole in the middle")]
    [TestCase("2,6,0,0,2,0,0,0,0", "trd_straight", Description = "no picture in the middle or on the first tile")]
    [TestCase("2,2,2,2,2,2,2,2,2", "", Description = "no pictures at all")]
    public void Parse_ABlockIsPicturedByItsMiddleTile(string tiles, string expected)
    {
        var text = new System.Text.StringBuilder(AreaEditorTestTileset.BuildSetText());
        text.AppendLine("[GROUP2]");
        text.AppendLine("Name=Ring3x3");
        text.AppendLine("Rows=3");
        text.AppendLine("Columns=3");
        var ids = tiles.Split(',');
        for (var i = 0; i < ids.Length; i++)
            text.AppendLine("Tile" + i + "=" + ids[i]);

        var tileset = AreaEditorTileset.Parse("TST01", text.ToString());

        tileset.Entries.First(e => e.Label == "Ring3x3").Icon.Should().Be(expected);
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

    /// <summary>Checks each terrain's picture is its plain tile, and a road's picture is a straight piece of it.</summary>
    [Test]
    public void Parse_FindsAPictureTileForEachTerrainAndCrosser()
    {
        var tileset = AreaEditorTestTileset.Create();

        tileset.TerrainTiles["Grass"].Should().Be(AreaEditorTestTileset.Grass);
        tileset.TerrainTiles["water"].Should().Be(AreaEditorTestTileset.Water, "terrain names ignore case");
        tileset.CrosserTiles["Road"].Should().Be(AreaEditorTestTileset.RoadStraight,
            "the straight piece shows a road best; the corner has a picture too but scores lower");
    }

    /// <summary>Checks a tile's map picture is its lower-cased ImageMap2D, and empty for a tile without one or outside the set.</summary>
    [Test]
    public void GetTileImage_ReturnsTheLowerCasedMapPicture()
    {
        var tileset = AreaEditorTestTileset.Create();

        tileset.GetTileImage(AreaEditorTestTileset.Grass).Should().Be("tgr_solid");
        tileset.GetTileImage(AreaEditorTestTileset.RoadStraight).Should().Be("trd_straight");
        tileset.GetTileImage(AreaEditorTestTileset.WaterOneCorner).Should().BeEmpty();
        tileset.GetTileImage(-1).Should().BeEmpty();
        tileset.GetTileImage(9999).Should().BeEmpty();
    }
}
