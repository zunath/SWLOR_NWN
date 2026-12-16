using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorImageDecoderTests
{
    private static readonly byte[] Red = { 200, 0, 0, 255 };
    private static readonly byte[] Green = { 0, 200, 0, 255 };
    private static readonly byte[] Blue = { 0, 0, 200, 255 };
    private static readonly byte[] White = { 240, 240, 240, 255 };

    /// <summary>Checks a plain TGA, whose rows start at the bottom, comes out with its top row first.</summary>
    [Test]
    public void TryDecode_Tga_BottomUpRowsAreTurnedTopDown()
    {
        // Stored bottom row first: blue, white; then the top row: red, green. Pixels are stored blue-green-red.
        var data = Tga(2, 2, 2, 24, 0, new byte[]
        {
            200, 0, 0, 240, 240, 240,
            0, 0, 200, 0, 200, 0
        });

        AreaEditorImageDecoder.TryDecode(data, out var width, out var height, out var rgba).Should().BeTrue();

        width.Should().Be(2);
        height.Should().Be(2);
        rgba.Should().Equal(Join(Red, Green, Blue, White));
    }

    /// <summary>Checks a TGA that says its rows start at the top is left in that order.</summary>
    [Test]
    public void TryDecode_Tga_TopDownFlagIsHonoured()
    {
        var data = Tga(2, 2, 2, 24, 0x20, new byte[]
        {
            0, 0, 200, 0, 200, 0,
            200, 0, 0, 240, 240, 240
        });

        AreaEditorImageDecoder.TryDecode(data, out _, out _, out var rgba).Should().BeTrue();

        rgba.Should().Equal(Join(Red, Green, Blue, White));
    }

    /// <summary>Checks a run-length packed TGA, the kind the base game's map pictures use, is unpacked.</summary>
    [Test]
    public void TryDecode_Tga_RunLengthPacketsAreUnpacked()
    {
        // Top-down. A run of three red pixels, then one literal green pixel.
        var data = Tga(2, 2, 10, 24, 0x20, new byte[]
        {
            0x82, 0, 0, 200,
            0x00, 0, 200, 0
        });

        AreaEditorImageDecoder.TryDecode(data, out _, out _, out var rgba).Should().BeTrue();

        rgba.Should().Equal(Join(Red, Red, Red, Green));
    }

    /// <summary>Checks a 32 bit TGA keeps its colours; its alpha is not used.</summary>
    [Test]
    public void TryDecode_Tga_ThirtyTwoBitColours()
    {
        var data = Tga(1, 1, 2, 32, 0x28, new byte[] { 200, 0, 0, 17 });

        AreaEditorImageDecoder.TryDecode(data, out _, out _, out var rgba).Should().BeTrue();

        rgba.Take(3).Should().Equal((byte)0, (byte)0, (byte)200);
    }

    /// <summary>Checks a grey TGA becomes grey pixels.</summary>
    [Test]
    public void TryDecode_Tga_GreyImage()
    {
        var data = Tga(2, 1, 3, 8, 0x20, new byte[] { 10, 250 });

        AreaEditorImageDecoder.TryDecode(data, out _, out _, out var rgba).Should().BeTrue();

        rgba.Take(3).Should().Equal((byte)10, (byte)10, (byte)10);
        rgba.Skip(4).Take(3).Should().Equal((byte)250, (byte)250, (byte)250);
    }

    /// <summary>Checks a standard DDS with packed blocks is read, with its rows turned the way the game shows them.</summary>
    [Test]
    public void TryDecode_StandardDds_ReadsPackedBlocks()
    {
        // One 4x4 block: colour 0 pure red, colour 1 pure blue (5:6:5), the first stored row red and the rest blue.
        var data = new byte[128 + 8];
        data[0] = (byte)'D'; data[1] = (byte)'D'; data[2] = (byte)'S'; data[3] = (byte)' ';
        WriteInt32(data, 12, 4);
        WriteInt32(data, 16, 4);
        WriteInt32(data, 80, 0x4);
        WriteInt32(data, 84, 0x31545844);
        data[128] = 0x00; data[129] = 0xF8;
        data[130] = 0x1F; data[131] = 0x00;
        data[132] = 0x00;
        data[133] = 0x55; data[134] = 0x55; data[135] = 0x55;

        AreaEditorImageDecoder.TryDecode(data, out var width, out var height, out var rgba).Should().BeTrue();

        width.Should().Be(4);
        height.Should().Be(4);
        // The image's rows are stored bottom first: the stored first row is the bottom row of the picture.
        rgba.Take(3).Should().Equal((byte)0, (byte)0, (byte)255);
        rgba.Skip(12 * 4).Take(3).Should().Equal((byte)255, (byte)0, (byte)0);
    }

    /// <summary>Checks the game's own DDS variant, which has no file marker, is recognised and read.</summary>
    [Test]
    public void TryDecode_BioWareDds_IsRecognised()
    {
        var data = new byte[20 + 8];
        WriteInt32(data, 0, 4);
        WriteInt32(data, 4, 4);
        WriteInt32(data, 8, 3);
        data[20] = 0x00; data[21] = 0xF8;
        data[22] = 0x00; data[23] = 0xF8;

        AreaEditorImageDecoder.TryDecode(data, out var width, out var height, out var rgba).Should().BeTrue();

        width.Should().Be(4);
        height.Should().Be(4);
        rgba.Take(3).Should().Equal((byte)255, (byte)0, (byte)0);
    }

    /// <summary>Checks data that is no image, or is cut short, is refused without an error.</summary>
    [Test]
    public void TryDecode_UnusableData_ReturnsFalse()
    {
        AreaEditorImageDecoder.TryDecode(null, out _, out _, out _).Should().BeFalse();
        AreaEditorImageDecoder.TryDecode(Array.Empty<byte>(), out _, out _, out _).Should().BeFalse();
        AreaEditorImageDecoder.TryDecode(new byte[40], out _, out _, out _).Should().BeFalse();

        // A header that promises 2x2 pixels, with one pixel of data.
        var cut = Tga(2, 2, 2, 24, 0, new byte[] { 1, 2, 3 });
        AreaEditorImageDecoder.TryDecode(cut, out _, out _, out var rgba).Should().BeFalse();
        rgba.Should().BeNull();
    }

    private static byte[] Tga(int width, int height, byte type, byte bits, byte descriptor, byte[] pixels)
    {
        var data = new byte[18 + pixels.Length];
        data[2] = type;
        data[12] = (byte)width;
        data[14] = (byte)height;
        data[16] = bits;
        data[17] = descriptor;
        Buffer.BlockCopy(pixels, 0, data, 18, pixels.Length);
        return data;
    }

    private static void WriteInt32(byte[] data, int offset, int value)
    {
        BitConverter.GetBytes(value).CopyTo(data, offset);
    }

    private static byte[] Join(params byte[][] pixels)
    {
        return pixels.SelectMany(pixel => pixel).ToArray();
    }
}
