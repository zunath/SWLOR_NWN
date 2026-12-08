using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;
using static SWLOR.Game.Server.Tests.Service.AreaEditorService.AreaEditorTestBinds;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorMapContentTests
{
    private static readonly AreaEditorTileset Tileset = AreaEditorTestTileset.Create();

    // Grass looks the same however it is turned; the straight road does not.
    private static AreaEditorTilePicture Picture(string image)
    {
        switch (image)
        {
            case "tgr_solid": return AreaEditorTestPictures.Plain(AreaEditorTestPictures.Green);
            case "twa_solid": return AreaEditorTestPictures.Plain(AreaEditorTestPictures.Blue);
            case "trd_straight": return AreaEditorTestPictures.FourColours();
            default: return null;
        }
    }

    /// <summary>Checks unturned tiles, and turned tiles that look the same turned, are shown with the game's image.</summary>
    [Test]
    public void Build_TilesThatNeedNoTurning_AreShownAsImages()
    {
        var grid = new AreaEditorGrid(2, 1, new[]
        {
            new AreaEditorTile(AreaEditorTestTileset.Grass, 3, 0),
            new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 0, 0)
        });

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 20, 4);

        Texts(content.Binds, AreaEditorMapLayout.ImageBind(0)).Should().Equal("tgr_solid");
        Texts(content.Binds, AreaEditorMapLayout.ImageBind(1)).Should().Equal("trd_straight");
        Flags(content.Binds, AreaEditorMapLayout.ImageShownBind(0)).Should().Equal(true);
        Flags(content.Binds, AreaEditorMapLayout.ImageShownBind(1)).Should().Equal(true);
        content.ImageCount.Should().Be(2);
        content.BlockCount.Should().Be(0);
        for (var block = 0; block < 16; block++)
        {
            // Nothing is drawn under an image: its picture may be partly see-through.
            Colors(content.Binds, AreaEditorMapLayout.BlockBind(0, block)).Should().Equal(Clear);
            Colors(content.Binds, AreaEditorMapLayout.BlockBind(1, block)).Should().Equal(Clear);
        }

        Colors(content.Binds, AreaEditorMapLayout.BackgroundBind(0)).Should().Equal(Clear);
        Colors(content.Binds, AreaEditorMapLayout.BackgroundBind(1)).Should().Equal(Clear);
        Colors(content.Binds, AreaEditorMapLayout.ShadeBind(0)).Should().Equal(Clear);
    }

    /// <summary>
    /// Checks a turned tile whose picture changes is drawn from the turned picture's colours: one of them
    /// as the tile's background, and only the blocks of another colour over it.
    /// </summary>
    [Test]
    public void Build_TurnedTile_IsDrawnAsBlocksOfTheTurnedPicture()
    {
        var grid = new AreaEditorGrid(2, 1, new[]
        {
            new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0),
            new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 0)
        });

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 20, 2);

        Flags(content.Binds, AreaEditorMapLayout.ImageShownBind(0)).Should().Equal(true);
        Flags(content.Binds, AreaEditorMapLayout.ImageShownBind(1)).Should().Equal(false);
        Texts(content.Binds, AreaEditorMapLayout.ImageBind(1)).Should().Equal(string.Empty);
        // One quarter turn counter-clockwise: the picture's north-east (green) is now north-west.
        // Green is the background, so its own block is not drawn again.
        Colors(content.Binds, AreaEditorMapLayout.BackgroundBind(0)).Should().Equal(Clear);
        Colors(content.Binds, AreaEditorMapLayout.BackgroundBind(1)).Should().Equal((0, 200, 0, 255));
        content.BlockCount.Should().Be(3);
        Enumerable.Range(0, 4)
            .Select(block => Colors(content.Binds, AreaEditorMapLayout.BlockBind(1, block)).Single())
            .Should().Equal(Clear, (240, 240, 240, 255), (200, 0, 0, 255), (0, 0, 200, 255));
    }

    /// <summary>
    /// Checks the background of a turned tile is the colour most of it has, so a road over grass costs
    /// only the road's blocks, and blocks that barely differ from the background are not drawn at all.
    /// </summary>
    [Test]
    public void Build_TurnedTile_DrawsOnlyWhatDiffersFromItsBackground()
    {
        // Grass with a road down the second column and one faintly lighter tuft.
        var grass = ((byte)50, (byte)60, (byte)20);
        var road = ((byte)120, (byte)90, (byte)70);
        var tuft = ((byte)56, (byte)66, (byte)24);
        var pixels = Enumerable.Repeat(grass, 64).ToArray();
        for (var row = 0; row < 8; row++)
            pixels[row * 8 + 1] = road;
        pixels[5 * 8 + 6] = tuft;
        var picture = AreaEditorTilePicture.FromRgba(8, 8, AreaEditorTestPictures.Rgba(pixels));
        var grid = new AreaEditorGrid(1, 1, new[] { new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 0) });

        var content = AreaEditorMapContent.Build(grid, Tileset, _ => picture, 64, 8);

        Colors(content.Binds, AreaEditorMapLayout.BackgroundBind(0)).Should().Equal((50, 60, 20, 255));
        content.BlockCount.Should().Be(8, "only the road is drawn over the grass");
        var drawn = Enumerable.Range(0, 64)
            .Where(block => Colors(content.Binds, AreaEditorMapLayout.BlockBind(0, block)).Single() != Clear)
            .ToList();
        // Turned a quarter turn counter-clockwise, the road down the second column runs along the second row from the south.
        drawn.Should().Equal(Enumerable.Range(6 * 8, 8));
        drawn.Select(block => Colors(content.Binds, AreaEditorMapLayout.BlockBind(0, block)).Single())
            .Distinct().Should().Equal((120, 90, 70, 255));
    }

    /// <summary>
    /// Checks a map with more turned tiles than the game client can draw in full gives every tile the same
    /// share of what can be drawn, and each tile spends its share on the blocks that stand out most.
    /// </summary>
    [Test]
    public void Build_ManyTurnedTiles_ShareWhatCanBeDrawn()
    {
        // Per tile: eight blocks that stand out and twenty-four that differ a little from the background.
        var ground = ((byte)50, (byte)60, (byte)20);
        var strong = ((byte)150, (byte)160, (byte)120);
        var faint = ((byte)66, (byte)76, (byte)36);
        var pixels = Enumerable.Repeat(ground, 64).ToArray();
        for (var row = 0; row < 8; row++)
        {
            pixels[row * 8 + 1] = strong;
            pixels[row * 8 + 4] = faint;
            pixels[row * 8 + 5] = faint;
            pixels[row * 8 + 6] = faint;
        }

        var picture = AreaEditorTilePicture.FromRgba(8, 8, AreaEditorTestPictures.Rgba(pixels));
        var one = new AreaEditorGrid(1, 1, new[] { new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 0) });
        var many = AreaEditorGrid.Filled(8, 8, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 0));

        var single = AreaEditorMapContent.Build(one, Tileset, _ => picture, 64, 8);
        var full = AreaEditorMapContent.Build(many, Tileset, _ => picture, 64, 8);

        single.BlockCount.Should().Be(32, "one tile is drawn in full");

        // Sixty-four tiles: what room the lines and backgrounds leave, shared equally.
        var room = (AreaEditorMapLayout.MaxVertices -
                    (AreaEditorMapLayout.GetLineCount(8, 8) + 64) * AreaEditorMapLayout.ShapeVertices) /
                   AreaEditorMapLayout.ShapeVertices;
        var share = room / 64;
        share.Should().BeInRange(9, 31, "the test needs a share that keeps the strong blocks and drops some faint ones");
        full.BlockCount.Should().Be(64 * share);
        full.VertexCount.Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxVertices);

        for (var column = 0; column < 8; column++)
        {
            var drawn = Enumerable.Range(0, 64)
                .SelectMany(block => Colors(full.Binds, AreaEditorMapLayout.BlockBind(column, block)))
                .ToList();
            drawn.Count(color => color == (150, 160, 120, 255)).Should().Be(8 * 8, "every tile of the column keeps all its strong blocks");
            drawn.Count(color => color == (66, 76, 36, 255)).Should().Be(8 * (share - 8));
            Colors(full.Binds, AreaEditorMapLayout.BackgroundBind(column)).Distinct().Should().Equal((50, 60, 20, 255));
        }
    }

    /// <summary>
    /// Checks raised tiles stop being lightened when that would leave the turned tiles less than a fair
    /// share of blocks, and keep their height labels.
    /// </summary>
    [Test]
    public void Build_ManyTurnedAndRaisedTiles_KeepTheirBlocksBeforeTheirLightening()
    {
        // Every block of the picture differs from every other, so each tile wants all of its blocks.
        var pixels = Enumerable.Range(0, 64).Select(index => ((byte)(index * 4), (byte)(255 - index * 4), (byte)(index % 8 * 30))).ToArray();
        var picture = AreaEditorTilePicture.FromRgba(8, 8, AreaEditorTestPictures.Rgba(pixels));
        var few = AreaEditorGrid.Filled(2, 2, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 1));
        var many = AreaEditorGrid.Filled(16, 16, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 1));

        var small = AreaEditorMapContent.Build(few, Tileset, _ => picture, 64, 8);
        var large = AreaEditorMapContent.Build(many, Tileset, _ => picture, 32, 4);

        Colors(small.Binds, AreaEditorMapLayout.ShadeBind(0)).Distinct().Should().Equal((255, 255, 255, 26));
        Colors(large.Binds, AreaEditorMapLayout.ShadeBind(0)).Distinct().Should().Equal(Clear);
        Texts(large.Binds, AreaEditorMapLayout.LabelBind(0)).Distinct().Should().Equal("+1");
        large.VertexCount.Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxVertices);
    }

    /// <summary>Checks every array holds one entry per row of tiles, the area's north row first.</summary>
    [Test]
    public void Build_NorthRowIsTheFirstRow()
    {
        var grid = new AreaEditorGrid(1, 2, new[]
        {
            new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0),
            new AreaEditorTile(AreaEditorTestTileset.Water, 0, 0)
        });

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 16, 2);

        Texts(content.Binds, AreaEditorMapLayout.ImageBind(0)).Should().Equal("twa_solid", "tgr_solid");
        content.Binds[AreaEditorMapLayout.RowCountBind].Should().Be("2");
    }

    /// <summary>Checks a tile with no readable picture is filled with one colour worked out from its terrains.</summary>
    [Test]
    public void Build_TileWithoutAPicture_IsOneColour()
    {
        var tile = new AreaEditorTile(AreaEditorTestTileset.WaterOneCorner, 2, 0);
        var grid = new AreaEditorGrid(1, 1, new[] { tile });

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 24, 4);

        var expected = AreaEditorMapColors.GetCellColor(Tileset, tile);
        content.ImageCount.Should().Be(0);
        content.BlockCount.Should().Be(0);
        Flags(content.Binds, AreaEditorMapLayout.ImageShownBind(0)).Should().Equal(false);
        Colors(content.Binds, AreaEditorMapLayout.BackgroundBind(0)).Should().Equal((expected.R, expected.G, expected.B, 255));
        for (var block = 0; block < 16; block++)
            Colors(content.Binds, AreaEditorMapLayout.BlockBind(0, block)).Should().Equal(Clear);
    }

    /// <summary>Checks a raised tile is lightened and labelled with its level, more strongly the higher it is.</summary>
    [Test]
    public void Build_RaisedTile_IsShadedAndLabelled()
    {
        var grid = new AreaEditorGrid(3, 1, new[]
        {
            new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0),
            new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 1),
            new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 3)
        });

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 32, 4);

        Texts(content.Binds, AreaEditorMapLayout.LabelBind(0)).Should().Equal(string.Empty);
        Texts(content.Binds, AreaEditorMapLayout.LabelBind(1)).Should().Equal("+1");
        Texts(content.Binds, AreaEditorMapLayout.LabelBind(2)).Should().Equal("+3");
        Flags(content.Binds, AreaEditorMapLayout.LabelShownBind(0)).Should().Equal(false);
        Flags(content.Binds, AreaEditorMapLayout.LabelShownBind(2)).Should().Equal(true);
        Colors(content.Binds, AreaEditorMapLayout.ShadeBind(0)).Should().Equal(Clear);
        Colors(content.Binds, AreaEditorMapLayout.ShadeBind(1)).Should().Equal((255, 255, 255, 26));
        Colors(content.Binds, AreaEditorMapLayout.ShadeBind(2)).Should().Equal((255, 255, 255, 78));
    }

    /// <summary>
    /// Checks an area whose tiles hold labels, with more raised tiles than the game client can label, drops
    /// every label and lightens the raised tiles instead, and stays within what the client can draw.
    /// </summary>
    [Test]
    public void Build_MoreRaisedTilesThanLabelsFit_AreLightenedWithoutLabels()
    {
        const int side = 25;
        var cell = AreaEditorMapLayout.GetCellPixels(side, side);
        var blocks = AreaEditorMapLayout.GetBlocks(side, side, cell);
        var raised = AreaEditorGrid.Filled(side, side, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 1));
        var tiles = Enumerable.Range(0, side * side)
            .Select(index => new AreaEditorTile(AreaEditorTestTileset.Grass, 0, index < 40 ? 1 : 0))
            .ToArray();
        var few = new AreaEditorGrid(side, side, tiles);

        var crowded = AreaEditorMapContent.Build(raised, Tileset, Picture, cell, blocks);
        var roomy = AreaEditorMapContent.Build(few, Tileset, Picture, cell, blocks);

        cell.Should().BeGreaterThanOrEqualTo(AreaEditorMapLayout.MinLabelCellPixels, "the test needs tiles that hold labels");
        crowded.VertexCount.Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxVertices);
        roomy.VertexCount.Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxVertices);
        for (var column = 0; column < side; column++)
        {
            Flags(crowded.Binds, AreaEditorMapLayout.LabelShownBind(column)).Distinct().Should().Equal(false);
            Texts(crowded.Binds, AreaEditorMapLayout.LabelBind(column)).Distinct().Should().Equal(string.Empty);
            Colors(crowded.Binds, AreaEditorMapLayout.ShadeBind(column)).Distinct().Should().Equal((255, 255, 255, 26));
        }

        // The first forty tiles are the south rows of the first columns: the last entries of their arrays.
        Flags(roomy.Binds, AreaEditorMapLayout.LabelShownBind(0)).Last().Should().BeTrue("labels that fit are drawn");
        Texts(roomy.Binds, AreaEditorMapLayout.LabelBind(0)).Last().Should().Be("+1");
        Colors(roomy.Binds, AreaEditorMapLayout.ShadeBind(0)).Last().Should().Be((255, 255, 255, 26));
    }

    /// <summary>
    /// Checks an area of turned and raised tiles whose labels do not fit stays within what the client can
    /// draw, and gives the room the labels would have taken to the lightening.
    /// </summary>
    [Test]
    public void Build_TurnedAndRaisedTilesWhoseLabelsDoNotFit_StayWithinTheClientsRoom()
    {
        const int side = 25;
        var cell = AreaEditorMapLayout.GetCellPixels(side, side);
        var blocks = AreaEditorMapLayout.GetBlocks(side, side, cell);
        var every = AreaEditorGrid.Filled(side, side, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 1));
        var tiles = Enumerable.Range(0, side * side)
            .Select(index => new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, index < 300 ? 1 : 0))
            .ToArray();
        var some = new AreaEditorGrid(side, side, tiles);

        var all = AreaEditorMapContent.Build(every, Tileset, Picture, cell, blocks);
        var part = AreaEditorMapContent.Build(some, Tileset, Picture, cell, blocks);

        all.VertexCount.Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxVertices);
        part.VertexCount.Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxVertices);
        for (var column = 0; column < side; column++)
        {
            Flags(all.Binds, AreaEditorMapLayout.LabelShownBind(column)).Distinct().Should().Equal(false);
            Texts(all.Binds, AreaEditorMapLayout.LabelBind(column)).Distinct().Should().Equal(string.Empty);
            Flags(part.Binds, AreaEditorMapLayout.LabelShownBind(column)).Distinct().Should().Equal(false);
            Texts(part.Binds, AreaEditorMapLayout.LabelBind(column)).Distinct().Should().Equal(string.Empty);
        }

        // Three hundred labels do not fit over 625 backgrounds, but their lightening does.
        Colors(part.Binds, AreaEditorMapLayout.ShadeBind(0)).Last().Should().Be((255, 255, 255, 26));
    }

    /// <summary>Checks tiles too small to hold a label are shaded only.</summary>
    [Test]
    public void Build_SmallTiles_AreShadedWithoutALabel()
    {
        var grid = new AreaEditorGrid(1, 1, new[] { new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 9) });

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 16, 2);

        content.Binds.Should().NotContainKey(AreaEditorMapLayout.LabelBind(0));
        content.Binds.Should().NotContainKey(AreaEditorMapLayout.LabelShownBind(0));
        Colors(content.Binds, AreaEditorMapLayout.ShadeBind(0)).Should().Equal((255, 255, 255, 104));
    }

    /// <summary>
    /// Checks the layout and the content agree for every kind of size: each bind the layout reads has a value,
    /// no value goes unread, and every array has one entry per row of tiles.
    /// </summary>
    [TestCase(8, 8)]
    [TestCase(16, 16)]
    [TestCase(32, 32)]
    [TestCase(5, 3)]
    [TestCase(1, 1)]
    public void Build_GivesEveryBindOfTheLayoutAValue(int width, int height)
    {
        var grid = AreaEditorGrid.Filled(width, height, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 2));
        var cell = AreaEditorMapLayout.GetCellPixels(width, height);

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, cell, AreaEditorMapLayout.GetBlocks(width, height, cell));

        var layout = AreaEditorMapLayout.Build("canvas", width, height, cell);
        content.Binds.Keys.Should().BeEquivalentTo(NamesIn(layout));
        foreach (var (name, value) in content.Binds)
        {
            if (name != AreaEditorMapLayout.RowCountBind)
                JArray.Parse(value).Should().HaveCount(height, $"{name} is read once per row");
        }
    }

    /// <summary>
    /// Checks the largest area with every tile turned and raised, which no detail fits, draws the least it
    /// can: one colour a tile, no blocks over it and no lightening, and stays a size that is quick to send.
    /// </summary>
    [Test]
    public void Build_LargestAreaOfTurnedTiles_DrawsOneColourATile()
    {
        const int side = AreaEditorLimits.MaxDimension;
        var grid = AreaEditorGrid.Filled(side, side, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 2));
        var cell = AreaEditorMapLayout.GetCellPixels(side, side);

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, cell, AreaEditorMapLayout.GetBlocks(side, side, cell));

        content.BlockCount.Should().Be(0);
        content.VertexCount.Should().Be(
            (side * side + AreaEditorMapLayout.GetLineCount(side, side)) * AreaEditorMapLayout.ShapeVertices);
        for (var column = 0; column < side; column++)
            Colors(content.Binds, AreaEditorMapLayout.ShadeBind(column)).Distinct().Should().Equal(Clear);
        content.Binds.Values.Sum(value => value.Length).Should().BeLessThan(250_000);
    }

    /// <summary>Checks the last row of tiles, and only that row, is marked to draw the lines between the columns.</summary>
    [Test]
    public void Build_MarksTheLastRow()
    {
        var grid = AreaEditorGrid.Filled(2, 3, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0));

        var content = AreaEditorMapContent.Build(grid, Tileset, Picture, 32, 4);

        Flags(content.Binds, AreaEditorMapLayout.LastRowBind).Should().Equal(false, false, true);
    }

    /// <summary>Checks a change to one tile changes only the arrays of that tile's column.</summary>
    [Test]
    public void Build_OneTileChanged_ChangesOnlyItsColumn()
    {
        var before = AreaEditorGrid.Filled(4, 4, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0));
        var after = AreaEditorGrid.Filled(4, 4, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0));
        after.Set(2, 1, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 0));

        var first = AreaEditorMapContent.Build(before, Tileset, Picture, 32, 4);
        var second = AreaEditorMapContent.Build(after, Tileset, Picture, 32, 4);

        var changed = second.Binds.Where(pair => first.Binds[pair.Key] != pair.Value).Select(pair => pair.Key).ToList();
        changed.Should().NotBeEmpty();
        changed.Should().OnlyContain(name =>
            name.StartsWith("AreaMapB2_") || name == AreaEditorMapLayout.BackgroundBind(2) ||
            name == AreaEditorMapLayout.ImageBind(2) || name == AreaEditorMapLayout.ImageShownBind(2));
    }
}
