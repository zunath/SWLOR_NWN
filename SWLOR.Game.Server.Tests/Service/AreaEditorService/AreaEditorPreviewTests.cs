using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;
using static SWLOR.Game.Server.Tests.Service.AreaEditorService.AreaEditorTestBinds;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorPreviewTests
{
    private const int Blocks = AreaEditorPreviewLayout.Blocks;

    // Where the stamp has no tile nothing is drawn, and the backdrop shows.
    private static readonly (int, int, int, int) Background = Clear;
    private static readonly AreaEditorTileset Tileset = AreaEditorTestTileset.Create();

    private static AreaEditorTilePicture PictureOf(string image)
    {
        switch (image)
        {
            case "tgr_solid": return AreaEditorTestPictures.Plain(AreaEditorTestPictures.Green);
            case "twa_solid": return AreaEditorTestPictures.Plain(AreaEditorTestPictures.Blue);
            case "trd_straight": return AreaEditorTestPictures.FourColours();
            default: return null;
        }
    }

    // The colour of one block of the whole picture, counted from its north-west corner.
    private static (int, int, int, int) ColorAt(AreaEditorPreviewContent content, int blockColumn, int blockRow)
    {
        var bind = AreaEditorPreviewLayout.BlockBind(blockColumn, blockRow % AreaEditorPreviewLayout.BlockRowsPerRow);
        return Colors(content.Binds, bind)[blockRow / AreaEditorPreviewLayout.BlockRowsPerRow];
    }

    private static IEnumerable<(int, int, int, int)> AllColors(AreaEditorPreviewContent content)
    {
        for (var blockRow = 0; blockRow < Blocks; blockRow++)
        {
            for (var blockColumn = 0; blockColumn < Blocks; blockColumn++)
                yield return ColorAt(content, blockColumn, blockRow);
        }
    }

    /// <summary>Checks an unturned tile fills the preview with the game's own image, drawn once, with nothing over it.</summary>
    [Test]
    public void Build_UnturnedTile_ShowsItsImage()
    {
        var content = AreaEditorPreviewContent.Build(Tileset, new[] { AreaEditorTestTileset.RoadStraight }, 1, 1, 0, PictureOf);

        content.ImageCount.Should().Be(1);
        content.BlockCount.Should().Be(0);
        Texts(content.Binds, AreaEditorPreviewLayout.ImageBind).Should().OnlyContain(image => image == "trd_straight");
        var shown = Flags(content.Binds, AreaEditorPreviewLayout.ImageShownBind);
        shown[0].Should().BeTrue();
        shown.Skip(1).Should().OnlyContain(flag => !flag, "the first row draws the whole image");
        AllColors(content).Distinct().Should().Equal(Clear);
    }

    /// <summary>Checks a turned tile is drawn from its picture's colours, turned the way it will be placed.</summary>
    [Test]
    public void Build_TurnedTile_IsDrawnTurned()
    {
        var content = AreaEditorPreviewContent.Build(Tileset, new[] { AreaEditorTestTileset.RoadStraight }, 1, 1, 1, PictureOf);

        content.ImageCount.Should().Be(0);
        content.BlockCount.Should().Be(Blocks * Blocks);
        Flags(content.Binds, AreaEditorPreviewLayout.ImageShownBind).Should().OnlyContain(flag => !flag);
        // One quarter turn counter-clockwise puts the picture's north-east colour (green) in the north-west corner ...
        ColorAt(content, 0, 0).Should().Be((0, 200, 0, 255));
        // ... its north-west colour (red) in the south-west corner, and its south-east colour (white) in the north-east.
        ColorAt(content, 0, Blocks - 1).Should().Be((200, 0, 0, 255));
        ColorAt(content, Blocks - 1, 0).Should().Be((240, 240, 240, 255));
        ColorAt(content, Blocks - 1, Blocks - 1).Should().Be((0, 0, 200, 255));
    }

    /// <summary>Checks a tile turned to a facing that looks the same is still shown with the game's image.</summary>
    [Test]
    public void Build_TurnedTileThatLooksTheSame_ShowsItsImage()
    {
        var content = AreaEditorPreviewContent.Build(Tileset, new[] { AreaEditorTestTileset.Grass }, 1, 1, 2, PictureOf);

        content.ImageCount.Should().Be(1);
        Texts(content.Binds, AreaEditorPreviewLayout.ImageBind)[0].Should().Be("tgr_solid");
    }

    /// <summary>Checks a group is laid out as it will be stamped: south row at the bottom, holes left empty, never turned.</summary>
    [Test]
    public void Build_Group_LaysOutEachTile()
    {
        var group = AreaEditorTestTileset.Group(Tileset);

        var content = AreaEditorPreviewContent.Build(Tileset, group.TileIds, group.Columns, group.Rows, 1, PictureOf);

        // Grass and water in the south row; one-corner water (no picture) in the north-west; a hole in the north-east.
        var flat = AreaEditorMapColors.GetCellColor(Tileset, new AreaEditorTile(AreaEditorTestTileset.WaterOneCorner, 0, 0));
        content.ImageCount.Should().Be(0);
        content.BlockCount.Should().Be(3 * (Blocks / 2) * (Blocks / 2));
        ColorAt(content, 0, Blocks - 1).Should().Be((0, 200, 0, 255));
        ColorAt(content, Blocks - 1, Blocks - 1).Should().Be((0, 0, 200, 255));
        ColorAt(content, 0, 0).Should().Be((flat.R, flat.G, flat.B, 255));
        ColorAt(content, Blocks - 1, 0).Should().Be(Background);
        // Each tile takes a quarter of the picture.
        ColorAt(content, Blocks / 2 - 1, Blocks / 2).Should().Be((0, 200, 0, 255));
        ColorAt(content, Blocks / 2, Blocks / 2).Should().Be((0, 0, 200, 255));
    }

    /// <summary>Checks a stamp wider than it is tall is centred in the square preview.</summary>
    [Test]
    public void Build_WideStamp_IsCentred()
    {
        var feature = AreaEditorTestTileset.Feature(Tileset);
        feature.Columns.Should().Be(2);
        feature.Rows.Should().Be(1);

        var content = AreaEditorPreviewContent.Build(Tileset, feature.TileIds, feature.Columns, feature.Rows, 0, PictureOf);

        var quarter = Blocks / 4;
        ColorAt(content, 0, quarter - 1).Should().Be(Background);
        ColorAt(content, 0, quarter).Should().NotBe(Background);
        ColorAt(content, Blocks - 1, 3 * quarter - 1).Should().NotBe(Background);
        ColorAt(content, 0, 3 * quarter).Should().Be(Background);
    }

    /// <summary>Checks nothing chosen, or a stamp that does not fit its own size, draws an empty picture.</summary>
    [Test]
    public void Build_NothingToShow_DrawsNothing()
    {
        foreach (var content in new[]
                 {
                     AreaEditorPreviewContent.Empty(),
                     AreaEditorPreviewContent.Build(Tileset, new[] { 0 }, 2, 2, 0, PictureOf),
                     AreaEditorPreviewContent.Build(null, new[] { 0 }, 1, 1, 0, PictureOf),
                     AreaEditorPreviewContent.Build(Tileset, null, 1, 1, 0, PictureOf)
                 })
        {
            content.ImageCount.Should().Be(0);
            content.BlockCount.Should().Be(0);
            Flags(content.Binds, AreaEditorPreviewLayout.ImageShownBind).Should().OnlyContain(flag => !flag);
            AllColors(content).Distinct().Should().Equal(Background);
        }
    }

    /// <summary>
    /// Checks the preview's layout is a list whose rows draw the image and the colour blocks from binds,
    /// and that the content gives every one of those binds a value with one entry per row.
    /// </summary>
    [Test]
    public void Layout_ReadsItsPictureFromBinds()
    {
        var text = AreaEditorPreviewLayout.Build();
        var list = (JObject)JObject.Parse(text)["children"]![0]!["children"]![0]!;

        ((string)list["type"]!).Should().Be("list");
        ((float)list["width"]!).Should().Be(AreaEditorPreviewLayout.Size);
        ((float)list["height"]!).Should().Be(AreaEditorPreviewLayout.Size);
        ((string)list["row_count"]!["bind"]!).Should().Be(AreaEditorPreviewLayout.RowCountBind);
        var rowPixels = AreaEditorPreviewLayout.PictureSize / (float)AreaEditorPreviewLayout.Rows;
        ((float)list["row_height"]!).Should().Be(rowPixels - AreaEditorDrawing.RowGap);
        ((float)list["row_height"]!).Should().BeGreaterThan(0f);

        var element = (JObject)list["row_template"]![0]![0]!;
        list["id"].Should().BeNull("the preview takes no clicks");
        var items = ((JArray)element["draw_list"]!).Cast<JObject>().ToList();
        ((int)items[0]["type"]!).Should().Be(7, "the backdrop is drawn first");
        ((string)items[0]["enabled"]!["bind"]!).Should().Be(AreaEditorPreviewLayout.BackdropShownBind);
        ((float)items[0]["rect"]!["w"]!).Should().Be(AreaEditorPreviewLayout.PictureSize);
        ((int)items[1]["type"]!).Should().Be(5, "the image is drawn over the backdrop, under the blocks");
        items.Skip(2).Should().OnlyContain(item => (int)item["type"]! == 7);
        items.Should().HaveCount(2 + Blocks * AreaEditorPreviewLayout.BlockRowsPerRow);
        (Blocks * Blocks * AreaEditorMapLayout.ShapeVertices).Should().BeLessThanOrEqualTo(
            AreaEditorMapLayout.MaxVertices / 2, "a preview drawn in full leaves the map its room in the client's drawing buffer");
        items.Should().OnlyContain(item => (bool)item["arrayBinds"]!);

        var content = AreaEditorPreviewContent.Empty();
        content.Binds.Keys.Should().BeEquivalentTo(NamesIn(text));
        foreach (var (name, value) in content.Binds)
        {
            if (name != AreaEditorPreviewLayout.RowCountBind)
                JArray.Parse(value).Should().HaveCount(AreaEditorPreviewLayout.Rows, $"{name} is read once per row");
        }

        content.Binds[AreaEditorPreviewLayout.RowCountBind].Should().Be("16");
        var backdrop = Flags(content.Binds, AreaEditorPreviewLayout.BackdropShownBind);
        backdrop[0].Should().BeTrue();
        backdrop.Skip(1).Should().OnlyContain(flag => !flag, "the first row draws the whole backdrop");
    }
}
