using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorMapLayoutTests
{
    /// <summary>Checks tiles are as large as fits the map, within the smallest and largest size, in whole colour blocks.</summary>
    [TestCase(32, 32, 16)]
    [TestCase(16, 32, 16)]
    [TestCase(24, 24, 20)]
    [TestCase(12, 12, 40)]
    [TestCase(8, 8, 64)]
    [TestCase(4, 4, 64)]
    [TestCase(1, 1, 64)]
    [TestCase(64, 8, 8)]
    public void GetCellPixels_FitsTheLargerSide(int width, int height, int expected)
    {
        AreaEditorMapLayout.GetCellPixels(width, height).Should().Be(expected);
    }

    /// <summary>Checks tiles are drawn smaller when the window has less room across than the map usually takes.</summary>
    [TestCase(16, 16, 444, 24)]
    [TestCase(16, 16, 512, 32)]
    [TestCase(16, 16, 2000, 32)]
    [TestCase(8, 32, 200, 16)]
    [TestCase(32, 32, 444, 12)]
    [TestCase(32, 32, 100, 8)]
    [TestCase(16, 16, 0, 8)]
    public void GetCellPixels_WithLessRoomAcross_DrawsSmallerTiles(int width, int height, int room, int expected)
    {
        var cell = AreaEditorMapLayout.GetCellPixels(width, height, room);

        cell.Should().Be(expected);
        (cell % AreaEditorMapLayout.GetBlocks(width, height, cell)).Should().Be(0);
    }

    /// <summary>Checks the window is as large as the drawn map and its borders, and never narrower than its status line needs.</summary>
    [Test]
    public void GetWindowSize_FitsTheMapAndKeepsAMinimumWidth()
    {
        AreaEditorMapLayout.GetWindowSize(16, 16, 32).Should().Be((
            16 * 32 + AreaEditorMapLayout.WindowPaddingWidth, 16 * 32 + AreaEditorMapLayout.WindowPaddingHeight));
        AreaEditorMapLayout.GetWindowSize(4, 8, 16).Should().Be((
            AreaEditorMapLayout.MinimumWindowWidth, 8 * 16 + AreaEditorMapLayout.WindowPaddingHeight));
    }

    /// <summary>
    /// Checks the map window opens beside the editor on a screen too narrow for both at full size: the
    /// client would push it back over the editor's right edge, so it starts where the editor ends and
    /// draws its tiles small enough to fit the room left.
    /// </summary>
    [Test]
    public void PlaceWindow_ScreenTooNarrowForBoth_StandsBesideTheEditorWithSmallerTiles()
    {
        var (x, cell) = AreaEditorMapLayout.PlaceWindow(16, 16, 780f, 40f, (0f, 0f, 760f, 700f), 1280f, 1f);

        x.Should().BeGreaterThanOrEqualTo(760f);
        cell.Should().Be(24);
        var (windowWidth, _) = AreaEditorMapLayout.GetWindowSize(16, 16, cell);
        (x + windowWidth).Should().BeLessThanOrEqualTo(1280f);
    }

    /// <summary>Checks a screen wide enough for both leaves the map window where it opens, at full size.</summary>
    [Test]
    public void PlaceWindow_RoomForBoth_LeavesTheWindowAlone()
    {
        AreaEditorMapLayout.PlaceWindow(16, 16, 780f, 40f, (0f, 0f, 760f, 700f), 1920f, 1f).Should().Be((780f, 32));
    }

    /// <summary>Checks a map window the DM has put clear of the editor stays there, at full size.</summary>
    [Test]
    public void PlaceWindow_AlreadyClearOfTheEditor_LeavesTheWindowAlone()
    {
        AreaEditorMapLayout.PlaceWindow(16, 16, 20f, 720f, (0f, 0f, 760f, 700f), 2560f, 1f).Should().Be((20f, 32));
        AreaEditorMapLayout.PlaceWindow(16, 16, 700f, 40f, null, 1280f, 1f).Should().Be((700f, 32));
        AreaEditorMapLayout.PlaceWindow(16, 16, 700f, 40f, (0f, 0f, 760f, 700f), 0f, 1f).Should().Be((700f, 32));
    }

    /// <summary>Checks the map goes to the left of an editor that stands at the right of the screen.</summary>
    [Test]
    public void PlaceWindow_EditorAtTheRight_StandsToItsLeft()
    {
        var (x, cell) = AreaEditorMapLayout.PlaceWindow(16, 16, 780f, 40f, (1100f, 0f, 760f, 700f), 1920f, 1f);

        cell.Should().Be(32);
        var (windowWidth, _) = AreaEditorMapLayout.GetWindowSize(16, 16, cell);
        (x + windowWidth).Should().BeLessThanOrEqualTo(1100f);
        x.Should().BeGreaterThanOrEqualTo(0f);
    }

    /// <summary>
    /// Checks a larger interface scale is allowed for: windows are that much larger on the screen, so
    /// the room beside the editor is counted in scaled pixels.
    /// </summary>
    [Test]
    public void PlaceWindow_LargerInterfaceScale_CountsScaledPixels()
    {
        var (x, cell) = AreaEditorMapLayout.PlaceWindow(16, 16, 780f, 40f, (0f, 0f, 760f, 700f), 1920f, 1.5f);

        x.Should().BeGreaterThanOrEqualTo(760f * 1.5f);
        var (windowWidth, _) = AreaEditorMapLayout.GetWindowSize(16, 16, cell);
        (x + windowWidth * 1.5f).Should().BeLessThanOrEqualTo(1920f);
        cell.Should().BeLessThan(32);
    }

    /// <summary>Checks a screen with no room on either side of the editor leaves the map where it is.</summary>
    [Test]
    public void PlaceWindow_NoRoomOnEitherSide_LeavesTheWindowAlone()
    {
        AreaEditorMapLayout.PlaceWindow(16, 16, 780f, 40f, (0f, 0f, 760f, 700f), 1024f, 1f).Should().Be((780f, 32));
    }

    /// <summary>Checks a turned tile is drawn finer on a small area and coarser on a large one.</summary>
    [TestCase(8, 8, 64, 8)]
    [TestCase(4, 4, 64, 8)]
    [TestCase(12, 12, 40, 4)]
    [TestCase(16, 16, 32, 4)]
    [TestCase(24, 24, 20, 2)]
    [TestCase(32, 32, 16, 2)]
    [TestCase(8, 8, 8, 2)]
    [TestCase(8, 8, 4, 1)]
    public void GetBlocks_KeepsTheWholeMapWithinTheBlockLimit(int width, int height, int cell, int expected)
    {
        var blocks = AreaEditorMapLayout.GetBlocks(width, height, cell);

        blocks.Should().Be(expected);
        (width * height * blocks * blocks).Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxBlocks);
    }

    /// <summary>Checks every area size the editor allows draws a map that fits and splits its tiles evenly.</summary>
    [Test]
    public void GetCellPixels_EveryAllowedSize_FitsAndDividesIntoBlocks()
    {
        for (var width = AreaEditorLimits.MinDimension; width <= AreaEditorLimits.MaxDimension; width++)
        {
            for (var height = AreaEditorLimits.MinDimension; height <= AreaEditorLimits.MaxDimension; height++)
            {
                var cell = AreaEditorMapLayout.GetCellPixels(width, height);
                var blocks = AreaEditorMapLayout.GetBlocks(width, height, cell);

                (Math.Max(width, height) * cell).Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxMapPixels);
                (cell % blocks).Should().Be(0, $"{width} x {height} draws {blocks} blocks in {cell} pixels");
                (width * height * blocks * blocks).Should().BeLessThanOrEqualTo(AreaEditorMapLayout.MaxBlocks);
            }
        }
    }

    /// <summary>Checks a click on the map lands in the tile under it, the top row being the north row.</summary>
    [TestCase(0, 0)]
    [TestCase(3, 0)]
    [TestCase(0, 2)]
    [TestCase(3, 2)]
    [TestCase(2, 1)]
    public void ToAreaPosition_MapsAClickToItsTile(int col, int row)
    {
        const int width = 4;
        const int height = 3;
        const int cell = 20;
        // The centre of the tile: the map counts down from the north, tile rows up from the south.
        var mouseX = AreaEditorDrawing.ListInset + col * cell + cell / 2f;
        var mouseY = AreaEditorDrawing.ListInset + (height - 1 - row) * cell + cell / 2f;

        var (x, y) = AreaEditorMapLayout.ToAreaPosition(mouseX, mouseY, width, height, cell);

        AreaEditorTileMath.CellAt(x, y, width, height).Should().Be((col, row));
    }

    /// <summary>Checks a click near the top of a tile is in its north half, and near the bottom in its south half.</summary>
    [Test]
    public void ToAreaPosition_KeepsThePlaceWithinTheTile()
    {
        const int width = 4;
        const int height = 3;
        const int cell = 20;
        var inset = AreaEditorDrawing.ListInset;

        var (_, north) = AreaEditorMapLayout.ToAreaPosition(inset + 5f, inset + 2f, width, height, cell);
        var (_, south) = AreaEditorMapLayout.ToAreaPosition(inset + 5f, inset + 18f, width, height, cell);

        north.Should().BeApproximately(2.9f * AreaEditorTileMath.TileSize, 0.01f);
        south.Should().BeApproximately(2.1f * AreaEditorTileMath.TileSize, 0.01f);
    }

    /// <summary>
    /// Checks a click where two rows of tiles meet lands on one of them: the list leaves a gap between
    /// its rows that no row takes clicks in, so the place is read from the list.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    public void ToAreaPosition_AClickBetweenTwoRows_LandsOnATile(int boundary)
    {
        const int width = 4;
        const int height = 3;
        const int cell = 20;
        var inset = AreaEditorDrawing.ListInset;

        var (x, above) = AreaEditorMapLayout.ToAreaPosition(inset + 30f, inset + boundary * cell - 2f, width, height, cell);
        var (_, below) = AreaEditorMapLayout.ToAreaPosition(inset + 30f, inset + boundary * cell + 2f, width, height, cell);

        AreaEditorTileMath.CellAt(x, above, width, height).Should().Be((1, height - boundary));
        AreaEditorTileMath.CellAt(x, below, width, height).Should().Be((1, height - boundary - 1));
    }

    /// <summary>Checks a click on the list's edge, outside every tile, counts as a click on the nearest tile.</summary>
    [Test]
    public void ToAreaPosition_AClickOnTheEdge_StaysInTheArea()
    {
        const int width = 4;
        const int height = 3;
        const int cell = 20;
        var areaWidth = width * AreaEditorTileMath.TileSize;
        var areaHeight = height * AreaEditorTileMath.TileSize;

        var (west, north) = AreaEditorMapLayout.ToAreaPosition(0f, 0f, width, height, cell);
        var (east, south) = AreaEditorMapLayout.ToAreaPosition(500f, 500f, width, height, cell);

        west.Should().Be(0f);
        north.Should().Be(areaHeight);
        east.Should().Be(areaWidth);
        south.Should().Be(0f);
    }

    /// <summary>
    /// Checks the map is a list with one row per row of tiles, whose row template draws one row of tiles:
    /// per tile its colour blocks, its image over them, its height shade and its height label, each read
    /// per row from a bind, with the tile grid over everything.
    /// </summary>
    [Test]
    public void Build_DrawsOneRowOfTilesPerListRow()
    {
        const int width = 3;
        const int height = 2;
        const int cell = 32;
        var blocks = AreaEditorMapLayout.GetBlocks(width, height, cell);

        var layout = JObject.Parse(AreaEditorMapLayout.Build("canvas", width, height, cell));

        ((string)layout["type"]!).Should().Be("col");
        var row = (JObject)layout["children"]![0]!;
        ((string)row["type"]!).Should().Be("row");
        var list = (JObject)row["children"]![0]!;
        ((string)list["type"]!).Should().Be("list");
        ((string)list["id"]!).Should().Be("canvas", "clicks are taken by the list, which covers the gaps between its rows");
        ((float)list["width"]!).Should().Be(width * cell + 2 * AreaEditorDrawing.ListInset);
        ((float)list["height"]!).Should().Be(height * cell + 2 * AreaEditorDrawing.ListInset);
        ((string)list["row_count"]!["bind"]!).Should().Be(AreaEditorMapLayout.RowCountBind);
        ((float)list["row_height"]!).Should().Be(cell - AreaEditorDrawing.RowGap);
        ((bool)list["border"]!).Should().BeFalse();
        ((int)list["scrollbars"]!).Should().Be(0);

        var template = (JArray)list["row_template"]!;
        template.Should().HaveCount(1);
        ((float)template[0]![1]!).Should().Be(width * cell);
        var element = (JObject)template[0]![0]!;
        element["id"].Should().BeNull("a row takes no clicks of its own, or a click would be taken twice");
        ((bool)element["draw_list_scissor"]!).Should().BeFalse("a row draws over the gap under it");

        var items = ((JArray)element["draw_list"]!).Cast<JObject>().ToList();
        var perTile = blocks * blocks + 5;
        var lines = items.Skip(width * perTile).ToList();
        lines.Should().OnlyContain(item => (int)item["type"]! == 6);
        lines.Should().HaveCount(AreaEditorMapLayout.GetLineCount(width, height) - height + 1,
            "one row draws its top edge, and the last row the bottom edge and a line at each side of every column");

        // Every row draws its own top edge; the rest is drawn once, by the last row, up over the whole map.
        lines[0]["arrayBinds"].Should().BeNull();
        ((bool)lines[0]["enabled"]!).Should().BeTrue();
        lines.Skip(1).Should().OnlyContain(item => (string)item["enabled"]!["bind"]! == AreaEditorMapLayout.LastRowBind);
        lines.Skip(1).Should().OnlyContain(item => (bool)item["arrayBinds"]!);
        ((float)lines[1]["a"]!["y"]!).Should().Be(cell);
        ((float)lines[1]["b"]!["y"]!).Should().Be(cell);
        ((float)lines[2]["a"]!["y"]!).Should().Be(-(height - 1) * cell);
        ((float)lines[2]["b"]!["y"]!).Should().Be(cell);
        ((float)lines[lines.Count - 1]["a"]!["x"]!).Should().Be(width * cell);

        for (var column = 0; column < width; column++)
        {
            var tile = items.Skip(column * perTile).Take(perTile).ToList();
            tile.Should().OnlyContain(item => (bool)item["arrayBinds"]!);

            // The background comes first, under the blocks, and covers the tile.
            ((int)tile[0]["type"]!).Should().Be(7);
            ((string)tile[0]["color"]!["bind"]!).Should().Be(AreaEditorMapLayout.BackgroundBind(column));
            ((float)tile[0]["rect"]!["x"]!).Should().Be(column * cell);
            ((float)tile[0]["rect"]!["w"]!).Should().Be(cell);
            ((float)tile[0]["rect"]!["h"]!).Should().Be(cell);
            tile = tile.Skip(1).ToList();
            for (var block = 0; block < blocks * blocks; block++)
            {
                ((int)tile[block]["type"]!).Should().Be(7, "colour blocks are filled rectangles");
                ((string)tile[block]["color"]!["bind"]!).Should().Be(AreaEditorMapLayout.BlockBind(column, block));
            }

            // The first block is the tile's north-west corner; the last its south-east.
            var blockPixels = cell / (float)blocks;
            ((float)tile[0]["rect"]!["x"]!).Should().Be(column * cell);
            ((float)tile[0]["rect"]!["y"]!).Should().Be(0f);
            ((float)tile[blocks * blocks - 1]["rect"]!["x"]!).Should().Be(column * cell + cell - blockPixels);
            ((float)tile[blocks * blocks - 1]["rect"]!["y"]!).Should().Be(cell - blockPixels);

            var image = tile[blocks * blocks];
            ((int)image["type"]!).Should().Be(5, "pictures are images, drawn over the colour blocks");
            ((string)image["image"]!["bind"]!).Should().Be(AreaEditorMapLayout.ImageBind(column));
            ((string)image["enabled"]!["bind"]!).Should().Be(AreaEditorMapLayout.ImageShownBind(column));
            ((int)image["image_aspect"]!).Should().Be(5, "an image is stretched over its tile whatever its own size");
            ((float)image["rect"]!["w"]!).Should().Be(cell);
            ((float)image["rect"]!["h"]!).Should().Be(cell);

            var shade = tile[blocks * blocks + 1];
            ((int)shade["type"]!).Should().Be(7);
            ((string)shade["color"]!["bind"]!).Should().Be(AreaEditorMapLayout.ShadeBind(column));

            var patch = tile[blocks * blocks + 2];
            ((string)patch["enabled"]!["bind"]!).Should().Be(AreaEditorMapLayout.LabelShownBind(column));

            var label = tile[blocks * blocks + 3];
            ((int)label["type"]!).Should().Be(4, "height labels are text");
            ((string)label["text"]!["bind"]!).Should().Be(AreaEditorMapLayout.LabelBind(column));
        }
    }

    /// <summary>Checks tiles too small to hold a label have no label items.</summary>
    [Test]
    public void Build_SmallTiles_HaveNoLabels()
    {
        var text = AreaEditorMapLayout.Build("canvas", 32, 32, 16);

        text.Should().NotContain(AreaEditorMapLayout.LabelBind(0));
        text.Should().NotContain(AreaEditorMapLayout.LabelShownBind(0));
    }

    /// <summary>Checks the layout stays small for every size: it holds one row of tiles, however many rows there are.</summary>
    [TestCase(32, 32)]
    [TestCase(16, 16)]
    [TestCase(8, 8)]
    [TestCase(32, 1)]
    public void Build_StaysSmallForEverySize(int width, int height)
    {
        var cell = AreaEditorMapLayout.GetCellPixels(width, height);
        var blocks = AreaEditorMapLayout.GetBlocks(width, height, cell);

        var text = AreaEditorMapLayout.Build("canvas", width, height, cell);

        var items = (JArray)JObject.Parse(text)["children"]![0]!["children"]![0]!["row_template"]![0]![0]!["draw_list"]!;
        items.Count.Should().BeLessThanOrEqualTo(width * (blocks * blocks + 5) + width + 3);
        text.Length.Should().BeLessThan(120_000);
    }
}
