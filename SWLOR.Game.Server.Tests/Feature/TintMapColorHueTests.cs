using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.Game.Server.Feature.GuiDefinition;

namespace SWLOR.Game.Server.Tests.Feature;

public class TintMapColorHueTests
{
    // Colours the native picker reported in a live client during one slow drag on its square, from a
    // saturated orange out to almost grey and back to the starting position. The picker re-derives its
    // hue from each 8-bit colour, so it came back a different shade: hue 23.8 drifted to 20.3 degrees.
    internal static readonly TintMapColor[] EditorDragOutAndBack =
    {
        new(190, 117, 69), new(190, 121, 75), new(190, 125, 82), new(190, 129, 88), new(190, 133, 95),
        new(190, 137, 101), new(190, 141, 108), new(190, 145, 114), new(190, 149, 121), new(190, 153, 127),
        new(190, 157, 134), new(190, 161, 140), new(190, 165, 147), new(190, 169, 153), new(190, 173, 161),
        new(190, 176, 166), new(190, 180, 174), new(190, 183, 179), new(190, 188, 187), new(190, 184, 181),
        new(190, 179, 174), new(190, 175, 168), new(190, 170, 161), new(190, 166, 155), new(190, 161, 147),
        new(190, 157, 142), new(190, 152, 134), new(190, 148, 129), new(190, 143, 121), new(190, 139, 116),
        new(190, 134, 108), new(190, 130, 102), new(190, 126, 95), new(190, 122, 89), new(190, 118, 82),
        new(190, 114, 76), new(190, 110, 69),
    };

    // The same drag on a bare native picker with no server involved: it came back at hue 41.3.
    internal static readonly TintMapColor[] BarePickerDragOutAndBack =
    {
        new(190, 117, 68), new(190, 121, 74), new(190, 125, 81), new(190, 129, 87), new(190, 133, 94),
        new(190, 137, 100), new(190, 141, 107), new(190, 145, 113), new(190, 149, 120), new(190, 153, 126),
        new(190, 157, 133), new(190, 161, 139), new(190, 165, 146), new(190, 169, 152), new(190, 173, 159),
        new(190, 176, 165), new(190, 180, 172), new(190, 184, 178), new(190, 188, 185), new(190, 186, 179),
        new(190, 184, 172), new(190, 182, 166), new(190, 180, 159), new(190, 178, 153), new(190, 176, 146),
        new(190, 174, 140), new(190, 172, 133), new(190, 170, 127), new(190, 168, 120), new(190, 166, 114),
        new(190, 164, 107), new(190, 162, 101), new(190, 160, 94), new(190, 158, 88), new(190, 156, 81),
        new(190, 154, 75), new(190, 152, 68),
    };

    [Test]
    public void ReapplyingAColoursOwnHueNeverChangesIt()
    {
        for (var red = 0; red <= 255; red += 3)
        for (var green = 0; green <= 255; green += 3)
        for (var blue = 0; blue <= 255; blue += 3)
        {
            var color = new TintMapColor((byte)red, (byte)green, (byte)blue);
            var current = color;
            for (var pass = 0; pass < 5; pass++)
            {
                if (TintMapColorHue.TryGetHue(current, out var hue))
                    current = TintMapColorHue.WithHue(current, hue);
            }

            current.Should().Be(color);
        }
    }

    [TestCase(23.8)]
    [TestCase(0.0)]
    [TestCase(359.9)]
    [TestCase(200.0)]
    public void HoldingAHueGivesTheSameColourEveryTime(double hue)
    {
        foreach (var reported in EditorDragOutAndBack)
        {
            var first = TintMapColorHue.WithHue(reported, hue);
            TintMapColorHue.WithHue(first, hue).Should().Be(first);
            TintMapColorHue.WithHue(reported, hue).Should().Be(first);
        }
    }

    [Test]
    public void HoldingAHueKeepsSaturationAndValue()
    {
        var random = new Random(3692);
        for (var sample = 0; sample < 20000; sample++)
        {
            var color = new TintMapColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            var moved = TintMapColorHue.WithHue(color, random.NextDouble() * 360);
            Max(moved).Should().Be(Max(color));
            Min(moved).Should().Be(Min(color));
        }
    }

    [TestCase(0.0, 1.0, 1.0, 255, 0, 0)]
    [TestCase(120.0, 1.0, 1.0, 0, 255, 0)]
    [TestCase(240.0, 1.0, 1.0, 0, 0, 255)]
    [TestCase(30.0, 1.0, 1.0, 255, 128, 0)]
    [TestCase(23.8, 0.637, 0.745, 190, 117, 69)]
    [TestCase(23.8, 0.0, 1.0, 255, 255, 255)]
    [TestCase(23.8, 1.0, 0.0, 0, 0, 0)]
    [TestCase(360.0, 1.0, 1.0, 255, 0, 0)]
    public void SquarePositionsMapToTheirShade(double hue, double saturation, double value,
        int red, int green, int blue)
    {
        TintMapColorHue.FromHsv(hue, saturation, value)
            .Should().Be(new TintMapColor((byte)red, (byte)green, (byte)blue));
    }

    [Test]
    public void GreysHaveNoHue()
    {
        TintMapColorHue.TryGetHue(new TintMapColor(128, 128, 128), out _).Should().BeFalse();
        TintMapColorHue.WithHue(new TintMapColor(128, 128, 128), 90).Should().Be(new TintMapColor(128, 128, 128));
    }

    [Test]
    public void TheRecordedDragsDriftWithoutAHeldHue()
    {
        Hue(EditorDragOutAndBack[^1]).Should().BeApproximately(20.3, 0.1);
        Hue(BarePickerDragOutAndBack[^1]).Should().BeApproximately(41.3, 0.1);
    }

    [Test]
    public void HoldingTheHueReturnsTheRecordedDragsToTheirStartingShade()
    {
        foreach (var drag in new[] { EditorDragOutAndBack, BarePickerDragOutAndBack })
        {
            var start = drag[0];
            var hue = Hue(start);
            var held = drag.Select(color => TintMapColorHue.WithHue(color, hue)).ToArray();

            held[^1].Should().Be(start);
            foreach (var color in held.Where(color => TintMapColorHue.GetChroma(color) >= 40))
                Hue(color).Should().BeApproximately(hue, 1.0);
        }
    }

    [TestCase(10f, true, false)]
    [TestCase(2f, true, false)]
    [TestCase(1f, false, false)]
    [TestCase(163f, true, false)]
    [TestCase(164f, false, true)]
    [TestCase(180f, false, true)]
    [TestCase(181f, false, false)]
    public void BodyPickerPressesFindTheSquareAndHueBar(float x, bool square, bool hueBar)
    {
        AppearanceTintPickerLayout.Body.IsOnSquare(x).Should().Be(square);
        AppearanceTintPickerLayout.Body.IsOnHueBar(x).Should().Be(hueBar);
    }

    [TestCase(163f, true, false)]
    [TestCase(164f, false, true)]
    [TestCase(180f, false, true)]
    [TestCase(181f, false, false)]
    public void EquipmentPickerPressesFindTheSquareAndHueBar(float x, bool square, bool hueBar)
    {
        // Measured: the shorter picker has no margin but still draws 2 px inside its rectangle.
        AppearanceTintPickerLayout.Equipment.IsOnSquare(x).Should().Be(square);
        AppearanceTintPickerLayout.Equipment.IsOnHueBar(x).Should().Be(hueBar);
    }

    [TestCase(1f, 0.0)]
    [TestCase(2f, 0.0)]
    [TestCase(27f, 90.0)]
    [TestCase(52f, 180.0)]
    [TestCase(101f, 356.4)]
    [TestCase(102f, 360.0)]
    [TestCase(-20f, 0.0)]
    [TestCase(400f, 360.0)]
    public void BodyHueBarPositionsMapToTheirHue(float y, double hue)
    {
        // Measured live: the bar is 100 rows tall and starts at the 2 px inset, so it ends at y=102;
        // its last row (mouse y 101) is hue 356.4, still red.
        AppearanceTintPickerLayout.Body.GetHueBarHue(y).Should().BeApproximately(hue, 0.001);
    }

    [TestCase(1f, 0.0)]
    [TestCase(2f, 0.0)]
    [TestCase(26f, 90.0)]
    [TestCase(50f, 180.0)]
    [TestCase(97f, 356.25)]
    [TestCase(98f, 360.0)]
    [TestCase(-20f, 0.0)]
    [TestCase(400f, 360.0)]
    public void EquipmentHueBarPositionsMapToTheirHue(float y, double hue)
    {
        // Measured live: the bar is 96 rows tall and starts at the 2 px inset, so it ends at y=98;
        // its last row (mouse y 97) is hue 356.25.
        AppearanceTintPickerLayout.Equipment.GetHueBarHue(y).Should().BeApproximately(hue, 0.001);
    }

    private static double Hue(TintMapColor color)
    {
        TintMapColorHue.TryGetHue(color, out var hue).Should().BeTrue();
        return hue;
    }

    private static int Max(TintMapColor color) => Math.Max(color.Red, Math.Max(color.Green, color.Blue));

    private static int Min(TintMapColor color) => Math.Min(color.Red, Math.Min(color.Green, color.Blue));
}
