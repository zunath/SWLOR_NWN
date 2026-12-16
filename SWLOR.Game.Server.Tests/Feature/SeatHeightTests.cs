using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

public class SeatHeightTests
{
    [TestCase(0f, 1f, 0f)]
    [TestCase(0.2f, 1f, 0.2f)]
    [TestCase(0f, 1.15f, -0.075f)]
    [TestCase(0.2f, 1.15f, 0.125f)]
    [TestCase(0f, 1.6f, -0.3f)]
    [TestCase(0.2f, 0.8f, 0.3f)]
    public void SeatedOffset_AddsTheSeatHeightAndLowersScaledCreatures(float seatHeight, float scale, float expected)
    {
        // The whole offset is applied once seated and subtracted on standing, so the sitter returns to the height it had.
        SeatHeight.SeatedOffset(seatHeight, scale).Should().BeApproximately(expected, 0.0001f);
    }
}
