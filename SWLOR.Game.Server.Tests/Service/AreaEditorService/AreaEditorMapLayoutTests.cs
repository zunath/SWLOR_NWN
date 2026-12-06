using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorMapLayoutTests
{
    /// <summary>Checks squares are as large as fits the map, within the smallest and largest size.</summary>
    [TestCase(32, 32, 16)]
    [TestCase(16, 32, 16)]
    [TestCase(4, 4, 28)]
    [TestCase(1, 1, 28)]
    [TestCase(64, 8, 8)]
    public void GetCellPixels_FitsTheLargerSide(int width, int height, int expected)
    {
        AreaEditorMapLayout.GetCellPixels(width, height).Should().Be(expected);
    }

    /// <summary>Checks a click on a square lands in that tile, with the south row at the bottom of the map.</summary>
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
        // The centre of the square: pixel rows count down from the top, tile rows up from the south.
        var mouseX = col * cell + cell / 2f;
        var mouseY = (height - 1 - row) * cell + cell / 2f;

        var (x, y) = AreaEditorMapLayout.ToAreaPosition(mouseX, mouseY, height, cell);

        AreaEditorTileMath.CellAt(x, y, width, height).Should().Be((col, row));
    }

    /// <summary>Checks the layout is one drawing element in a row, with one coloured square per tile.</summary>
    [Test]
    public void Build_DrawsOneBoundSquarePerTile()
    {
        const int width = 3;
        const int height = 2;
        const int cell = 10;

        var layout = JObject.Parse(AreaEditorMapLayout.Build("canvas", width, height, cell));

        ((string)layout["type"]!).Should().Be("col");
        var row = (JObject)layout["children"]![0]!;
        ((string)row["type"]!).Should().Be("row", "a drawing element directly under a column draws nothing");
        var canvas = (JObject)row["children"]![0]!;
        ((string)canvas["id"]!).Should().Be("canvas");
        ((float)canvas["width"]!).Should().Be(30f);
        ((float)canvas["height"]!).Should().Be(20f);

        var squares = (JArray)canvas["draw_list"]!;
        squares.Should().HaveCount(6);
        var binds = squares.Select(square => (string)square["color"]!["bind"]!).ToList();
        binds.Should().Equal(Enumerable.Range(0, 6).Select(AreaEditorMapLayout.GetCellBindName));
        binds.Should().OnlyHaveUniqueItems();

        // Tile 0 is the south-west corner: bottom-left of the drawing.
        var first = squares[0]["points"]!.Select(point => (float)point).ToList();
        first.Should().HaveCount(8);
        first.Where((_, index) => index % 2 == 0).Should().OnlyContain(x => x >= 0f && x <= cell);
        first.Where((_, index) => index % 2 == 1).Should().OnlyContain(y => y >= cell && y <= 2 * cell);
        ((bool)squares[0]["fill"]!).Should().BeTrue();
    }

    /// <summary>Checks the largest area still builds, and stays a manageable size to send.</summary>
    [Test]
    public void Build_HandlesTheLargestArea()
    {
        var text = AreaEditorMapLayout.Build("canvas", AreaEditorLimits.MaxDimension, AreaEditorLimits.MaxDimension,
            AreaEditorMapLayout.GetCellPixels(AreaEditorLimits.MaxDimension, AreaEditorLimits.MaxDimension));

        ((JArray)JObject.Parse(text)["children"]![0]!["children"]![0]!["draw_list"]!).Should().HaveCount(1024);
        text.Length.Should().BeLessThan(250_000);
    }
}
