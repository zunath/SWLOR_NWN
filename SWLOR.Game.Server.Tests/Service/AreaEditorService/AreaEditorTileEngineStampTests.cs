using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTileEngineStampTests
{
    private static AreaEditorPaletteEntry SingleTile(AreaEditorTileset tileset, int tileId)
    {
        return tileset.Entries.First(e => e.Kind == AreaEditorPaletteKind.Tile && e.TileIds[0] == tileId);
    }

    /// <summary>Checks a single tile takes the orientation (modulo four) and keeps the cell's height.</summary>
    [Test]
    public void PlaceEntry_SingleTile_AppliesOrientationAndKeepsHeight()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Set(2, 2, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 3));

        var result = AreaEditorTileEngine.PlaceEntry(tileset, grid, 2, 2, SingleTile(tileset, AreaEditorTestTileset.RoadCorner), 6);

        result.Accepted.Should().BeTrue();
        result.Changes.Should().ContainSingle()
            .Which.Should().Be(new AreaEditorTileChange(
                2, 2,
                new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 3),
                new AreaEditorTile(AreaEditorTestTileset.RoadCorner, 2, 3)));
        grid.Get(2, 2).TileId.Should().Be(AreaEditorTestTileset.Grass, "the grid is not mutated");
    }

    /// <summary>Checks a negative orientation wraps.</summary>
    [Test]
    public void PlaceEntry_SingleTile_NegativeOrientationWraps()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var result = AreaEditorTileEngine.PlaceEntry(tileset, grid, 0, 0, SingleTile(tileset, AreaEditorTestTileset.Water), -1);

        result.Changes.Single().After.Orientation.Should().Be(3);
    }

    /// <summary>Checks a 2 by 1 feature stamps west to east from its anchor and omits cells that do not differ.</summary>
    [Test]
    public void PlaceEntry_Feature_StampsRowMajorFromTheAnchor()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);

        var result = AreaEditorTileEngine.PlaceEntry(tileset, grid, 1, 1, AreaEditorTestTileset.Feature(tileset), 0);

        result.Accepted.Should().BeTrue();
        result.Changes.Should().ContainSingle();
        result.Changes[0].Col.Should().Be(2);
        result.Changes[0].Row.Should().Be(1);
        result.Changes[0].After.TileId.Should().Be(AreaEditorTestTileset.Water);
    }

    /// <summary>Checks a 2 by 2 group stamps rows north from the anchor, ignores orientation and leaves holes alone.</summary>
    [Test]
    public void PlaceEntry_Group_StampsRowsNorthLeavesHolesAndIgnoresOrientation()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var hole = new AreaEditorTile(AreaEditorTestTileset.RoadCross, 1, 2);
        grid.Set(2, 2, hole);

        var result = AreaEditorTileEngine.PlaceEntry(tileset, grid, 1, 1, AreaEditorTestTileset.Group(tileset), 3);

        result.Accepted.Should().BeTrue();
        var after = result.Changes.ToDictionary(c => (c.Col, c.Row), c => c.After);
        after[(2, 1)].Should().Be(new AreaEditorTile(AreaEditorTestTileset.Water, 0, 0));
        after[(1, 2)].Should().Be(new AreaEditorTile(AreaEditorTestTileset.WaterOneCorner, 0, 0));
        after.Should().NotContainKey((1, 1), "slot 0 is the grass tile that is already there");
        after.Should().NotContainKey((2, 2), "slot 3 is a hole");
        result.Changes.Should().HaveCount(2);
    }

    /// <summary>Checks a stamp that does not fit inside the grid is refused whole.</summary>
    [Test]
    public void PlaceEntry_OutOfBounds_RefusesTheWholeStamp()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var group = AreaEditorTestTileset.Group(tileset);
        var feature = AreaEditorTestTileset.Feature(tileset);

        AreaEditorTileEngine.PlaceEntry(tileset, grid, 4, 1, feature, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(tileset, grid, 4, 4, group, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(tileset, grid, 1, 4, group, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(tileset, grid, -1, 0, feature, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(tileset, grid, 0, 0, SingleTile(tileset, 1), 0).Accepted.Should().BeTrue();

        var refused = AreaEditorTileEngine.PlaceEntry(tileset, grid, 4, 4, group, 0);
        refused.Message.Should().NotBeEmpty();
        refused.Changes.Should().BeEmpty();
    }

    /// <summary>Checks null entries, unusable tilesets and unknown tile ids are refused without throwing.</summary>
    [Test]
    public void PlaceEntry_InvalidInput_IsRefused()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var bad = new AreaEditorPaletteEntry { Label = "bad", Kind = AreaEditorPaletteKind.Tile, Columns = 1, Rows = 1, TileIds = new[] { 999 }, Icon = "" };

        AreaEditorTileEngine.PlaceEntry(tileset, grid, 0, 0, null, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(tileset, grid, 0, 0, bad, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(null, grid, 0, 0, bad, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(AreaEditorTileset.Parse("x", "junk"), grid, 0, 0, bad, 0).Accepted.Should().BeFalse();
        AreaEditorTileEngine.PlaceEntry(tileset, null, 0, 0, bad, 0).Accepted.Should().BeFalse();
    }

    /// <summary>Checks rotate turns one quarter counter-clockwise, wraps, keeps height and refuses outside the grid.</summary>
    [Test]
    public void Rotate_TurnsAQuarterAndWraps()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Set(1, 1, new AreaEditorTile(AreaEditorTestTileset.RoadCorner, 3, 2));

        var result = AreaEditorTileEngine.Rotate(tileset, grid, 1, 1);

        result.Accepted.Should().BeTrue();
        result.Changes.Single().After.Should().Be(new AreaEditorTile(AreaEditorTestTileset.RoadCorner, 0, 2));

        grid.Set(1, 1, new AreaEditorTile(AreaEditorTestTileset.RoadCorner, 0, 2));
        AreaEditorTileEngine.Rotate(tileset, grid, 1, 1).Changes.Single().After.Orientation.Should().Be(1);

        AreaEditorTileEngine.Rotate(tileset, grid, 5, 5).Accepted.Should().BeFalse();
        AreaEditorTileEngine.Rotate(tileset, grid, -1, 0).Accepted.Should().BeFalse();
    }

    /// <summary>Checks erase resets a cell to the default tile at height 0 and reports nothing for a cell that is already default.</summary>
    [Test]
    public void Erase_ResetsToTheDefaultTile()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Set(1, 1, new AreaEditorTile(AreaEditorTestTileset.Water, 2, 2));

        var result = AreaEditorTileEngine.Erase(tileset, grid, 1, 1);

        result.Accepted.Should().BeTrue();
        result.Changes.Single().After.Should().Be(tileset.DefaultTile.Value);
        result.Changes.Single().Before.Should().Be(new AreaEditorTile(AreaEditorTestTileset.Water, 2, 2));

        var again = AreaEditorTileEngine.Erase(tileset, grid, 3, 3);
        again.Accepted.Should().BeTrue();
        again.Changes.Should().BeEmpty();

        AreaEditorTileEngine.Erase(tileset, grid, 9, 9).Accepted.Should().BeFalse();
    }

    /// <summary>Checks fill rewrites every cell to the solid tile at height 0 and refuses unknown terrain.</summary>
    [Test]
    public void Fill_ReplacesEveryCell()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset, 3, 2);
        grid.Set(0, 0, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 2));

        var result = AreaEditorTileEngine.Fill(tileset, grid, "Water");

        result.Accepted.Should().BeTrue();
        result.Changes.Should().HaveCount(6);
        result.Changes.Should().OnlyContain(c => c.After.Equals(new AreaEditorTile(AreaEditorTestTileset.Water, 0, 0)));
        result.Changes.Single(c => c.Col == 0 && c.Row == 0).Before.TileId.Should().Be(AreaEditorTestTileset.RoadStraight);

        grid.Apply(result.Changes);
        AreaEditorTileEngine.Fill(tileset, grid, "Water").Changes.Should().BeEmpty();

        var unknown = AreaEditorTileEngine.Fill(tileset, grid, "Lava");
        unknown.Accepted.Should().BeFalse();
        unknown.Message.Should().NotBeEmpty();
    }

    /// <summary>Checks copy normalises the corner order, clamps to the grid and reads row-major from the south.</summary>
    [Test]
    public void Copy_NormalisesAndClampsTheRectangle()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Set(1, 1, new AreaEditorTile(2, 0, 0));
        grid.Set(2, 1, new AreaEditorTile(3, 0, 0));
        grid.Set(1, 2, new AreaEditorTile(4, 0, 0));
        grid.Set(2, 2, new AreaEditorTile(5, 1, 1));

        var clipboard = AreaEditorClipboard.Copy(tileset, grid, 2, 2, 1, 1);

        clipboard.Width.Should().Be(2);
        clipboard.Height.Should().Be(2);
        clipboard.TilesetResRef.Should().Be("tst01");
        clipboard.Tiles.Select(t => t.TileId).Should().Equal(2, 3, 4, 5);
        clipboard.Tiles[3].Should().Be(new AreaEditorTile(5, 1, 1));

        var clamped = AreaEditorClipboard.Copy(tileset, grid, -3, -3, 1, 0);
        clamped.Width.Should().Be(2);
        clamped.Height.Should().Be(1);

        var huge = AreaEditorClipboard.Copy(tileset, grid, 3, 3, 50, 50);
        huge.Width.Should().Be(2);
        huge.Height.Should().Be(2);
    }

    /// <summary>Checks paste lands the clipboard with its south-west cell at the target, tile heights and all.</summary>
    [Test]
    public void Paste_StampsTheClipboard()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        grid.Set(0, 0, new AreaEditorTile(AreaEditorTestTileset.Water, 1, 1));
        grid.Set(1, 1, new AreaEditorTile(AreaEditorTestTileset.RoadCorner, 2, 0));
        var clipboard = AreaEditorClipboard.Copy(tileset, grid, 0, 0, 1, 1);

        var result = AreaEditorTileEngine.Paste(tileset, grid, clipboard, 3, 2);

        result.Accepted.Should().BeTrue();
        result.Changes.Should().HaveCount(2);
        result.Changes.Single(c => c.Col == 3 && c.Row == 2).After.Should().Be(new AreaEditorTile(AreaEditorTestTileset.Water, 1, 1));
        result.Changes.Single(c => c.Col == 4 && c.Row == 3).After.Should().Be(new AreaEditorTile(AreaEditorTestTileset.RoadCorner, 2, 0));
    }

    /// <summary>Checks paste clips cells that fall outside and refuses when nothing lands.</summary>
    [Test]
    public void Paste_ClipsAtTheBorderAndRefusesWhenNothingLands()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var water = new AreaEditorTile(AreaEditorTestTileset.Water, 0, 0);
        var clipboard = new AreaEditorClipboard { Width = 3, Height = 3, Tiles = Enumerable.Repeat(water, 9).ToArray(), TilesetResRef = "tst01" };

        var clipped = AreaEditorTileEngine.Paste(tileset, grid, clipboard, 3, 3);
        clipped.Accepted.Should().BeTrue();
        clipped.Changes.Select(c => (c.Col, c.Row)).Should().BeEquivalentTo(new[] { (3, 3), (4, 3), (3, 4), (4, 4) });

        var west = AreaEditorTileEngine.Paste(tileset, grid, clipboard, -2, -2);
        west.Accepted.Should().BeTrue();
        west.Changes.Select(c => (c.Col, c.Row)).Should().BeEquivalentTo(new[] { (0, 0) });

        var outside = AreaEditorTileEngine.Paste(tileset, grid, clipboard, 9, 9);
        outside.Accepted.Should().BeFalse();
        outside.Message.Should().NotBeEmpty();

        AreaEditorTileEngine.Paste(tileset, grid, null, 0, 0).Accepted.Should().BeFalse();
    }

    /// <summary>Checks paste refuses a tile id the tileset does not have.</summary>
    [Test]
    public void Paste_UnknownTileId_IsRefused()
    {
        var tileset = AreaEditorTestTileset.Create();
        var grid = AreaEditorTestTileset.GrassGrid(tileset);
        var clipboard = new AreaEditorClipboard
        {
            Width = 1, Height = 1, Tiles = new[] { new AreaEditorTile(500, 0, 0) }, TilesetResRef = "other"
        };

        AreaEditorTileEngine.Paste(tileset, grid, clipboard, 0, 0).Accepted.Should().BeFalse();
    }
}
