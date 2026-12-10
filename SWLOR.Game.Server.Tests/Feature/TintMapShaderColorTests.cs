using System;
using System.Globalization;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.Tests.Feature;

public class TintMapShaderColorTests
{
    // The client formats material parameters with "%f %f %f %f" and parses the text back
    // with sscanf before the upload (CNWCAnimBase::SetMaterialShaderParamList, Parse).
    private static float ClientTextRoundTrip(float value) =>
        float.Parse(((double)value).ToString("F6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    // The shaders' inverse. Whole numbers up to 2^24 are exact floats, so this is exact.
    private static int Decode(float value) => (int)(value - 1f);

    [Test]
    public void EveryRgbValueSurvivesTheClientParameterText()
    {
        // Exhaustive byte coverage, including every blue byte next to 0 and 255.
        for (var packed = 0; packed <= 0xFFFFFF; packed++)
        {
            var color = new TintMapColor((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
            var value = TintMapShaderColor.Encode(color);
            var received = ClientTextRoundTrip(value);
            if (value < 1f || received != value || Decode(received) != packed)
                Assert.Fail($"RGB {packed:X6} became {Decode(received):X6} through {value:R} -> {received:R}.");
        }
    }

    [TestCase(21, 11, 1)]
    [TestCase(0, 4, 0)]
    [TestCase(255, 255, 255)]
    [TestCase(0, 0, 0)]
    public void ReportedAndBoundaryColorsKeepTheirBytes(int red, int green, int blue)
    {
        var value = ClientTextRoundTrip(TintMapShaderColor.Encode(new TintMapColor((byte)red, (byte)green, (byte)blue)));
        Assert.That(Decode(value), Is.EqualTo((red << 16) | (green << 8) | blue));
    }

    [Test]
    public void NativePaletteCoordinatesCannotBeMistakenForCustomRgb()
    {
        foreach (var layer in Enum.GetValues<TintMapLayerType>())
        for (var color = 0; color < TintMapMaterialRegistry.PaletteColorCount; color++)
            Assert.That(ClientTextRoundTrip(TintMapMaterialRegistry.GetPaletteCoordinate(layer, color)),
                Is.InRange(0f, 0.999f));
    }
}
