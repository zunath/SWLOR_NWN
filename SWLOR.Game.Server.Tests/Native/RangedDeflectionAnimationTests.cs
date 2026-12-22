using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Native;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;

namespace SWLOR.Game.Server.Tests.Native;

public class RangedDeflectionAnimationTests
{
    // Reaction ids read from the 8193.37 client: a ranged attack turns 12 into 262 (shieldl) and
    // leaves every other id alone. 207 is the right parry clip of the defender's grip.
    private const ushort Deflect = 12;
    private const ushort GripParry = 207;
    private const byte Deflected = 2;

    [TestCase(BaseItem.Lightsaber, BaseItem.Invalid, TestName = "One lightsaber parries")]
    [TestCase(BaseItem.Electroblade, BaseItem.Invalid, TestName = "One electroblade parries")]
    [TestCase(BaseItem.Lightsaber, BaseItem.Lightsaber, TestName = "Two lightsabers parry")]
    [TestCase(BaseItem.Longsword, BaseItem.Lightsaber, TestName = "An off-hand lightsaber parries")]
    [TestCase(BaseItem.Saberstaff, BaseItem.Invalid, TestName = "A saberstaff parries")]
    [TestCase(BaseItem.TwinElectroBlade, BaseItem.Invalid, TestName = "A twin electroblade parries")]
    public void SaberWielderWithoutAShield_Parries(BaseItem rightHand, BaseItem leftHand)
    {
        RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, rightHand, leftHand).Should().Be(GripParry);
    }

    [TestCase(BaseItem.Lightsaber, BaseItem.SmallShield)]
    [TestCase(BaseItem.Lightsaber, BaseItem.LargeShield)]
    [TestCase(BaseItem.Electroblade, BaseItem.TowerShield)]
    [TestCase(BaseItem.Longsword, BaseItem.LargeShield)]
    [TestCase(BaseItem.Invalid, BaseItem.SmallShield)]
    public void ShieldUser_KeepsTheShieldBlock(BaseItem rightHand, BaseItem leftHand)
    {
        RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, rightHand, leftHand).Should().Be(Deflect);
    }

    [TestCase(BaseItem.Longsword, BaseItem.Invalid)]
    [TestCase(BaseItem.GreatSword, BaseItem.Invalid)]
    [TestCase(BaseItem.TwoBladedSword, BaseItem.Invalid)]
    [TestCase(BaseItem.QuarterStaff, BaseItem.Invalid)]
    [TestCase(BaseItem.Invalid, BaseItem.Invalid)]
    public void OtherDefenders_KeepTheEngineReaction(BaseItem rightHand, BaseItem leftHand)
    {
        RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, rightHand, leftHand).Should().Be(Deflect);
    }

    [TestCase((ushort)14, (byte)1, TestName = "A hit keeps the damage reaction")]
    [TestCase((ushort)14, (byte)3, TestName = "A critical hit keeps the damage reaction")]
    [TestCase((ushort)1, (byte)4, TestName = "A miss keeps no reaction")]
    [TestCase((ushort)1, (byte)2, TestName = "A deflection while the defender is busy keeps no reaction")]
    public void SaberWielder_KeepsEveryOtherReaction(ushort reaction, byte attackResult)
    {
        RangedDeflectionAnimation.SelectReaction(reaction, attackResult, BaseItem.Lightsaber, BaseItem.Invalid)
            .Should().Be(reaction);
    }
}
