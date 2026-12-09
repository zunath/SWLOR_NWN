using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;
using static SWLOR.NWN.API.NWScript.NWScript;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// Unit tests of the weapon skill part: the skill an equipped weapon attacks with, read from the skill catalog the shared skill
/// world loads (<see cref="SkillTestBase"/>) and the Twin Pistol pairing, which the test answers.
/// </summary>
[TestFixture]
public class SkillWeaponServiceTests : SkillTestBase
{
    private ScriptedProxy _twinProxy = null!;
    private bool _twinPair;
    private SkillWeaponService _weapon = null!;

    [SetUp]
    public void BuildWeaponPart()
    {
        _twinPair = false;
        var twin = ScriptedProxy.Create<ITwinPistolPairQuery>(out _twinProxy);
        _twinProxy.On("IsActivePair", _ => _twinPair);
        _weapon = new SkillWeaponService(_service, twin);
    }

    [Test]
    public void GetWeaponSkill_PrefersAnExplicitOverride()
    {
        _weapon.GetWeaponSkill(Creature, Weapon, SkillType.Force).Should().Be(SkillType.Force);
        _weapon.GetWeaponSkill(Creature, OBJECT_INVALID, SkillType.Force).Should().Be(SkillType.Force);
    }

    [Test]
    public void GetWeaponSkill_IgnoresAnInvalidOverride()
    {
        _engine.SetReturn("GetIsObjectValid", false);

        _weapon.GetWeaponSkill(Creature, Weapon, SkillType.Invalid).Should().Be(SkillType.Invalid);
        _weapon.GetWeaponSkill(Creature, Weapon).Should().Be(SkillType.Invalid);
    }

    [Test]
    public void GetWeaponSkill_ReadsTheBaseItemOfAValidWeapon()
    {
        _engine.SetReturn("GetIsObjectValid", true);
        _engine.SetReturn("GetBaseItemType", BaseItem.Rifle);

        _weapon.GetWeaponSkill(Creature, Weapon).Should().Be(SkillType.Rifle);
        _twinProxy.Calls.Should().BeEmpty("the pair is only asked about when the weapon is held");
    }

    [Test]
    public void GetWeaponSkill_AHeldPistolOfAnActivePairTrainsTwinPistol()
    {
        _engine.SetReturn("GetIsObjectValid", true);
        _engine.SetReturn("GetBaseItemType", BaseItem.Pistol);
        _engine.SetReturnHandler("GetItemInSlot", args => (InventorySlot)args[0]! == InventorySlot.RightHand ? Weapon : OBJECT_INVALID);

        _twinPair = true;
        _weapon.GetWeaponSkill(Creature, Weapon).Should().Be(SkillType.TwinPistol);

        _twinPair = false;
        _weapon.GetWeaponSkill(Creature, Weapon).Should().Be(SkillType.Pistol);
    }

    [Test]
    public void GetWeaponSkill_ACompanionPistolOutsideAPairTrainsNothing()
    {
        _engine.SetReturn("GetIsObjectValid", true);
        _engine.SetReturn("GetBaseItemType", BaseItem.CompanionPistol);

        _weapon.GetWeaponSkill(Creature, Weapon).Should().Be(SkillType.Invalid);
    }

    [Test]
    public void TheContainerBuildsTheWeaponSkillPartOverTheSkillCatalog()
    {
        using var container = new FacadeContainer();

        container.Get<ISkillWeaponService>().Should().BeOfType<SkillWeaponService>();
    }
}
