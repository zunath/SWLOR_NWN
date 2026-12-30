using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorCompressionTests
{
    /// <summary>Checks text comes back unchanged, accented letters included, and that area JSON shrinks.</summary>
    [Test]
    public void Compress_RoundTripsAndShrinks()
    {
        var text = string.Concat(Enumerable.Repeat("{\"Tile_ID\":{\"type\":\"int\",\"value\":12},\"name\":\"Café\"}", 500));

        var packed = AreaEditorCompression.Compress(text);

        packed.Length.Should().BeLessThan(text.Length / 10);
        AreaEditorCompression.Decompress(packed).Should().Be(text);
    }

    /// <summary>Checks empty input stays empty in both directions.</summary>
    [Test]
    public void EmptyInput_GivesEmptyOutput()
    {
        AreaEditorCompression.Compress(string.Empty).Should().BeEmpty();
        AreaEditorCompression.Compress(null).Should().BeEmpty();
        AreaEditorCompression.Decompress(string.Empty).Should().BeEmpty();
        AreaEditorCompression.Decompress(null).Should().BeEmpty();
    }

    /// <summary>Checks damaged stored data gives an empty string instead of an exception.</summary>
    [TestCase("not base64 at all!")]
    [TestCase("aGVsbG8gd29ybGQ=")]
    public void Decompress_DamagedInputGivesEmpty(string packed)
    {
        AreaEditorCompression.Decompress(packed).Should().BeEmpty();
    }
}
