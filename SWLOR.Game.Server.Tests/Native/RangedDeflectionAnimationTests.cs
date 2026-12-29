using FluentAssertions;
using NUnit.Framework;
using System.Linq;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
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
    [TestCase(BaseItem.Saberstaff, BaseItem.Invalid, TestName = "A saberstaff parries")]
    [TestCase(BaseItem.TwinElectroBlade, BaseItem.Invalid, TestName = "A twin electroblade parries")]
    [TestCase(BaseItem.Longsword, BaseItem.Invalid, TestName = "A vibroblade parries")]
    [TestCase(BaseItem.Katana, BaseItem.Invalid, TestName = "A katana parries")]
    [TestCase(BaseItem.Longsword, BaseItem.Longsword, TestName = "Two vibroblades parry")]
    [TestCase(BaseItem.Longsword, BaseItem.Lightsaber, TestName = "A vibroblade and an off-hand lightsaber parry")]
    [TestCase(BaseItem.Katar, BaseItem.Dagger, TestName = "A katar and an off-hand vibroknife parry")]
    [TestCase(BaseItem.Dagger, BaseItem.Invalid, TestName = "A vibroknife parries")]
    [TestCase(BaseItem.Whip, BaseItem.Invalid, TestName = "A whip parries")]
    [TestCase(BaseItem.Kama, BaseItem.Invalid, TestName = "A kama parries")]
    [TestCase(BaseItem.GreatSword, BaseItem.Invalid, TestName = "A heavy vibroblade parries")]
    [TestCase(BaseItem.WarHammer, BaseItem.Invalid, TestName = "A heavy hammer parries")]
    [TestCase(BaseItem.Halberd, BaseItem.Invalid, TestName = "A polearm parries")]
    [TestCase(BaseItem.ShortSpear, BaseItem.Invalid, TestName = "A short spear parries")]
    [TestCase(BaseItem.TwoBladedSword, BaseItem.Invalid, TestName = "A twin blade parries")]
    [TestCase(BaseItem.QuarterStaff, BaseItem.Invalid, TestName = "A quarterstaff parries")]
    [TestCase(BaseItem.Club, BaseItem.Invalid, TestName = "A baton parries")]
    public void MeleeWielderWithoutAShield_Parries(BaseItem rightHand, BaseItem leftHand)
    {
        RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, rightHand, leftHand).Should().Be(GripParry);
    }

    [TestCase(BaseItem.Lightsaber, BaseItem.SmallShield)]
    [TestCase(BaseItem.Lightsaber, BaseItem.LargeShield)]
    [TestCase(BaseItem.Electroblade, BaseItem.TowerShield)]
    [TestCase(BaseItem.Longsword, BaseItem.LargeShield)]
    [TestCase(BaseItem.Dagger, BaseItem.SmallShield)]
    [TestCase(BaseItem.Club, BaseItem.TowerShield)]
    [TestCase(BaseItem.Pistol, BaseItem.SmallShield)]
    [TestCase(BaseItem.Invalid, BaseItem.SmallShield)]
    public void ShieldUser_KeepsTheShieldBlock(BaseItem rightHand, BaseItem leftHand)
    {
        RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, rightHand, leftHand).Should().Be(Deflect);
    }

    [TestCase(BaseItem.Invalid, BaseItem.Invalid, TestName = "Unarmed keeps the engine reaction")]
    [TestCase(BaseItem.Katar, BaseItem.Invalid, TestName = "A katar keeps the engine reaction")]
    [TestCase(BaseItem.PowerGlove, BaseItem.Invalid, TestName = "A power glove keeps the engine reaction")]
    [TestCase(BaseItem.Pistol, BaseItem.Invalid, TestName = "A pistol keeps the engine reaction")]
    [TestCase(BaseItem.Pistol, BaseItem.CompanionPistol, TestName = "Twin pistols keep the engine reaction")]
    [TestCase(BaseItem.Rifle, BaseItem.Invalid, TestName = "A rifle keeps the engine reaction")]
    [TestCase(BaseItem.Cannon, BaseItem.Invalid, TestName = "A cannon keeps the engine reaction")]
    [TestCase(BaseItem.Shuriken, BaseItem.Invalid, TestName = "A throwing weapon keeps the engine reaction")]
    public void UnarmedOrRangedDefender_KeepsTheEngineReaction(BaseItem rightHand, BaseItem leftHand)
    {
        RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, rightHand, leftHand).Should().Be(Deflect);
    }

    [Test]
    public void EveryMeleeGroup_Parries()
    {
        var groups = Item.VibrobladeBaseItemTypes
            .Concat(Item.VibroknifeBaseItemTypes)
            .Concat(Item.LightsaberBaseItemTypes)
            .Concat(Item.HeavyVibrobladeBaseItemTypes)
            .Concat(Item.SpearBaseItemTypes)
            .Concat(Item.TwinBladeBaseItemTypes)
            .Concat(Item.SaberstaffBaseItemTypes)
            .Concat(Item.StaffBaseItemTypes);
        foreach (var weapon in groups)
            RangedDeflectionAnimation.SelectReaction(Deflect, Deflected, weapon, BaseItem.Invalid)
                .Should().Be(GripParry, weapon.ToString());
    }

    [TestCase((ushort)14, (byte)1, TestName = "A hit keeps the damage reaction")]
    [TestCase((ushort)14, (byte)3, TestName = "A critical hit keeps the damage reaction")]
    [TestCase((ushort)1, (byte)4, TestName = "A miss keeps no reaction")]
    [TestCase((ushort)1, (byte)2, TestName = "A deflection while the defender is busy keeps no reaction")]
    [TestCase((ushort)12, (byte)1, TestName = "A deflect reaction on a hit keeps the deflect reaction")]
    [TestCase((ushort)12, (byte)4, TestName = "A deflect reaction on a miss keeps the deflect reaction")]
    public void MeleeWielder_KeepsEveryOtherReaction(ushort reaction, byte attackResult)
    {
        RangedDeflectionAnimation.SelectReaction(reaction, attackResult, BaseItem.Lightsaber, BaseItem.Invalid)
            .Should().Be(reaction);
    }
}
