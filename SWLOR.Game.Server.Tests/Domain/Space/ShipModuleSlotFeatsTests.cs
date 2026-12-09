using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// The slot-to-feat arithmetic the space service and the NPC ship AI share: the ten high slots take the first ten ship module
/// feats and the ten low slots the next ten.
/// </summary>
[TestFixture]
public class ShipModuleSlotFeatsTests
{
    [TestCase(1, FeatType.ShipModule1)]
    [TestCase(2, FeatType.ShipModule2)]
    [TestCase(10, FeatType.ShipModule10)]
    public void High_CountsFromTheFirstShipModuleFeat(int slot, FeatType expected)
    {
        ShipModuleSlotFeats.High(slot).Should().Be(expected);
    }

    [TestCase(1, FeatType.ShipModule11)]
    [TestCase(2, FeatType.ShipModule12)]
    [TestCase(10, FeatType.ShipModule20)]
    public void Low_CountsFromTheEleventhShipModuleFeat(int slot, FeatType expected)
    {
        ShipModuleSlotFeats.Low(slot).Should().Be(expected);
    }
}
