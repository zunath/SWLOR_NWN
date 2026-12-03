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
/// Unit tests of the droid despawn part: the player exit, the removal from the party or entry into space, and the droid's death. They run on the
/// world of <see cref="DroidWorldTestBase"/>, where <c>_service.Despawn</c> is the real <see cref="DroidDespawnService"/> over the stay-part
/// and the recording stand-ins for the companion control, the recast and the windows.
/// </summary>
[TestFixture]
public class DroidDespawnServiceTests : DroidWorldTestBase
{
    // ---- despawning

    [Test]
    public void OnPlayerExit_DismissesTheDroidSavesItAndStartsTheRecast()
    {
        var droid = SpawnConfigured();
        var bag = _world.GiveItem(droid, "bag", BaseItem.MiscSmall, container: true);
        _world.OpenWindows = true;
        _world.Engine.SetReturn("GetExitingObject", DroidWorld.Player);

        _service.Despawn.OnPlayerExit();

        _world.CompanionCalls.Calls.Should().ContainSingle(call => call.Member == "Clear").Which.Arguments.Should().Equal(droid);
        _world.PossessorOf(bag).Should().Be(DroidWorld.Player, "a container the droid cannot keep goes back to the player");
        _world.Calls("DestroyObject").Should().Contain(call => (uint)call.Arguments[0]! == droid && (float)call.Arguments[1]! == 0.1f);
        _world.Calls("SetItemCursedFlag").Single().Arguments.Should().Equal(DroidWorld.Controller, false);
        _world.Locals.Has(DroidWorld.Player, "ACTIVE_DROID").Should().BeFalse();
        _world.Locals.Has(DroidWorld.Player, "ACTIVE_DROID_ITEM").Should().BeFalse();
        _world.Locals.Has(droid, "ACTIVE_DROID_ITEM").Should().BeFalse();
        _world.RecastCalls.Calls.Single().Arguments.Should().Equal(DroidWorld.Player, RecastGroup.DroidController, 1800f);
        _world.GuiCalls.Calls.Should().Contain(call => call.Member == "CloseWindow" && (GuiWindowType)call.Arguments[1]! == GuiWindowType.AppearanceEditor);
        _world.RunDeferred();
        _world.Spoken().Should().ContainSingle();
    }

    [Test]
    public void OnPlayerExit_DuringAPlannedRestart_DismissesTheDroidWithoutTheRecastDelay()
    {
        var droid = SpawnConfigured();
        _service.Restart.IsRestarting = true;
        _world.Engine.SetReturn("GetExitingObject", DroidWorld.Player);

        _service.Despawn.OnPlayerExit();

        _world.Calls("DestroyObject").Should().Contain(call => (uint)call.Arguments[0]! == droid, "the droid is still dismissed");
        _world.RecastCalls.Calls.Should().BeEmpty("being booted by a restart is not the player leaving, so the controller is not put on recast");
    }

    [Test]
    public void RemoveAssociate_DismissesTheDroidOfThePlayerWhoLeftItsParty()
    {
        var droid = SpawnConfigured();
        Self(DroidWorld.Player);

        _service.Despawn.RemoveAssociate();

        _world.Calls("DestroyObject").Should().Contain(call => (uint)call.Arguments[0]! == droid);
        _world.RecastCalls.Calls.Should().ContainSingle();
    }

    [Test]
    public void RemoveAssociate_WithoutADroid_DoesNothing()
    {
        Self(DroidWorld.Player);

        _service.Despawn.RemoveAssociate();

        _world.Calls("DestroyObject").Should().BeEmpty();
        _world.RecastCalls.Calls.Should().BeEmpty();
    }

    [Test]
    public void RemovingTheDroidWhenARejectedItemCannotMove_SavesItUnderAReturnKey()
    {
        var droid = SpawnConfigured();
        _world.GiveItem(droid, "bag", BaseItem.MiscSmall, container: true);
        _world.MoveToFails = true;
        Self(DroidWorld.Player);

        _service.Despawn.RemoveAssociate();

        Saved().Inventory.Keys.Should().ContainSingle().Which.Should().StartWith("DROID_RETURN_ITEM:");
    }

    // ---- death

    [Test]
    public void DroidOnDeath_ClearsTheDroidSpeaksItsDeathPhraseAndStartsTheRecast()
    {
        var droid = SpawnConfigured();
        Self(droid);

        _service.Despawn.DroidOnDeath();

        _world.CompanionCalls.Calls.Should().ContainSingle(call => call.Member == "Clear");
        _world.Calls("ExecuteScript").Should().ContainSingle().Which.Arguments.Should().Equal("x2_hen_death", droid);
        _world.Spoken().Should().ContainSingle().Which.Should().NotBeNullOrWhiteSpace();
        _world.RecastCalls.Calls.Single().Arguments.Should().Equal(DroidWorld.Player, RecastGroup.DroidController, 1800f);
        _world.Locals.Has(DroidWorld.Player, "ACTIVE_DROID").Should().BeFalse();
    }
}
