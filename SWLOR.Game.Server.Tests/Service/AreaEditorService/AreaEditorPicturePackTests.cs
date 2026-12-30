using System.IO.Compression;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorPicturePackTests
{
    private const string StockResource = "SWLOR.Game.Server.Service.AreaEditorService.StockTilePictures.bin";

    /// <summary>Checks a pack gives back each picture by name, whatever the case of the name.</summary>
    [Test]
    public void TryRead_ReturnsEachPictureByName()
    {
        var data = Pack(2, ("alpha", Fill(2, 200, 0, 0)), ("beta", Fill(2, 0, 0, 200)));

        AreaEditorPicturePack.TryRead(new MemoryStream(data), out var pack).Should().BeTrue();

        pack.Count.Should().Be(2);
        pack.Get("alpha").GetBlock(0, 1, 0, 0).Should().Be(((byte)200, (byte)0, (byte)0));
        pack.Get("BETA").GetBlock(0, 1, 0, 0).Should().Be(((byte)0, (byte)0, (byte)200));
        pack.Get("gamma").Should().BeNull();
        pack.Get(null).Should().BeNull();
    }

    /// <summary>Checks data that is not a pack, a newer version, or a cut file gives an empty pack and no error.</summary>
    [Test]
    public void TryRead_UnusableData_GivesAnEmptyPack()
    {
        var good = Pack(2, ("alpha", Fill(2, 1, 2, 3)));

        var wrongMarker = (byte[])good.Clone();
        wrongMarker[0] = (byte)'X';
        var newerVersion = (byte[])good.Clone();
        newerVersion[4] = 2;
        var cut = good.Take(good.Length - 6).ToArray();
        var wrongCount = (byte[])good.Clone();
        wrongCount[6] = 3;

        foreach (var data in new[] { wrongMarker, newerVersion, cut, wrongCount, new byte[5], Array.Empty<byte>() })
        {
            AreaEditorPicturePack.TryRead(new MemoryStream(data), out var pack).Should().BeFalse();
            pack.Count.Should().Be(0);
            pack.Get("alpha").Should().BeNull();
        }

        AreaEditorPicturePack.TryRead(null, out var none).Should().BeFalse();
        none.Count.Should().Be(0);
    }

    /// <summary>
    /// Checks the pack built into the server reads, and holds base game pictures the server cannot read itself.
    /// </summary>
    [Test]
    public void TheBuiltInPack_HoldsBaseGamePictures()
    {
        using var stream = typeof(AreaEditor).Assembly.GetManifestResourceStream(StockResource);
        stream.Should().NotBeNull("tools/AreaEditorStockTilePictures.py writes the pack into the server project");

        AreaEditorPicturePack.TryRead(stream, out var pack).Should().BeTrue();

        pack.Count.Should().BeGreaterThan(3000);
        // A tile of the base game's Illithid Interior, whose image the server's own game files lack.
        pack.Get("miib01_a01").Should().NotBeNull();
    }

    private static byte[] Fill(int side, byte red, byte green, byte blue)
    {
        var pixels = new byte[side * side * 3];
        for (var index = 0; index < pixels.Length; index += 3)
        {
            pixels[index] = red;
            pixels[index + 1] = green;
            pixels[index + 2] = blue;
        }

        return pixels;
    }

    private static byte[] Pack(int side, params (string Name, byte[] Pixels)[] pictures)
    {
        var body = new MemoryStream();
        foreach (var (name, _) in pictures)
        {
            body.WriteByte((byte)name.Length);
            body.Write(Encoding.ASCII.GetBytes(name));
        }

        foreach (var (_, pixels) in pictures)
            body.Write(pixels);

        var file = new MemoryStream();
        file.Write(Encoding.ASCII.GetBytes("SWTP"));
        file.WriteByte(1);
        file.WriteByte((byte)side);
        file.Write(BitConverter.GetBytes(pictures.Length));
        file.Write(BitConverter.GetBytes((int)body.Length));
        using (var packed = new ZLibStream(file, CompressionLevel.Optimal, true))
            packed.Write(body.ToArray());

        return file.ToArray();
    }
}
