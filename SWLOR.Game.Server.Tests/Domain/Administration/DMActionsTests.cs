using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Administration;

/// <summary>What <see cref="DMActions"/> does to a creature or placeable a DM spawns, and the DM commands it blocks or redirects.</summary>
[TestFixture]
public class DMActionsTests
{
    private const uint Dm = 11;
    private const uint Creature = 12;
    private const uint Placeable = 13;
    private const uint Target = 14;
    private const uint Master = 15;
    private const string TargetId = "target-uuid";

    private FakeNWScript _engine = null!;
    private FakeEventsPlugin _events = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _eventsScope = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _events = new FakeEventsPlugin();
        _engineScope = NWScriptRuntime.Override(_engine);
        _eventsScope = EventsPluginRuntime.Override(_events);
        _engine.SetReturnHandler("OBJECT_SELF", _ => Dm);
        _engine.SetReturnHandler("GetName", args => "name" + args[0]);
        _engine.SetReturnHandler("GetObjectUUID", args => (uint)args[0]! == Target ? TargetId : "uuid" + args[0]);
    }

    [TearDown]
    public void TearDown()
    {
        _eventsScope.Dispose();
        _engineScope.Dispose();
    }

    [Test]
    public void MakeInventoryUndroppable_marks_every_item_of_the_creature()
    {
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is 101 or 102);
        _engine.SetReturn("GetFirstItemInInventory", 101u);
        _engine.SetReturnSequence("GetNextItemInInventory", 102u, 0x7F000000u);

        DMActions.MakeInventoryUndroppable(Creature);

        _engine.CallsTo("SetDroppableFlag").Select(call => (call.Arguments[0], call.Arguments[1])).Should()
            .Equal((101u, false), (102u, false));
    }

    [Test]
    public void MarkDMSpawnedPlaceable_records_the_spawning_dm_on_the_placeable()
    {
        DMActions.MarkDMSpawnedPlaceable(Dm, Placeable);

        _engine.CallsTo("SetLocalInt").Should().ContainSingle().Which.Arguments.Should().Equal(Placeable, "DM_SPAWNED_PLACEABLE", 1);
        _engine.CallsTo("SetLocalString").Select(call => (call.Arguments[0], call.Arguments[1], call.Arguments[2])).Should().Equal(
            (Placeable, "DM_SPAWNED_BY", "uuid" + Dm), (Placeable, "DM_SPAWNED_BY_NAME", "name" + Dm));
    }

    [Test]
    public void A_spawned_creature_has_its_inventory_made_undroppable()
    {
        SpawnEvent(Creature, ObjectType.Creature, InternalObjectType.Creature);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! == 101);
        _engine.SetReturn("GetFirstItemInInventory", 101u);
        _engine.SetReturn("GetNextItemInInventory", 0x7F000000u);

        DMActions.OnDMSpawnObject();

        _engine.CallsTo("SetDroppableFlag").Should().ContainSingle().Which.Arguments.Should().Equal(101u, false);
        _engine.CallsTo("SetLocalInt").Should().BeEmpty("a creature is not tracked as a spawned placeable");
    }

    [Test]
    public void A_spawned_placeable_is_recorded_against_the_dm_who_spawned_it()
    {
        SpawnEvent(Placeable, ObjectType.Placeable, InternalObjectType.Placeable);

        DMActions.OnDMSpawnObject();

        _engine.CallsTo("SetLocalString").Select(call => (call.Arguments[0], call.Arguments[1], call.Arguments[2])).Should().Contain(
            (Placeable, "DM_SPAWNED_BY", "uuid" + Dm));
        _engine.CallsTo("SetDroppableFlag").Should().BeEmpty();
    }

    [Test]
    public void A_placeable_spawned_by_a_possessed_creature_is_recorded_against_its_dm()
    {
        SpawnEvent(Placeable, ObjectType.Placeable, InternalObjectType.Placeable);
        _engine.SetReturnHandler("GetIsDMPossessed", args => (uint)args[0]! == Dm);
        _engine.SetReturnHandler("GetMaster", _ => Master);

        DMActions.OnDMSpawnObject();

        _engine.CallsTo("SetLocalString").Select(call => (call.Arguments[0], call.Arguments[1], call.Arguments[2])).Should().Contain(
            (Placeable, "DM_SPAWNED_BY", "uuid" + Master));
    }

    [Test]
    public void A_spawned_placeable_of_another_engine_kind_is_not_recorded()
    {
        SpawnEvent(Placeable, ObjectType.Placeable, InternalObjectType.Door);

        DMActions.OnDMSpawnObject();

        _engine.CallsTo("SetLocalString").Should().BeEmpty();
    }

    [Test]
    public void The_vanilla_level_command_is_skipped_and_the_dm_pointed_at_giverpxp()
    {
        DMActions.DisableGiveLevel();

        _events.CallsTo("SkipEvent").Should().ContainSingle();
        _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Which.Arguments[0].Should().Be(Dm);
        _engine.CallsTo("SendMessageToPC").Single().Arguments[1]!.ToString().Should().Contain("/giverpxp");
    }

    [Test]
    public void The_teleport_all_command_is_skipped_and_the_dm_told()
    {
        DMActions.DisableTeleportAll();

        _events.CallsTo("SkipEvent").Should().ContainSingle();
        _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Which.Arguments[1].Should().Be(
            "The Teleport All command is permanently disabled and cannot be used.");
    }

    [Test]
    public void The_vanilla_xp_command_gives_a_player_roleplay_xp_and_tells_both_sides()
    {
        var db = new InMemoryDBService().With(new Player(TargetId) { UnallocatedXP = 5 });
        var gui = ScriptedProxy.Create<IGuiService>(out var guiCalls);
        guiCalls.On("PublishRefreshEvent", _ => null);
        using var facades = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IDBService>(db));
            services.Replace(ServiceDescriptor.Singleton(gui));
        });
        using var facadeScope = facades.Install();
        XpEvent("25");
        _engine.SetReturnHandler("GetIsPC", _ => true);
        _engine.SetReturnHandler("GetIsDM", _ => false);

        DMActions.GrantRPXPViaDMCommand();

        _events.CallsTo("SkipEvent").Should().ContainSingle();
        db.Get<Player>(TargetId).UnallocatedXP.Should().Be(30);
        _engine.CallsTo("SendMessageToPC").Select(call => (call.Arguments[0], call.Arguments[1])).Should().Equal(
            (Target, "A DM has awarded you with 25 roleplay XP."),
            (Dm, "You award name" + Target + " with 25 roleplay XP."));
        guiCalls.Calls.Should().ContainSingle(call => call.Member == "PublishRefreshEvent");
    }

    [Test]
    public void The_vanilla_xp_command_refuses_to_take_xp()
    {
        XpEvent("-5");

        DMActions.GrantRPXPViaDMCommand();

        _events.CallsTo("SkipEvent").Should().ContainSingle();
        _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Which.Arguments.Should().Equal(
            Dm, "The vanilla DM Take XP command is disabled. This command should not be used in SWLOR.");
    }

    [Test]
    public void The_vanilla_xp_command_only_targets_players()
    {
        XpEvent("25");
        _engine.SetReturnHandler("GetIsPC", _ => false);

        DMActions.GrantRPXPViaDMCommand();

        _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Which.Arguments.Should().Equal(
            Dm, "Only players may be targeted with this command.");
    }

    private void SpawnEvent(uint spawned, ObjectType type, InternalObjectType internalType)
    {
        _events.SetReturnHandler("GetEventData", args => args[0]!.ToString() switch
        {
            "OBJECT" => "spawned",
            "OBJECT_TYPE" => ((int)internalType).ToString(),
            _ => string.Empty
        });
        _engine.SetReturnHandler("StringToObject", _ => spawned);
        _engine.SetReturnHandler("GetObjectType", _ => type);
    }

    private void XpEvent(string amount)
    {
        _events.SetReturnHandler("GetEventData", args => args[0]!.ToString() switch
        {
            "OBJECT" => "target",
            "AMOUNT" => amount,
            _ => string.Empty
        });
        _engine.SetReturnHandler("StringToObject", _ => Target);
    }
}
