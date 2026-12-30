using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTileLookTests
{
    private static readonly AreaEditorTileset Tileset = AreaEditorTestTileset.Create();

    /// <summary>Checks an unturned tile shows the game's own image, without needing to read it.</summary>
    [Test]
    public void For_UnturnedTile_ShowsItsImage()
    {
        var look = AreaEditorTileLook.For(Tileset, new AreaEditorTile(AreaEditorTestTileset.Grass, 0, 0), _ => null);

        look.Kind.Should().Be(AreaEditorTileLookKind.Image);
        look.Image.Should().Be("tgr_solid");
    }

    /// <summary>Checks a turned tile whose picture looks the same turned still shows the game's own image.</summary>
    [Test]
    public void For_TurnedTileThatLooksTheSame_ShowsItsImage()
    {
        var look = AreaEditorTileLook.For(
            Tileset,
            new AreaEditorTile(AreaEditorTestTileset.Grass, 3, 0),
            _ => AreaEditorTestPictures.Plain(AreaEditorTestPictures.Green));

        look.Kind.Should().Be(AreaEditorTileLookKind.Image);
        look.Image.Should().Be("tgr_solid");
    }

    /// <summary>Checks a turned tile whose picture changes when turned is drawn from the picture's colours.</summary>
    [Test]
    public void For_TurnedTileThatLooksDifferent_IsDrawnFromItsColours()
    {
        var picture = AreaEditorTestPictures.FourColours();
        string asked = null;

        var look = AreaEditorTileLook.For(Tileset, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 2), name =>
        {
            asked = name;
            return picture;
        });

        asked.Should().Be("trd_straight");
        look.Kind.Should().Be(AreaEditorTileLookKind.Mosaic);
        look.Picture.Should().BeSameAs(picture);
        look.Orientation.Should().Be(1);
    }

    /// <summary>Checks a half turn of a picture that survives a half turn (a straight road) shows the image.</summary>
    [Test]
    public void For_HalfTurnOfASymmetricPicture_ShowsItsImage()
    {
        var picture = AreaEditorTestPictures.Quadrants(
            AreaEditorTestPictures.Red, AreaEditorTestPictures.Blue, AreaEditorTestPictures.Blue, AreaEditorTestPictures.Red);

        AreaEditorTileLook.For(Tileset, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 2, 0), _ => picture)
            .Kind.Should().Be(AreaEditorTileLookKind.Image);
        AreaEditorTileLook.For(Tileset, new AreaEditorTile(AreaEditorTestTileset.RoadStraight, 1, 0), _ => picture)
            .Kind.Should().Be(AreaEditorTileLookKind.Mosaic);
    }

    /// <summary>
    /// Checks a turned tile is drawn from its colours whenever the turn moves its roads, even when its
    /// picture looks the same turned: a faint road over grass must not be shown running the wrong way.
    /// </summary>
    [TestCase(AreaEditorTestTileset.RoadStraight, 1, AreaEditorTileLookKind.Mosaic)]
    [TestCase(AreaEditorTestTileset.RoadStraight, 2, AreaEditorTileLookKind.Image)]
    [TestCase(AreaEditorTestTileset.RoadStraight, 3, AreaEditorTileLookKind.Mosaic)]
    [TestCase(AreaEditorTestTileset.RoadCorner, 1, AreaEditorTileLookKind.Mosaic)]
    [TestCase(AreaEditorTestTileset.RoadCorner, 2, AreaEditorTileLookKind.Mosaic)]
    [TestCase(AreaEditorTestTileset.Grass, 1, AreaEditorTileLookKind.Image)]
    public void For_TurnedTileWhosePictureCannotTell_GoesByWhatTheTileIsMadeOf(
        int tileId, int orientation, AreaEditorTileLookKind expected)
    {
        var look = AreaEditorTileLook.For(
            Tileset,
            new AreaEditorTile(tileId, orientation, 0),
            _ => AreaEditorTestPictures.Plain(AreaEditorTestPictures.Green));

        look.Kind.Should().Be(expected);
    }

    /// <summary>
    /// Checks a turn that moves a tile's terrains or its raised corners is drawn from its colours, and
    /// a turn that leaves them where they were shows the image.
    /// </summary>
    [TestCase(0, 2, AreaEditorTileLookKind.Mosaic, Description = "water on the north side moves south")]
    [TestCase(1, 2, AreaEditorTileLookKind.Mosaic, Description = "raised north corners move south")]
    [TestCase(2, 2, AreaEditorTileLookKind.Image, Description = "opposite corners swap places")]
    [TestCase(2, 1, AreaEditorTileLookKind.Mosaic, Description = "opposite corners move to the other diagonal")]
    public void For_TurnThatMovesTerrainOrHeight_IsDrawnFromItsColours(int extraTile, int orientation, AreaEditorTileLookKind expected)
    {
        var text = new System.Text.StringBuilder(AreaEditorTestTileset.BuildSetText());
        var first = AreaEditorTestTileset.TileCountWithCliffs;
        text.AppendLine("[TILE" + first + "]");
        text.Append(AreaEditorTestTileset.Tile("x_half", "Water", "Water", "Grass", "Grass", icon: "TX_Half"));
        text.AppendLine("[TILE" + (first + 1) + "]");
        text.Append(AreaEditorTestTileset.Tile("x_cliff", "Grass", "Grass", "Grass", "Grass", tlh: 1, trh: 1, icon: "TX_Cliff"));
        text.AppendLine("[TILE" + (first + 2) + "]");
        text.Append(AreaEditorTestTileset.Tile("x_diag", "Water", "Grass", "Grass", "Water", icon: "TX_Diag"));
        var tileset = AreaEditorTileset.Parse("TST01", text.ToString());

        var look = AreaEditorTileLook.For(
            tileset,
            new AreaEditorTile(first + extraTile, orientation, 0),
            _ => AreaEditorTestPictures.Plain(AreaEditorTestPictures.Green));

        look.Kind.Should().Be(expected);
    }

    /// <summary>Checks a turned tile whose image cannot be read falls back to one colour worked out from its terrains.</summary>
    [Test]
    public void For_TurnedTileWithUnreadableImage_IsOneColour()
    {
        var tile = new AreaEditorTile(AreaEditorTestTileset.Water, 1, 3);

        var look = AreaEditorTileLook.For(Tileset, tile, _ => null);

        look.Kind.Should().Be(AreaEditorTileLookKind.Flat);
        look.Color.Should().Be(AreaEditorMapColors.GetCellColor(Tileset, new AreaEditorTile(AreaEditorTestTileset.Water, 1, 0)),
            "height is drawn over the tile, not mixed into its colour");
    }

    /// <summary>Checks a tile with no map image is one colour, turned or not.</summary>
    [Test]
    public void For_TileWithoutAnImage_IsOneColour()
    {
        var asked = false;

        var look = AreaEditorTileLook.For(Tileset, new AreaEditorTile(AreaEditorTestTileset.WaterOneCorner, 0, 0), _ =>
        {
            asked = true;
            return AreaEditorTestPictures.FourColours();
        });

        look.Kind.Should().Be(AreaEditorTileLookKind.Flat);
        asked.Should().BeFalse();
    }

    /// <summary>Checks a tile id the tileset does not have is drawn as one colour instead of failing.</summary>
    [Test]
    public void For_UnknownTile_IsOneColour()
    {
        AreaEditorTileLook.For(Tileset, new AreaEditorTile(9999, 2, 0), _ => null).Kind.Should().Be(AreaEditorTileLookKind.Flat);
        AreaEditorTileLook.For(null, new AreaEditorTile(0, 0, 0), null).Kind.Should().Be(AreaEditorTileLookKind.Flat);
    }
}
