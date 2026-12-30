using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTilePictureTests
{
    /// <summary>Checks an unturned picture keeps each quadrant where the image has it, north at the top.</summary>
    [Test]
    public void GetBlock_Unturned_ReturnsTheImageQuadrants()
    {
        var picture = AreaEditorTestPictures.FourColours();

        picture.GetBlock(0, 2, 0, 0).Should().Be(AreaEditorTestPictures.Red);
        picture.GetBlock(0, 2, 1, 0).Should().Be(AreaEditorTestPictures.Green);
        picture.GetBlock(0, 2, 0, 1).Should().Be(AreaEditorTestPictures.Blue);
        picture.GetBlock(0, 2, 1, 1).Should().Be(AreaEditorTestPictures.White);
    }

    /// <summary>Checks one quarter turn is counter-clockwise, as the game turns tiles: the north-east goes to the north-west.</summary>
    [Test]
    public void GetBlock_OneQuarterTurn_MovesNorthEastToNorthWest()
    {
        var picture = AreaEditorTestPictures.FourColours();

        picture.GetBlock(1, 2, 0, 0).Should().Be(AreaEditorTestPictures.Green);
        picture.GetBlock(1, 2, 1, 0).Should().Be(AreaEditorTestPictures.White);
        picture.GetBlock(1, 2, 0, 1).Should().Be(AreaEditorTestPictures.Red);
        picture.GetBlock(1, 2, 1, 1).Should().Be(AreaEditorTestPictures.Blue);
    }

    /// <summary>Checks two and three quarter turns carry on the same way round.</summary>
    [Test]
    public void GetBlock_FurtherTurns_KeepTurningCounterClockwise()
    {
        var picture = AreaEditorTestPictures.FourColours();

        picture.GetBlock(2, 2, 0, 0).Should().Be(AreaEditorTestPictures.White);
        picture.GetBlock(2, 2, 1, 1).Should().Be(AreaEditorTestPictures.Red);
        picture.GetBlock(3, 2, 0, 0).Should().Be(AreaEditorTestPictures.Blue);
        picture.GetBlock(3, 2, 1, 0).Should().Be(AreaEditorTestPictures.Red);
        picture.GetBlock(4, 2, 0, 0).Should().Be(AreaEditorTestPictures.Red, "four quarter turns are a full turn");
    }

    /// <summary>Checks one block for the whole picture is the average of its colours.</summary>
    [Test]
    public void GetBlock_OneBlock_AveragesThePicture()
    {
        var picture = AreaEditorTestPictures.Quadrants((200, 0, 0), (0, 0, 0), (0, 0, 0), (0, 100, 0));

        picture.GetBlock(0, 1, 0, 0).Should().Be(((byte)50, (byte)25, (byte)0));
    }

    /// <summary>Checks a block count that does not divide the picture, or a block outside it, is refused.</summary>
    [Test]
    public void GetBlock_RefusesBlocksThatDoNotFit()
    {
        var picture = AreaEditorTestPictures.FourColours();

        FluentActions.Invoking(() => picture.GetBlock(0, 3, 0, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => picture.GetBlock(0, 2, 2, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => picture.GetBlock(0, 2, 0, -1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks a picture of one colour looks the same at every turn, so the game's image can be shown for it.</summary>
    [Test]
    public void LooksSameTurned_PlainPicture_IsTrueAtEveryTurn()
    {
        var picture = AreaEditorTestPictures.Plain(AreaEditorTestPictures.Green);

        for (var orientation = 0; orientation < 4; orientation++)
            picture.LooksSameTurned(orientation).Should().BeTrue();
    }

    /// <summary>Checks a picture that changes when turned says so, and that no turn at all always looks the same.</summary>
    [Test]
    public void LooksSameTurned_UnevenPicture_IsFalseWhenTurned()
    {
        var picture = AreaEditorTestPictures.FourColours();

        picture.LooksSameTurned(0).Should().BeTrue();
        picture.LooksSameTurned(1).Should().BeFalse();
        picture.LooksSameTurned(2).Should().BeFalse();
        picture.LooksSameTurned(3).Should().BeFalse();
    }

    /// <summary>Checks a picture that only survives a half turn (a straight road) is told apart from one that survives none.</summary>
    [Test]
    public void LooksSameTurned_HalfTurnSymmetry_IsTrueOnlyForTheHalfTurn()
    {
        // Diagonally opposite quadrants share a colour: a half turn maps the picture onto itself, a quarter turn does not.
        var picture = AreaEditorTestPictures.Quadrants(
            AreaEditorTestPictures.Red, AreaEditorTestPictures.Blue, AreaEditorTestPictures.Blue, AreaEditorTestPictures.Red);

        picture.LooksSameTurned(2).Should().BeTrue();
        picture.LooksSameTurned(1).Should().BeFalse();
        picture.LooksSameTurned(3).Should().BeFalse();
    }

    /// <summary>Checks small differences (image noise) still count as looking the same.</summary>
    [Test]
    public void LooksSameTurned_ToleratesSmallDifferences()
    {
        var picture = AreaEditorTestPictures.Quadrants((100, 100, 100), (104, 100, 98), (99, 103, 100), (100, 97, 102));

        picture.LooksSameTurned(1).Should().BeTrue();
    }

    /// <summary>Checks packed RGB read from an offset gives the same picture as RGBA.</summary>
    [Test]
    public void FromRgb_ReadsThreeBytesPerPixelFromAnOffset()
    {
        var rgb = new byte[]
        {
            9, 9, 9, 9, 9,
            200, 0, 0, 0, 200, 0,
            0, 0, 200, 240, 240, 240
        };

        var picture = AreaEditorTilePicture.FromRgb(2, 2, rgb, 5);

        picture.GetBlock(0, 2, 0, 0).Should().Be(AreaEditorTestPictures.Red);
        picture.GetBlock(0, 2, 1, 0).Should().Be(AreaEditorTestPictures.Green);
        picture.GetBlock(0, 2, 0, 1).Should().Be(AreaEditorTestPictures.Blue);
        picture.GetBlock(0, 2, 1, 1).Should().Be(AreaEditorTestPictures.White);
    }

    /// <summary>Checks an image larger than the kept grid is averaged down, not sampled.</summary>
    [Test]
    public void FromRgba_LargerImage_IsAveraged()
    {
        const int side = AreaEditorTilePicture.Size * 2;
        var rgba = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                // A checkerboard of black and white pixels averages to mid grey.
                var value = (byte)((x + y) % 2 == 0 ? 0 : 200);
                var offset = (y * side + x) * 4;
                rgba[offset] = value;
                rgba[offset + 1] = value;
                rgba[offset + 2] = value;
            }
        }

        var picture = AreaEditorTilePicture.FromRgba(side, side, rgba);

        picture.GetBlock(0, AreaEditorTilePicture.Size, 3, 5).Should().Be(((byte)100, (byte)100, (byte)100));
    }

    /// <summary>Checks an image with no size or too few bytes gives no picture.</summary>
    [Test]
    public void FromPixels_UnusableImage_ReturnsNull()
    {
        AreaEditorTilePicture.FromRgba(0, 4, new byte[64]).Should().BeNull();
        AreaEditorTilePicture.FromRgba(4, 4, new byte[63]).Should().BeNull();
        AreaEditorTilePicture.FromRgba(4, 4, null).Should().BeNull();
        AreaEditorTilePicture.FromRgb(2, 2, new byte[12], 1).Should().BeNull();
        AreaEditorTilePicture.FromRgb(2, 2, new byte[12], -1).Should().BeNull();
    }
}
