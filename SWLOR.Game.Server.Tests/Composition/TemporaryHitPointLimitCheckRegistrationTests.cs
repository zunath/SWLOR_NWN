using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Composition;

/// <summary>
/// The status effects reach the temporary hit point limit check through a registration the temporary hit point service makes from a boot
/// handler: that service reads the status effects, so the status effects cannot take it through a constructor. A reload builds a new
/// container and runs the rerun handlers again, so each container's status effects hold the check after its own handler has run and not
/// before.
/// </summary>
[TestFixture]
public class TemporaryHitPointLimitCheckRegistrationTests
{
    private const uint Creature = 61290;

    private static object? Registered(FacadeContainer container) =>
        typeof(StatusEffectService).GetField("_temporaryHitPointLimitCheck", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(container.Get<IStatusEffectService>());

    private static void RunTheBootHandler(FacadeContainer container) =>
        ((TemporaryHitPointEffectsService)container.Get<ITemporaryHitPointEffectsService>()).RegisterLimitCheck();

    [Test]
    public void The_limit_check_is_registered_by_the_boot_handler_of_the_temporary_hit_point_service()
    {
        using var container = new FacadeContainer();
        Registered(container).Should().BeNull("no handler has run");

        RunTheBootHandler(container);

        Registered(container).Should().BeSameAs(container.Get<ITemporaryHitPointEffectsService>());
    }

    [Test]
    public void A_new_container_after_a_reload_registers_again_into_its_own_status_effects()
    {
        using var first = new FacadeContainer();
        RunTheBootHandler(first);
        using var reloaded = new FacadeContainer();

        reloaded.Get<IStatusEffectService>().Should().NotBeSameAs(first.Get<IStatusEffectService>());
        Registered(reloaded).Should().BeNull("the reloaded generation starts with no check");

        RunTheBootHandler(reloaded);

        Registered(reloaded).Should().BeSameAs(reloaded.Get<ITemporaryHitPointEffectsService>());
        Registered(first).Should().BeSameAs(first.Get<ITemporaryHitPointEffectsService>());
    }

    [Test]
    public void The_registration_runs_at_module_cache_before_and_again_on_every_reload()
    {
        var handler = typeof(TemporaryHitPointEffectsService).GetMethod(nameof(TemporaryHitPointEffectsService.RegisterLimitCheck))!;

        handler.GetCustomAttributes<NWNEventHandler>().Select(attribute => attribute.Script).Should().Equal(ScriptName.OnModuleCacheBefore);
        handler.GetCustomAttribute<BootPhaseAttribute>()!.Reload.Should().Be(BootReload.Rerun);
    }

    [Test]
    public void A_vitality_change_asks_the_registered_check_which_stops_at_an_invalid_creature()
    {
        using var container = new FacadeContainer();
        using var installed = container.Install();
        var engine = new FakeNWScript();
        using var engineScope = NWScriptRuntime.Override(engine);
        RunTheBootHandler(container);
        var vitality = new ProbeEffect();
        vitality.StatGroup.Abilities[AbilityType.Vitality] = 2;

        container.Get<IStatusEffectService>().ScheduleTemporaryHitPointLimitCheckForVitality(Creature, vitality);

        engine.CallsTo("GetIsObjectValid").Should().ContainSingle().Which.Arguments[0].Should().Be(Creature);
        engine.CallsTo("AssignCommand").Should().BeEmpty();
    }
}
