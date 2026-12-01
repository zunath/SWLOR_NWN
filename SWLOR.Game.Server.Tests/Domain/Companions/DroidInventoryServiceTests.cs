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
/// The droid inventory part driven through a stateful engine (<see cref="DroidWorld"/>): what a droid takes when it acquires or loses an
/// item, the helmet model on equip and unequip, and the item snapshot saved on its controller. The neighbour services are recording
/// stand-ins, so each test reads what the part asked of them; the generated ammunition flags are answered by <see cref="TestDroidInventory"/>.
/// </summary>
[TestFixture]
public class DroidInventoryServiceTests : DroidWorldTestBase
{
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
        _service.Inventory.Flags = (true, false, true);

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
}
