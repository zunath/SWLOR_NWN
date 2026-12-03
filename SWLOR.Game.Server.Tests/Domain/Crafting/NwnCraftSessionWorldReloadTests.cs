using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// A character export the old build had scheduled when a hot reload activated a new build: the export was a
/// closure the reload dropped, and while its pending mark stays no later craft result reaches the character file.
/// </summary>
[TestFixture]
public class NwnCraftSessionWorldReloadTests
{
    private const uint Pending = 11;
    private const uint PendingDM = 12;
    private const uint Settled = 13;
    private const string PendingVariable = "CRAFT_PERSIST_PENDING";

    [Test]
    public void A_reload_makes_the_export_it_dropped_and_clears_the_mark_that_would_block_every_later_one()
    {
        Run(craft => craft.SessionWorld.ExportPendingCharacters(new[] { Pending, PendingDM, Settled }));
    }

    [Test]
    public void The_crafting_service_runs_the_reload_hook_on_the_world_it_owns()
    {
        Run(craft => craft.ExportPendingCharactersForReload(new[] { Pending, PendingDM, Settled }));
    }

    [Test]
    public void The_reload_hook_is_on_the_crafting_service_because_the_container_resolves_a_hook_owner_from_its_registrations()
    {
        var hooks = ReloadHooks.Discover(typeof(CraftService).Assembly, ReloadHookPhase.Resume)
            .Where(method => method.DeclaringType == typeof(CraftService) || method.DeclaringType == typeof(NwnCraftSessionWorld))
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}")
            .ToList();

        hooks.Should().Equal("CraftService.ExportPendingCharactersForReload");
    }

    private static void Run(Action<CraftService> reload)
    {
        var engine = new FakeNWScript();
        var locals = new LocalVariables(engine);
        using var scope = NWScriptRuntime.Override(engine);
        using var facades = new FacadeContainer();
        using var facadeScope = facades.Install();
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetIsDM", args => (uint)args[0]! == PendingDM);
        engine.SetLocalBool(Pending, PendingVariable, true);
        engine.SetLocalBool(PendingDM, PendingVariable, true);

        reload(CraftServices.Create());

        engine.CallsTo("ExportSingleCharacter").Select(call => (uint)call.Arguments[0]!).Should().Equal(new[] { Pending },
            "a DM has no character file, and a player with nothing pending is not exported");
        locals.Has(Pending, PendingVariable).Should().BeFalse();
        locals.Has(PendingDM, PendingVariable).Should().BeFalse();
    }
}
