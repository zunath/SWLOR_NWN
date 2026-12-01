using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The droid stay-part driven through a stateful engine (<see cref="DroidWorld"/>): the controller details, the instruction save and the
/// equipped item snapshot update. Summoning is in <see cref="DroidSpawnServiceTests"/>; the event handlers and the despawn are in
/// <see cref="DroidEventServiceTests"/> and <see cref="DroidDespawnServiceTests"/>; the item sync and the saved item snapshot are in
/// <see cref="DroidInventoryServiceTests"/>. The neighbour services are recording stand-ins, so each test reads what the droid asked of them.
/// </summary>
[TestFixture]
public class DroidServiceWorldTests : DroidWorldTestBase
{
    // ---- property details

    [Test]
    public void LoadDroidItemPropertyDetails_ReadsEveryStatOfTheController()
    {
        ConfigureController();
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.HP, 10);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.AISlots, 2);

        var details = _service.Droids.LoadDroidItemPropertyDetails(DroidWorld.Controller);

        details.Tier.Should().Be(3);
        details.Level.Should().Be(25);
        details.HP.Should().Be(50);
        details.AISlots.Should().Be(2);
        (details.STM, details.MGT, details.PER, details.VIT, details.WIL, details.AGI, details.SOC)
            .Should().Be((7, 11, 12, 13, 14, 15, 16));
        details.Resistances[ResistanceType.Fire].Should().Be(5);
        details.Skills[SkillType.Armor].Should().Be(2);
        details.Skills[SkillType.Rifle].Should().Be(4);
        details.PersonalityType.Should().Be(DroidPersonalityType.Sarcastic);
        details.CustomName.Should().Be("Beepy");
        details.Perks.Should().BeEmpty();
    }

    [Test]
    public void LoadDroidItemPropertyDetails_AddsEveryResistanceAndWeaponSkillAndIgnoresTheSaberSkills()
    {
        var resistances = new Dictionary<DroidStatSubType, ResistanceType>
        {
            [DroidStatSubType.ResistanceFire] = ResistanceType.Fire,
            [DroidStatSubType.ResistancePoison] = ResistanceType.Poison,
            [DroidStatSubType.ResistanceElectrical] = ResistanceType.Electrical,
            [DroidStatSubType.ResistanceIce] = ResistanceType.Ice,
            [DroidStatSubType.ResistanceMind] = ResistanceType.Mind,
            [DroidStatSubType.ResistanceMobility] = ResistanceType.Mobility,
            [DroidStatSubType.ResistanceTrauma] = ResistanceType.Trauma,
            [DroidStatSubType.ResistanceDisruption] = ResistanceType.Disruption
        };
        var skills = new Dictionary<DroidStatSubType, SkillType>
        {
            [DroidStatSubType.Armor] = SkillType.Armor,
            [DroidStatSubType.Vibroblade] = SkillType.Vibroblade,
            [DroidStatSubType.Vibroknife] = SkillType.Vibroknife,
            [DroidStatSubType.HeavyVibroblade] = SkillType.HeavyVibroblade,
            [DroidStatSubType.Spear] = SkillType.Spear,
            [DroidStatSubType.TwinBlade] = SkillType.TwinBlade,
            [DroidStatSubType.Katar] = SkillType.Katar,
            [DroidStatSubType.Staff] = SkillType.Staff,
            [DroidStatSubType.Pistol] = SkillType.Pistol,
            [DroidStatSubType.Rifle] = SkillType.Rifle,
            [DroidStatSubType.Throwing] = SkillType.Throwing,
            [DroidStatSubType.Unarmed] = SkillType.Unarmed,
            [DroidStatSubType.TwinPistol] = SkillType.TwinPistol
        };
        foreach (var subType in resistances.Keys.Concat(skills.Keys))
        {
            _world.AddStat(DroidWorld.Controller, subType, 3);
            _world.AddStat(DroidWorld.Controller, subType, 2);
        }
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.Lightsaber, 9);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.Saberstaff, 9);

        var details = _service.Droids.LoadDroidItemPropertyDetails(DroidWorld.Controller);

        details.Resistances.Should().HaveCount(resistances.Count);
        foreach (var (_, resistance) in resistances)
            details.Resistances[resistance].Should().Be(5);
        details.Skills.Should().HaveCount(skills.Count);
        foreach (var (_, skill) in skills)
            details.Skills[skill].Should().Be(5);
    }

    [Test]
    public void LoadDroidPartItemPropertyDetails_AddsEveryStatOfThePart()
    {
        var part = _world.Create("droid_part");
        foreach (var subType in new[]
                 {
                     DroidStatSubType.AISlots, DroidStatSubType.STM, DroidStatSubType.MGT, DroidStatSubType.PER, DroidStatSubType.VIT,
                     DroidStatSubType.WIL, DroidStatSubType.AGI, DroidStatSubType.SOC, DroidStatSubType.Armor,
                     DroidStatSubType.ResistancePoison, DroidStatSubType.ResistanceElectrical, DroidStatSubType.ResistanceIce,
                     DroidStatSubType.ResistanceMind, DroidStatSubType.ResistanceMobility, DroidStatSubType.ResistanceTrauma,
                     DroidStatSubType.ResistanceDisruption, DroidStatSubType.Vibroblade, DroidStatSubType.Vibroknife,
                     DroidStatSubType.HeavyVibroblade, DroidStatSubType.Spear, DroidStatSubType.TwinBlade, DroidStatSubType.Katar,
                     DroidStatSubType.Staff, DroidStatSubType.Pistol, DroidStatSubType.Rifle, DroidStatSubType.Throwing,
                     DroidStatSubType.Unarmed, DroidStatSubType.TwinPistol
                 })
        {
            _world.AddStat(part, subType, 2);
            _world.AddStat(part, subType, 1);
        }

        var details = _service.Droids.LoadDroidPartItemPropertyDetails(part);

        (details.AISlots, details.STM, details.MGT, details.PER, details.VIT, details.WIL, details.AGI, details.SOC, details.Armor)
            .Should().Be((3, 3, 3, 3, 3, 3, 3, 3, 3));
        (details.Vibroblade, details.Vibroknife, details.HeavyVibroblade, details.Spear, details.TwinBlade, details.Katar)
            .Should().Be((3, 3, 3, 3, 3, 3));
        (details.Staff, details.Pistol, details.Rifle, details.Throwing, details.Unarmed, details.TwinPistol)
            .Should().Be((3, 3, 3, 3, 3, 3));
        details.Resistances.Should().HaveCount(7).And.OnlyContain(pair => pair.Value == 3);
    }

    // ---- the item snapshot of a changed item

    [Test]
    public void UpdateEquippedItemSnapshot_ReserializesAnItemTheSnapshotAlreadyHolds()
    {
        var droid = SpawnConfigured();
        var rifle = _world.GiveItem(droid, "oph_rifle", BaseItem.Rifle, InventorySlot.RightHand);
        _service.Inventory.SaveItemSnapshot(droid);
        var before = Saved().EquippedItems[InventorySlot.RightHand];

        _service.Droids.UpdateEquippedItemSnapshot(droid, rifle);

        Saved().EquippedItems[InventorySlot.RightHand].Should().NotBe(before, "the item was serialized again");
        Saved().EquippedItems[InventorySlot.RightHand].Should().StartWith("blob:oph_rifle:");
    }

    [Test]
    public void UpdateEquippedItemSnapshot_IgnoresWhatTheSnapshotDoesNotHold()
    {
        var droid = SpawnConfigured();
        var rifle = _world.GiveItem(droid, "oph_rifle", BaseItem.Rifle, InventorySlot.RightHand);
        var carried = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        var noController = _world.CreateDroid(linkController: false);
        var stray = _world.GiveItem(noController, "x", BaseItem.Rifle, InventorySlot.RightHand);

        _service.Droids.UpdateEquippedItemSnapshot(droid, rifle);
        _service.Droids.UpdateEquippedItemSnapshot(droid, carried);
        _service.Droids.UpdateEquippedItemSnapshot(droid, Invalid);
        _service.Droids.UpdateEquippedItemSnapshot(noController, stray);
        _service.Droids.UpdateEquippedItemSnapshot(_world.Create("goblin"), rifle);

        Saved().EquippedItems.Should().BeEmpty();
    }

    // ---- instructions

    [Test]
    public void SaveInstructions_ReplacesTheInstructionPropertiesAndSavesTheLoadout()
    {
        _world.AddProperty(DroidWorld.Controller, ItemPropertyType.DroidInstruction, 1, 1);
        _world.AddProperty(DroidWorld.Controller, ItemPropertyType.DroidStat, (int)DroidStatSubType.Tier, 2);
        var droid = new ConstructedDroid { Name = "Beepy" };
        droid.ActivePerks.Add(new DroidPerk(SWLOR.Game.Server.Domain.Foundation.PerkType.Invalid, 2));
        droid.ActivePerks.Add(new DroidPerk(SWLOR.Game.Server.Domain.Foundation.PerkType.Invalid, 3));

        _service.Droids.SaveInstructions(DroidWorld.Controller, droid);

        _world.Calls("RemoveItemProperty").Should().ContainSingle();
        _world.Calls("AddItemProperty").Should().HaveCount(2);
        Saved().ActivePerks.Should().HaveCount(2);
        Saved().Name.Should().Be("Beepy");
    }
}
