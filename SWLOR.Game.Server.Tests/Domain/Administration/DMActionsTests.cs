using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Administration;

/// <summary>What <see cref="DMActions"/> does to a creature or placeable a DM spawns.</summary>
[TestFixture]
public class DMActionsTests
{
    private const uint Dm = 11;
    private const uint Creature = 12;
    private const uint Placeable = 13;

    [Test]
    public void MakeInventoryUndroppable_marks_every_item_of_the_creature()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is 101 or 102);
        engine.SetReturn("GetFirstItemInInventory", 101u);
        engine.SetReturnSequence("GetNextItemInInventory", 102u, 0x7F000000u);
        using var engineScope = NWScriptRuntime.Override(engine);

        DMActions.MakeInventoryUndroppable(Creature);

        engine.CallsTo("SetDroppableFlag").Select(call => (call.Arguments[0], call.Arguments[1])).Should()
            .Equal((101u, false), (102u, false));
    }

    [Test]
    public void MarkDMSpawnedPlaceable_records_the_spawning_dm_on_the_placeable()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetObjectUUID", _ => "dm-uuid");
        engine.SetReturnHandler("GetName", _ => "Game Master");
        using var engineScope = NWScriptRuntime.Override(engine);

        DMActions.MarkDMSpawnedPlaceable(Dm, Placeable);

        engine.CallsTo("SetLocalInt").Should().ContainSingle().Which.Arguments.Should().Equal(Placeable, "DM_SPAWNED_PLACEABLE", 1);
        engine.CallsTo("SetLocalString").Select(call => (call.Arguments[0], call.Arguments[1], call.Arguments[2])).Should().Equal(
            (Placeable, "DM_SPAWNED_BY", "dm-uuid"), (Placeable, "DM_SPAWNED_BY_NAME", "Game Master"));
    }
}
