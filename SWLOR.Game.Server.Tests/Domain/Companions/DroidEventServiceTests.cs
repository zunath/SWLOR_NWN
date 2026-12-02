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
/// Unit tests of the droid event part: the assembly terminal, the appearance edit and the eleven droid scripts. They run on the world of
/// <see cref="DroidWorldTestBase"/>, where <c>_service.Events</c> is the real <see cref="DroidEventService"/> over the stay-part and the recording
/// stand-ins for the companion control, the stat service, the status effects and the windows.
/// </summary>
[TestFixture]
public class DroidEventServiceTests : DroidWorldTestBase
{
    // ---- the assembly terminal handler

    [Test]
    public void UseDroidAssemblyTerminal_OpensTheWindowForAPlayerButNotForADMOrACreature()
    {
        const uint terminal = 15;
        Self(terminal);
        _world.Engine.SetReturn("GetLastUsedBy", DroidWorld.Player);

        _world.Engine.SetReturn("GetIsPC", false);
        _service.Events.UseDroidAssemblyTerminal();
        _world.GuiCalls.Calls.Should().NotContain(call => call.Member == "TogglePlayerWindow");

        _world.Engine.SetReturn("GetIsPC", true);
        _world.Engine.SetReturn("GetIsDM", true);
        _service.Events.UseDroidAssemblyTerminal();
        _world.GuiCalls.Calls.Should().NotContain(call => call.Member == "TogglePlayerWindow");

        _world.Engine.SetReturn("GetIsDM", false);
        _service.Events.UseDroidAssemblyTerminal();
        var toggle = _world.GuiCalls.Calls.Should().ContainSingle(call => call.Member == "TogglePlayerWindow").Subject;
        toggle.Arguments[0].Should().Be(DroidWorld.Player);
        toggle.Arguments[1].Should().Be(GuiWindowType.DroidAssembly);
        toggle.Arguments[3].Should().Be(terminal);
    }

    // ---- appearance

    [Test]
    public void EditDroidAppearance_SavesTheBodyPartsOfTheDroid()
    {
        var droid = SpawnConfigured();
        Self(droid);

        _service.Events.EditDroidAppearance();

        var parts = Saved().AppearanceParts;
        parts.Should().HaveCount(15).And.NotContainKey(CreaturePart.Neck);
        parts[CreaturePart.Head].Should().Be((int)CreaturePart.Head * 10 + 3);
        parts[CreaturePart.LeftFoot].Should().Be((int)CreaturePart.LeftFoot * 10 + 3);
    }

    [Test]
    public void EditDroidAppearance_IgnoresACreatureThatIsNotADroid()
    {
        SpawnConfigured();
        Self(_world.Create("goblin"));

        _service.Events.EditDroidAppearance();

        Saved().AppearanceParts.Should().BeEmpty();
    }

    // ---- the event handlers

    [Test]
    public void DroidOnBlocked_RunsTheStockHenchmanScript()
    {
        Self(_world.Create("pc_droid"));

        _service.Events.DroidOnBlocked();

        _world.Calls("ExecuteScript").Single().Arguments[0].Should().Be("x0_ch_hen_block");
    }

    [Test]
    public void DroidOnConversation_FallsBackToTheStockScriptWhenTheCompanionControlDoesNotHandleIt()
    {
        var droid = _world.CreateDroid();
        Self(droid);

        _world.HandlesConversation = true;
        _service.Events.DroidOnConversation();
        _world.Calls("ExecuteScript").Should().BeEmpty();

        _world.HandlesConversation = false;
        _service.Events.DroidOnConversation();
        _world.Calls("ExecuteScript").Single().Arguments[0].Should().Be("x0_ch_hen_conv");
    }

    [Test]
    public void TheCombatHandlers_PassTheThreatToTheCompanionControl()
    {
        var droid = _world.CreateDroid();
        var attacker = _world.Create("goblin");
        Self(droid);
        _world.Engine.SetReturn("GetLastDamager", attacker);
        _world.Engine.SetReturn("GetLastAttacker", attacker);
        _world.Engine.SetReturn("GetLastSpellCaster", attacker);

        _service.Events.DroidOnDamaged();
        _service.Events.DroidOnPhysicalAttacked();
        _world.Engine.SetReturn("GetLastSpellHarmful", false);
        _service.Events.DroidOnSpellCastAt();
        _world.Engine.SetReturn("GetLastSpellHarmful", true);
        _service.Events.DroidOnSpellCastAt();
        _service.Events.DroidOnEndCombatRound();
        _service.Events.DroidOnHeartbeat();

        var calls = _world.CompanionCalls.Calls;
        calls.Where(call => call.Member == "RegisterDefensiveThreat").Select(call => call.Arguments[1])
            .Should().Equal(attacker, attacker, attacker);
        calls.Should().Contain(call => call.Member == "ProcessCombatRound" && (uint)call.Arguments[0]! == droid);
        calls.Should().Contain(call => call.Member == "ProcessHeartbeat" && (uint)call.Arguments[0]! == droid);
        _world.StatCalls.Calls.Should().Contain(call => call.Member == "RestoreNPCStats" && (bool)call.Arguments[0]! == false);
    }

    [Test]
    public void DroidOnDisturbed_StoresAnAddedItemSavesARemovedOneAndRetaliatesForATheft()
    {
        var droid = SpawnConfigured();
        var thief = _world.Create("goblin");
        var item = _world.GiveItem(droid, "medpac", BaseItem.Potions);
        Self(droid);
        _world.Engine.SetReturn("GetInventoryDisturbItem", item);

        _world.Engine.SetReturn("GetInventoryDisturbType", DisturbType.Added);
        _service.Events.DroidOnDisturbed();
        Saved().Inventory.Should().HaveCount(1);

        _world.Locals.ClearCalls();
        _world.Engine.SetReturn("GetInventoryDisturbType", DisturbType.Removed);
        _service.Events.DroidOnDisturbed();
        _world.Calls("SetDroppableFlag").Single().Arguments.Should().Equal(item, true);
        _world.CompanionCalls.Calls.Should().NotContain(call => call.Member == "RegisterDefensiveThreat");

        _world.Engine.SetReturn("GetLastDisturbed", thief);
        _world.Engine.SetReturn("GetInventoryDisturbType", DisturbType.Stolen);
        _service.Events.DroidOnDisturbed();
        _world.CompanionCalls.Calls.Should().ContainSingle(call => call.Member == "RegisterDefensiveThreat")
            .Which.Arguments.Should().Equal(droid, thief);
    }

    [Test]
    public void DroidOnRested_RunsTheStockScriptStopsTheDroidAndAppliesTheRestEffect()
    {
        var droid = _world.CreateDroid();
        Self(droid);

        _service.Events.DroidOnRested();
        _world.RunDeferred();

        _world.Calls("ExecuteScript").Single().Arguments.Should().Equal("x0_ch_hen_rest", droid);
        _world.Calls("ClearAllActions").Should().HaveCount(1);
        var call = _world.StatusEffectCalls.Calls.Single(entry => entry.Member == "ApplyStatusEffect");
        call.Arguments[2].Should().Be(typeof(SWLOR.Game.Server.Feature.StatusEffectDefinition.RestStatusEffect));
        call.Arguments[0].Should().Be(droid);
        call.Arguments[1].Should().Be(droid);
    }

    [Test]
    public void DroidOnSpawn_MakesTheDroidDestroyableLoadsItsStatsAndInitializesTheCompanion()
    {
        var droid = _world.CreateDroid();
        Self(droid);

        _service.Events.DroidOnSpawn();
        _world.RunDeferred();

        _world.Calls("SetIsDestroyable").Single().Arguments.Take(3).Should().Equal(true, false, false);
        _world.StatCalls.Calls.Select(call => call.Member).Should().Equal("LoadNPCStats", "ApplyCreatureMovementRate");
        _world.CompanionCalls.Calls.Single().Arguments.Should().Equal(droid, true);
    }

    [Test]
    public void DroidOnUserDefined_RunsTheStockScript()
    {
        var droid = _world.CreateDroid();
        Self(droid);

        _service.Events.DroidOnUserDefined();

        _world.Calls("ExecuteScript").Single().Arguments.Should().Equal("x0_ch_hen_usrdef", droid);
    }
}
