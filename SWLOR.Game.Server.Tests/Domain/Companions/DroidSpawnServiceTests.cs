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
/// Summoning a droid: <see cref="DroidSpawnService"/> and the restore steps it calls (<see cref="DroidRestoreService"/>), run over a
/// <see cref="DroidWorld"/> that records every engine call and neighbour service call. Each test reads what the summon asked of them and
/// what it saved on the controller.
/// </summary>
[TestFixture]
public class DroidSpawnServiceTests : DroidWorldTestBase
{

    private static readonly string[] DroidScripts =
    {
        ScriptName.OnDroidBlocked, ScriptName.OnDroidRoundEnd, ScriptName.OnDroidConversation, ScriptName.OnDroidDamaged,
        ScriptName.OnDroidDeath, ScriptName.OnDroidDisturbed, ScriptName.OnDroidHeartbeat, ScriptName.OnDroidAttacked,
        ScriptName.OnDroidRest, ScriptName.OnDroidSpawn, ScriptName.OnDroidSpellCast, ScriptName.OnDroidUserDefined
    };

    [Test]
    public void SpawnDroid_BuildsTheDroidFromTheControllerAndLinksItToThePlayer()
    {
        ConfigureController();
        _world.OpenWindows = true;

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);
        var droid = _world.Droid;

        _world.GuiCalls.Calls.Select(call => call.Member).Should().Contain("CloseWindow");
        _world.Calls("CreateObject").Should().ContainSingle().Which.Arguments[1].Should().Be("pc_droid");
        _world.Calls("SetName").Should().ContainSingle().Which.Arguments.Should().Equal(droid, "Beepy");
        _world.Creatures.CallsTo("SetRawAbilityScore").Select(call => ((AbilityType)call.Arguments[1]!, (int)call.Arguments[2]!))
            .Should().Equal(
                (AbilityType.Might, 11), (AbilityType.Perception, 12), (AbilityType.Vitality, 13),
                (AbilityType.Willpower, 14), (AbilityType.Agility, 15), (AbilityType.Social, 16));
        _world.Creatures.CallsTo("SetBaseAC").Single().Arguments.Should().Equal(droid, 10);
        _world.Creatures.CallsTo("SetBaseAttackBonus").Single().Arguments.Should().Equal(droid, 1);
        var hp = _world.StatCalls.Calls.Single(call => call.Member == "SetNPCMaxHitPoints");
        hp.Arguments.Should().Equal(droid, 40 + 2 * 3, true);
        _world.Calls("SetEventScript").Select(call => (string)call.Arguments[2]!).Should().Equal(DroidScripts);
        _world.AiCalls.Calls.Single().Arguments.Should().Equal(droid, AIProfileType.DroidCompanion);
        _world.Calls("AddHenchman").Single().Arguments.Should().Equal(DroidWorld.Player, droid);
        _world.Locals.Object(DroidWorld.Player, "ACTIVE_DROID").Should().Be(droid);
        _world.Locals.Object(DroidWorld.Player, "ACTIVE_DROID_ITEM").Should().Be(DroidWorld.Controller);
        _world.Locals.Object(droid, "ACTIVE_DROID_ITEM").Should().Be(DroidWorld.Controller);
        _world.Locals.Has(droid, "DROID_IS_SPAWNING").Should().BeFalse("the spawning flag is cleared when the restore is done");
        _service.Droids.GetDroid(DroidWorld.Player).Should().Be(droid);
        _service.Droids.GetControllerItem(droid).Should().Be(DroidWorld.Controller);
        _world.Calls("ExecuteScript").Should().ContainSingle(call => (uint)call.Arguments[1]! == droid);
        _world.GloveCalls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(droid);
        _world.TwinCalls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(droid);
        _world.DiagnosticsCalls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(droid);
    }

    [Test]
    public void SpawnDroid_AddsTheSkinPropertiesForLevelHitPointsStaminaResistancesAndSkills()
    {
        ConfigureController();

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        // Level, hit points and stamina, one resistance, and the two weapon/armor skills.
        _world.Calls("AddItemProperty").Should().HaveCount(6);
        _world.Calls("ItemPropertyCustom").Select(call => ((ItemPropertyType)call.Arguments[0]!, (int)call.Arguments[1]!, (int)call.Arguments[2]!))
            .Should().Equal(
                (ItemPropertyType.NPCLevel, -1, 25),
                (ItemPropertyType.NPCHP, -1, 46),
                (ItemPropertyType.Stamina, -1, 7),
                (ItemPropertyType.Resistance, (int)ResistanceType.Fire, 1005),
                (ItemPropertyType.NPCSkill, (int)SkillType.Armor, 2),
                (ItemPropertyType.NPCSkill, (int)SkillType.Rifle, 4));
        _world.ResistanceCalls.Calls.Single().Arguments.Should().Equal(5);
    }

    [Test]
    public void SpawnDroid_GreetsInThePersonalityAndHealsAfterFourSeconds()
    {
        ConfigureController();

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.Calls("ApplyEffectToObject").Should().BeEmpty("the heal waits for its delay");

        _world.RunDeferred();

        _world.Calls("DelayCommand").Should().ContainSingle().Which.Arguments[0].Should().Be(4f);
        _world.Spoken().Should().ContainSingle().Which.Should().NotBeNullOrWhiteSpace();
        _world.Calls("ApplyEffectToObject").Should().ContainSingle().Which.Arguments[2].Should().Be(_world.Droid);
        _world.Calls("EffectHeal").Single().Arguments[0].Should().Be(120);
    }

    [Test]
    public void SpawnDroid_UsesTheSavedAppearancePartsAndTheDefaultsForTheRest()
    {
        ConfigureController();
        var saved = Saved();
        saved.AppearanceParts[CreaturePart.Head] = 55;
        saved.AppearanceParts[CreaturePart.LeftFoot] = 66;
        saved.TintOverrides["TINT_A"] = 9;
        saved.TintOverrides["TINT_B"] = 0;
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        var parts = _world.Calls("SetCreatureBodyPart").ToDictionary(call => (CreaturePart)call.Arguments[0]!, call => (int)call.Arguments[1]!);
        parts.Should().HaveCount(16);
        parts[CreaturePart.Head].Should().Be(55);
        parts[CreaturePart.LeftFoot].Should().Be(66);
        parts[CreaturePart.Neck].Should().Be(2);
        parts[CreaturePart.Torso].Should().Be(3);
        parts[CreaturePart.RightHand].Should().Be(7);
        parts[CreaturePart.LeftShin].Should().Be(15);
        _world.Locals.Int(_world.Droid, "TINT_A").Should().Be(9);
        _world.Locals.Has(_world.Droid, "TINT_B").Should().BeFalse();
    }

    [Test]
    public void SpawnDroid_RecordsThePortraitAndSoundsetTheFirstTimeAndAppliesThemAfterwards()
    {
        ConfigureController();

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.Calls("SetPortraitId").Should().BeEmpty();
        _world.Calls("SetSoundset").Should().BeEmpty();
        Saved().PortraitId.Should().Be(77);
        Saved().SoundSetId.Should().Be(88);

        var saved = Saved();
        saved.PortraitId = 5;
        saved.SoundSetId = 6;
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);
        _world.Locals.ClearCalls();

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.Calls("SetPortraitId").Single().Arguments[1].Should().Be(5);
        _world.Calls("SetSoundset").Single().Arguments[1].Should().Be(6);
    }

    [Test]
    public void SpawnDroid_FallsBackToTheDefaultNameWhenTheControllerHasNone()
    {
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.Tier, 1);

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.Calls("SetName").Single().Arguments[1].Should().Be("Droid");
    }

    private (string Rifle, string Medpac) SaveLoadout(ConstructedDroid saved)
    {
        var rifle = _world.Blob("oph_rifle", BaseItem.Rifle);
        var medpac = _world.Blob("medpac", BaseItem.Potions);
        saved.EquippedItems[InventorySlot.RightHand] = rifle;
        saved.Inventory["medpac-id"] = medpac;
        return (rifle, medpac);
    }

    [Test]
    public void SpawnDroid_EquipsTheSavedGearAndCarriesTheSavedItems()
    {
        ConfigureController();
        var saved = Saved();
        SaveLoadout(saved);
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        var droid = _world.Droid;
        var rifle = _world.InSlot(droid, InventorySlot.RightHand);
        _world.ResRefOf(rifle).Should().Be("oph_rifle");
        _world.PossessorOf(rifle).Should().Be(droid);
        _world.Inventory(droid).Select(_world.ResRefOf).Should().Equal("medpac");
        _world.Calls("SetDroppableFlag").Select(call => (bool)call.Arguments[1]!).Should().AllSatisfy(flag => flag.Should().BeFalse());
        Saved().EquippedItems.Should().ContainKey(InventorySlot.RightHand);
        Saved().Inventory.Should().HaveCount(1);
        _world.Locals.String(rifle, "DROID_ITEM_ID").Should().NotBeNullOrWhiteSpace();
    }

    [Test]
    public void SpawnDroid_ReturnsStoredContainersAndPendingReturnsToThePlayer()
    {
        ConfigureController();
        var saved = Saved();
        saved.Inventory["bag"] = _world.Blob("bag", BaseItem.MiscSmall, container: true);
        saved.Inventory["DROID_RETURN_ITEM:abc"] = _world.Blob("ration", BaseItem.MiscSmall);
        saved.Inventory["unreadable"] = "not an item";
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.Inventory(DroidWorld.Player).Select(_world.ResRefOf).Should().BeEquivalentTo("bag", "ration");
        _world.Inventory(_world.Droid).Should().BeEmpty();
        Saved().Inventory.Should().BeEmpty();
        _world.Calls("SetDroppableFlag").Select(call => (bool)call.Arguments[1]!).Should().Contain(true);
    }

    [Test]
    public void SpawnDroid_KeepsAnItemItCannotHandBackUnderAReturnKeyAndTellsThePlayer()
    {
        ConfigureController();
        _world.MoveToFails = true;
        var saved = Saved();
        saved.Inventory["bag"] = _world.Blob("bag", BaseItem.MiscSmall, container: true);
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        Saved().Inventory.Keys.Should().ContainSingle().Which.Should().StartWith("DROID_RETURN_ITEM:");
        _world.Messages().Should().Contain("Make room in your inventory and summon your droid again to recover its returned items.");
        _world.Inventory(DroidWorld.Player).Should().BeEmpty();
    }

    [Test]
    public void SpawnDroid_KeepsAnItemTheDroidCannotTakeUnderARetryKeyAndRetriesItNextTime()
    {
        ConfigureController();
        var saved = Saved();
        var (rifle, medpac) = SaveLoadout(saved);
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, saved);
        _world.RefusedBlobs.Add(rifle);
        _world.RefusedBlobs.Add(medpac);

        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.Messages().Should().Contain("Some droid items could not be restored. They remain saved and will be retried on the next summon.");
        _world.InSlot(_world.Droid, InventorySlot.RightHand).Should().Be(Invalid);
        var kept = Saved().Inventory;
        kept.Keys.Should().HaveCount(2).And.OnlyContain(key => key.StartsWith("DROID_RESTORE_ITEM:"));
        kept.Keys.Should().Contain(key => key.StartsWith("DROID_RESTORE_ITEM:" + (int)InventorySlot.RightHand + ":"));
        kept.Keys.Should().Contain(key => key.StartsWith("DROID_RESTORE_ITEM:" + (int)InventorySlot.Invalid + ":"));

        _world.RefusedBlobs.Clear();
        _world.Locals.ClearCalls();
        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);

        _world.ResRefOf(_world.InSlot(_world.Droid, InventorySlot.RightHand)).Should().Be("oph_rifle");
        _world.Inventory(_world.Droid).Select(_world.ResRefOf).Should().Equal("medpac");
        Saved().Inventory.Keys.Should().NotContain(key => key.StartsWith("DROID_RESTORE_ITEM:"));
    }
}
