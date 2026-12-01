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
/// The droid stay-part driven through a stateful engine (<see cref="DroidWorld"/>): the controller details, the item sync and the
/// item snapshot. Summoning is in <see cref="DroidSpawnServiceTests"/>; the event handlers and the despawn are in
/// <see cref="DroidEventServiceTests"/> and <see cref="DroidDespawnServiceTests"/>. The neighbour services are recording stand-ins,
/// so each test reads what the droid asked of them.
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

    // ---- items

    private void AcquireBy(uint droid, uint item)
    {
        _world.Engine.SetReturn("GetModuleItemAcquiredBy", droid);
        _world.Engine.SetReturn("GetModuleItemAcquired", item);
        _service.Inventory.OnAcquireItem();
    }

    [Test]
    public void OnAcquireItem_StoresACarriedItemOnTheController()
    {
        var droid = SpawnConfigured();
        var item = _world.GiveItem(droid, "medpac", BaseItem.Potions);

        AcquireBy(droid, item);

        _world.Calls("SetDroppableFlag").Single().Arguments.Should().Equal(item, false);
        Saved().Inventory.Values.Should().ContainSingle();
    }

    [Test]
    public void OnAcquireItem_HandsBackAContainerAndTellsTheMaster()
    {
        var droid = SpawnConfigured();
        var bag = _world.GiveItem(droid, "bag", BaseItem.MiscSmall, container: true);

        AcquireBy(droid, bag);

        _world.Messages().Should().Equal("Containers cannot be stored.");
        _world.ItemCalls.Calls.Should().Contain(call => call.Member == "ReturnItem" && (uint)call.Arguments[0]! == DroidWorld.Player);
        _world.Calls("ClearAllActions").Should().BeEmpty();
        _world.RunDeferred();
        _world.Calls("ClearAllActions").Should().HaveCount(1);
    }

    [Test]
    public void OnAcquireItem_RefusesCreditsWithAMessage()
    {
        var droid = SpawnConfigured();
        var gold = _world.GiveItem(droid, "nw_it_gold001", BaseItem.Gold);

        AcquireBy(droid, gold);

        _world.Messages().Should().Equal("Credits cannot be placed inside.");
    }

    [Test]
    public void OnAcquireItem_WhenTheDroidIsTooHeavy_SaysSoAndHandsTheItemBack()
    {
        var droid = SpawnConfigured();
        var item = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        _world.Weight = 51;

        AcquireBy(droid, item);
        _world.RunDeferred();

        _world.Spoken().Should().Equal("I'm sorry master. I cannot carry any more items.");
        _world.ItemCalls.Calls.Should().Contain(call => call.Member == "ReturnItem" && (uint)call.Arguments[1]! == item);
        _world.Calls("SetDroppableFlag").Should().BeEmpty();
    }

    [Test]
    public void OnAcquireItem_IgnoresACreatureThatIsNotADroidASpawningDroidAndGeneratedItems()
    {
        var droid = SpawnConfigured();
        var item = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        var generated = _world.GiveItem(droid, "claw", BaseItem.CreatureSlashWeapon);
        var other = _world.Create("goblin");

        AcquireBy(other, item);
        AcquireBy(droid, generated);
        AcquireBy(droid, Invalid);
        _world.Engine.SetLocalBool(droid, "DROID_IS_SPAWNING", true);
        AcquireBy(droid, item);

        _world.Calls("SetDroppableFlag").Should().BeEmpty();
        _world.Messages().Should().BeEmpty();
    }

    [Test]
    public void OnAcquireItem_IgnoresADroidWithoutAController()
    {
        var droid = _world.CreateDroid(linkController: false);
        var item = _world.GiveItem(droid, "medpac", BaseItem.Potions);

        AcquireBy(droid, item);

        _world.Calls("SetDroppableFlag").Should().BeEmpty();
    }

    [Test]
    public void OnLostItem_MakesAStoredItemDroppableAgainAndSavesTheDroid()
    {
        var droid = SpawnConfigured();
        var kept = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        var lost = _world.Create("ration", BaseItem.MiscSmall);
        _service.Inventory.SaveItemSnapshot(droid);
        _world.Engine.SetReturn("GetModuleItemLostBy", droid);
        _world.Engine.SetReturn("GetModuleItemLost", lost);

        _service.Inventory.OnLostItem();

        _world.Calls("SetDroppableFlag").Single().Arguments.Should().Equal(lost, true);
        Saved().Inventory.Should().HaveCount(1);
        kept.Should().NotBe(Invalid);
    }

    [Test]
    public void OnLostItem_IgnoresACreatureThatIsNotADroidAndAGeneratedItem()
    {
        var droid = SpawnConfigured();
        var generated = _world.Create("claw", BaseItem.CreatureItem);
        _world.Engine.SetReturn("GetModuleItemLostBy", _world.Create("goblin"));
        _service.Inventory.OnLostItem();
        _world.Calls("SetDroppableFlag").Should().BeEmpty();

        _world.Engine.SetReturn("GetModuleItemLostBy", droid);
        _world.Engine.SetReturn("GetModuleItemLost", generated);
        _service.Inventory.OnLostItem();
        _world.Calls("SetDroppableFlag").Should().BeEmpty();
    }

    [Test]
    public void OnEquipItemAndOnUnequipItem_HideAndShowTheNativeHelmetOfADroid()
    {
        var droid = SpawnConfigured();
        var helmet = _world.GiveItem(droid, "helmet", BaseItem.Helmet);
        var rifle = _world.GiveItem(droid, "rifle", BaseItem.Rifle);
        Self(droid);

        _world.EventItem = helmet;
        _service.Inventory.OnEquipItem();
        _world.EventItem = rifle;
        _service.Inventory.OnEquipItem();
        _world.EventItem = helmet;
        _service.Inventory.OnUnequipItem();
        _world.EventItem = rifle;
        _service.Inventory.OnUnequipItem();

        _world.Calls("SetHiddenWhenEquipped").Select(call => (call.Arguments[0], call.Arguments[1]))
            .Should().Equal((helmet, true), (helmet, false));
    }

    [Test]
    public void OnEquipItemAndOnUnequipItem_IgnoreACreatureThatIsNotADroid()
    {
        var other = _world.Create("goblin");
        var helmet = _world.GiveItem(other, "helmet", BaseItem.Helmet);
        Self(other);
        _world.EventItem = helmet;

        _service.Inventory.OnEquipItem();
        _service.Inventory.OnUnequipItem();

        _world.Calls("SetHiddenWhenEquipped").Should().BeEmpty();
    }

    [Test]
    public void OnEquipmentChanged_SavesTheEquippedGear()
    {
        var droid = SpawnConfigured();
        _world.GiveItem(droid, "oph_rifle", BaseItem.Rifle, InventorySlot.RightHand);
        Self(droid);

        _service.Inventory.OnEquipmentChanged();

        Saved().EquippedItems.Keys.Should().Equal(InventorySlot.RightHand);
    }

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

    // ---- the snapshot

    [Test]
    public void SaveItemSnapshot_SavesGearAndCarriedItemsAndKeepsPendingEntries()
    {
        var droid = SpawnConfigured();
        var saved = Saved();
        saved.Inventory["DROID_RETURN_ITEM:r"] = "returned";
        saved.Inventory["DROID_RESTORE_ITEM:2:x"] = "restore";
        saved.Inventory["stale"] = "gone";
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);
        var rifle = _world.GiveItem(droid, "oph_rifle", BaseItem.Rifle, InventorySlot.RightHand);
        var medpac = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        _world.GiveItem(droid, "claw", BaseItem.CreatureSlashWeapon);
        _world.GiveItem(droid, "bag", BaseItem.MiscSmall, container: true);
        _world.GiveItem(droid, "glove", BaseItem.CompanionPowerGlove, InventorySlot.LeftHand);
        _world.Engine.SetLocalString(medpac, "DROID_ITEM_ID", "keep-me");

        _service.Inventory.SaveItemSnapshot(droid);

        var result = Saved();
        result.EquippedItems.Keys.Should().Equal(InventorySlot.RightHand);
        result.Inventory.Keys.Should().BeEquivalentTo("DROID_RETURN_ITEM:r", "DROID_RESTORE_ITEM:2:x", "keep-me");
        result.Inventory["keep-me"].Should().StartWith("blob:medpac:");
        rifle.Should().NotBe(Invalid);
    }

    [Test]
    public void SaveItemSnapshot_GivesEachItemItsOwnIdWhenTwoShareOne()
    {
        var droid = SpawnConfigured();
        var first = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        var second = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        _world.Engine.SetLocalString(first, "DROID_ITEM_ID", "same");
        _world.Engine.SetLocalString(second, "DROID_ITEM_ID", "same");

        _service.Inventory.SaveItemSnapshot(droid);

        Saved().Inventory.Keys.Should().HaveCount(2).And.Contain("same");
        _world.Locals.String(second, "DROID_ITEM_ID").Should().NotBe("same");
    }

    [Test]
    public void SaveItemSnapshot_LeavesOutGeneratedAmmunition()
    {
        var droid = SpawnConfigured();
        var arrows = _world.GiveItem(droid, "arrows", BaseItem.MiscSmall, InventorySlot.Arrows);
        _world.GiveItem(droid, "bolts", BaseItem.MiscSmall, InventorySlot.Bolts);
        _world.GiveItem(droid, "bullets", BaseItem.MiscSmall, InventorySlot.Bullets);
        _service.Flags = (true, false, true);

        _service.Inventory.SaveItemSnapshot(droid);

        Saved().EquippedItems.Keys.Should().Equal(InventorySlot.Bullets);
        arrows.Should().NotBe(Invalid);
    }

    [Test]
    public void SaveItemSnapshot_SavesNothingForANonDroidASpawningDroidOrOneWithoutAController()
    {
        var droid = SpawnConfigured();
        _world.GiveItem(droid, "medpac", BaseItem.Potions);
        var noController = _world.CreateDroid(linkController: false);

        _service.Inventory.SaveItemSnapshot(_world.Create("goblin"));
        _service.Inventory.SaveItemSnapshot(noController);
        _world.Engine.SetLocalBool(droid, "DROID_IS_SPAWNING", true);
        _service.Inventory.SaveItemSnapshot(droid);

        Saved().Inventory.Should().BeEmpty();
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
