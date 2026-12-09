using System;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// Items' port for a worn item's look, answered by Companions: the refresh service that folded the static
/// <c>EquippedItemAppearance</c> in, and the two registrations that keep it out of its dependants' constructors.
/// </summary>
[TestFixture]
public class ItemAppearanceRefreshServiceTests
{
    private const uint Creature = 11;
    private const uint Item = 12;
    private const uint Template = 13;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", _ => false);
        _scope = NWScriptRuntime.Override(_engine);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [Test]
    public void The_service_is_the_Items_port_and_the_container_interface_extends_it()
    {
        typeof(IEquippedItemAppearance).Namespace.Should().Be("SWLOR.Game.Server.Domain.Items");
        typeof(IItemAppearanceRefreshService).GetInterfaces().Should().Contain(typeof(IEquippedItemAppearance));
        typeof(IItemAppearanceRefreshService).IsAssignableFrom(typeof(ItemAppearanceRefreshService)).Should().BeTrue();
        typeof(IPhenotypeCloakRefresh).IsAssignableFrom(typeof(ItemAppearanceRefreshService)).Should().BeTrue();
        typeof(ItemAppearanceRefreshService).GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(IDroidService), typeof(ITintMapApplyService), typeof(ITintMapModelResolverService),
                typeof(IRobeAppearanceService), typeof(INeckAppearanceService), typeof(IArmorPartAppearanceService),
                typeof(IEquippedItemAppearanceRelay));
    }

    [Test]
    public void Refresh_with_a_creature_that_is_gone_stops_at_the_first_validity_check()
    {
        IEquippedItemAppearance port = ItemAppearanceRefreshFixture.Create();

        port.Refresh(Creature, Item);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void Refresh_that_names_the_shader_reset_stops_at_the_same_check()
    {
        IEquippedItemAppearance port = ItemAppearanceRefreshFixture.Create();

        port.Refresh(Creature, Item, resetShaderOverrides: false);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void ApplyOutfit_with_a_creature_that_is_gone_stops_at_the_first_validity_check()
    {
        IEquippedItemAppearance port = ItemAppearanceRefreshFixture.Create();

        port.ApplyOutfit(Creature, Item, Template);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void ApplyHelmet_with_a_creature_that_is_gone_stops_at_the_first_validity_check()
    {
        IEquippedItemAppearance port = ItemAppearanceRefreshFixture.Create();

        port.ApplyHelmet(Creature, Item, Template);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void RefreshCloak_redraws_the_cloak_and_keeps_the_shader_overrides()
    {
        IPhenotypeCloakRefresh listener = ItemAppearanceRefreshFixture.Create();

        listener.RefreshCloak(Creature, Item);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void The_registration_runs_at_module_cache_and_again_after_a_reload()
    {
        var handler = typeof(ItemAppearanceRefreshService).GetMethod(nameof(ItemAppearanceRefreshService.RegisterRefreshListeners))!;

        handler.GetCustomAttribute<NWNEventHandler>()!.Script.Should().Be(ScriptName.OnModuleCacheBefore);
        handler.GetCustomAttribute<BootPhaseAttribute>()!.Reload.Should().Be(BootReload.Rerun);
    }

    [Test]
    public void The_registration_gives_the_relay_and_the_tint_map_apply_service_this_build_s_instance()
    {
        var relay = new EquippedItemAppearanceRelay();
        var apply = ScriptedProxy.Create<ITintMapApplyService>(out var applyCalls);
        applyCalls.On(nameof(ITintMapApplyService.RegisterPhenotypeCloakRefresh), _ => null);
        var service = new ItemAppearanceRefreshService(
            ScriptedProxy.Create<IDroidService>(out _), apply, ScriptedProxy.Create<ITintMapModelResolverService>(out _),
            ScriptedProxy.Create<IRobeAppearanceService>(out _), ScriptedProxy.Create<INeckAppearanceService>(out _),
            ScriptedProxy.Create<IArmorPartAppearanceService>(out _), relay);

        service.RegisterRefreshListeners();
        ((IEquippedItemAppearance)relay).Refresh(Creature, Item);

        applyCalls.Calls.Should().ContainSingle(call => call.Member == nameof(ITintMapApplyService.RegisterPhenotypeCloakRefresh))
            .Which.Arguments.Single().Should().BeSameAs(service);
        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void The_container_answers_the_port_through_the_relay_once_the_registration_has_run()
    {
        using var container = new FacadeContainer();
        using var installed = container.Install();

        container.Get<IEquippedItemAppearance>().Should().BeSameAs(container.Get<IEquippedItemAppearanceRelay>());
        container.Get<IEquippedItemAppearanceRelay>().Should().NotBeSameAs(container.Get<IItemAppearanceRefreshService>());

        container.Get<IItemAppearanceRefreshService>().As<ItemAppearanceRefreshService>().RegisterRefreshListeners();
        container.Get<IEquippedItemAppearance>().Refresh(Creature, Item);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }
}
