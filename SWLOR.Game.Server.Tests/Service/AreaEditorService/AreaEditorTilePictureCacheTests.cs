using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorTilePictureCacheTests
{
    // A 1x1 top-down 24 bit TGA of one red pixel.
    private static readonly byte[] RedImage =
    {
        0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 24, 0x20,
        0, 0, 200
    };

    /// <summary>Checks an image is read and decoded once, then kept.</summary>
    [Test]
    public void Get_ReadsAnImageOnce()
    {
        var reads = 0;
        var cache = new AreaEditorTilePictureCache(_ =>
        {
            reads++;
            return RedImage;
        });

        var first = cache.Get("tile");
        var second = cache.Get("TILE");

        first.Should().NotBeNull();
        first.GetBlock(0, 1, 0, 0).Should().Be(((byte)200, (byte)0, (byte)0));
        second.Should().BeSameAs(first, "resource references ignore case");
        reads.Should().Be(1);
    }

    /// <summary>Checks a missing image is remembered as missing and not read again.</summary>
    [Test]
    public void Get_RemembersAMissingImage()
    {
        var reads = 0;
        var cache = new AreaEditorTilePictureCache(_ =>
        {
            reads++;
            return null;
        });

        cache.Get("gone").Should().BeNull();
        cache.Get("gone").Should().BeNull();
        reads.Should().Be(1);
    }

    /// <summary>Checks an image the game's files do not hold comes from the second source.</summary>
    [Test]
    public void Get_UnreadableImage_ComesFromTheOtherSource()
    {
        var packed = AreaEditorTestPictures.Plain(AreaEditorTestPictures.Blue);
        var asked = new List<string>();
        var cache = new AreaEditorTilePictureCache(_ => Array.Empty<byte>(), name =>
        {
            asked.Add(name);
            return name == "stock" ? packed : null;
        });

        cache.Get("stock").Should().BeSameAs(packed);
        cache.Get("stock").Should().BeSameAs(packed);
        cache.Get("nowhere").Should().BeNull();
        asked.Should().Equal("stock", "nowhere");
    }

    /// <summary>Checks the second source is not asked for an image the game's files hold.</summary>
    [Test]
    public void Get_ReadableImage_DoesNotAskTheOtherSource()
    {
        var asked = 0;
        var cache = new AreaEditorTilePictureCache(_ => RedImage, _ =>
        {
            asked++;
            return null;
        });

        cache.Get("tile").Should().NotBeNull();
        asked.Should().Be(0);
    }

    /// <summary>Checks a failing read gives no picture instead of an error.</summary>
    [Test]
    public void Get_FailingRead_ReturnsNull()
    {
        var cache = new AreaEditorTilePictureCache(_ => throw new InvalidOperationException("read failed"));

        cache.Get("tile").Should().BeNull();
        cache.Get(" ").Should().BeNull();
        cache.Get(null).Should().BeNull();
    }
}
