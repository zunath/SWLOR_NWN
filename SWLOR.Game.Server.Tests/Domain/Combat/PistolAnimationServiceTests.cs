using System.IO;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;
using static SWLOR.NWN.API.NWScript.NWScript;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The explicit throw port Foundation owns, which the pistol animation service answers (the pistol animation remap folded into
/// it), and the named animation service the service registers with.
/// </summary>
[TestFixture]
public class PistolAnimationServiceTests
{
    private const uint Creature = 10;
    private const string RemapActive = "PISTOL_ANIM_REMAP_ACTIVE";
    private const string SuspendCount = "PISTOL_ANIM_THROW_SUSPEND_COUNT";

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private LocalVariables _locals = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _scope = NWScriptRuntime.Override(_engine);
        _locals = new LocalVariables(_engine);
        _engine.SetReturnHandler("GetIsObjectValid", arguments => (uint)arguments[0]! == Creature);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    // The service with its services forwarded to the installed container, as the static remap reached them.
    private static PistolAnimationService Service() =>
        new(FacadeForwarder.For<IItemService>(), FacadeForwarder.For<INamedAnimationService>(),
            FacadeForwarder.For<ITwinPistolEquipmentService>(), FacadeForwarder.For<ICombatPairedRangedPresentationService>());

    [Test]
    public void The_service_is_registered_for_its_port_and_takes_no_services()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        var registration = services.Single(descriptor => descriptor.ServiceType == typeof(IPistolAnimationService));

        registration.ImplementationType.Should().Be(typeof(PistolAnimationService));
        registration.Lifetime.Should().Be(ServiceLifetime.Singleton);
        // The remap folded in, so the service takes the four services the remap read; the named animation service is one of
        // them, and the service reaches it with itself at module cache instead of the named animation service taking the port.
        typeof(PistolAnimationService).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(IItemService), typeof(INamedAnimationService),
                typeof(ITwinPistolEquipmentService), typeof(ICombatPairedRangedPresentationService));
    }

    [Test]
    public void The_service_registers_itself_as_the_explicit_throw_play_on_every_module_cache()
    {
        var method = typeof(PistolAnimationService).GetMethod(nameof(PistolAnimationService.RegisterExplicitThrowAnimation))!;
        method.GetCustomAttributes<SWLOR.Game.Server.Core.NWNEventHandler>().Select(attribute => attribute.Script)
            .Should().Equal(ScriptName.OnModuleCacheBefore);
        method.GetCustomAttribute<SWLOR.Game.Server.Core.BootPhaseAttribute>()!.Reload.Should().Be(SWLOR.Game.Server.Core.BootReload.Rerun,
            "a hot reload builds a new named animation service, which needs the port again");

        var calls = new List<string>();
        var named = ScriptedService.Create<INamedAnimationService>(calls);
        var service = new PistolAnimationService(FacadeForwarder.For<IItemService>(), named,
            FacadeForwarder.For<ITwinPistolEquipmentService>(), FacadeForwarder.For<ICombatPairedRangedPresentationService>());
        service.RegisterExplicitThrowAnimation();

        calls.Should().ContainSingle().Which.Should().StartWith(nameof(INamedAnimationService.RegisterExplicitThrowAnimation));
    }

    [Test]
    public void The_foundation_port_is_the_same_instance_as_the_service()
    {
        // The service takes four services, so the whole container builds it.
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        provider.GetRequiredService<IExplicitThrowAnimation>().Should().BeOfType<PistolAnimationService>()
            .And.BeSameAs(provider.GetRequiredService<IPistolAnimationService>());
    }

    [Test]
    public void Only_the_pistol_animation_service_implements_the_port()
    {
        typeof(PistolAnimationService).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IExplicitThrowAnimation).IsAssignableFrom(type))
            .Select(type => type.Name)
            .Should().Equal(nameof(PistolAnimationService));
    }

    [Test]
    public void The_port_is_one_play_with_the_named_arguments_the_native_preview_passes()
    {
        var method = typeof(IExplicitThrowAnimation).GetMethods().Should().ContainSingle().Subject;

        method.Name.Should().Be(nameof(IExplicitThrowAnimation.PlayAnimationPreservingExplicitThrow));
        method.GetParameters().Select(parameter => parameter.Name).Should().Equal(
            "creature", "animation", "speed", "durationSeconds", "immediate", "releaseAuthoredPose");
        typeof(IPistolAnimationService).GetInterfaces().Should().Equal(typeof(IExplicitThrowAnimation));
        // The remap folded in: the service adds the remap's members to the port; its play with the port's arguments is the
        // port's own member.
        typeof(IPistolAnimationService).GetMethods().Select(member => member.Name).Distinct().Should().BeEquivalentTo(
            nameof(IPistolAnimationService.SynchronizeOnLogin), nameof(IPistolAnimationService.ShouldUseFormerPistolAttackAnimation),
            nameof(IPistolAnimationService.ShouldPlayRemappedPistolShotSound), nameof(IPistolAnimationService.PlayAnimationPreservingExplicitThrow),
            nameof(IPistolAnimationService.PlayAnimationWithTemporaryReplacementPreservingExplicitThrow));
    }

    [Test]
    public void The_constructor_makes_no_engine_call()
    {
        _engine.ClearCalls();

        _ = Service();

        _engine.Calls.Should().BeEmpty();
    }

    [Test]
    public void An_immediate_throw_suspends_the_remap_and_plays_at_once_like_the_static_class()
    {
        SetLocalBool(Creature, RemapActive, true);

        Service().PlayAnimationPreservingExplicitThrow(
            Creature, Animation.ThrowGrenade, 1.5f, 2f, immediate: true, releaseAuthoredPose: false);

        _engine.CallsTo("ReplaceObjectAnimation").Should().ContainSingle(call =>
            (uint)call.Arguments[0]! == Creature && (string)call.Arguments[1]! == "throwr");
        _engine.CallsTo("PlayAnimation").Should().ContainSingle()
            .Which.Arguments.Take(3).Should().Equal(Animation.ThrowGrenade, 1.5f, 2f);
        _engine.CallsTo("ActionPlayAnimation").Should().BeEmpty();
        _locals.Int(Creature, SuspendCount).Should().Be(1);
        _engine.CallsTo("DelayCommand").Should().ContainSingle("the remap comes back after the throw")
            .Which.Arguments[0].Should().Be(2f);
    }

    [Test]
    public void A_queued_play_goes_through_the_action_queue_and_leaves_an_idle_remap_alone()
    {
        Service().PlayAnimationPreservingExplicitThrow(
            Creature, Animation.ThrowGrenade, 1f, 0.5f, immediate: false, releaseAuthoredPose: true);

        _engine.CallsTo("ActionPlayAnimation").Should().ContainSingle()
            .Which.Arguments.Take(3).Should().Equal(Animation.ThrowGrenade, 1f, 0.5f);
        _engine.CallsTo("PlayAnimation").Should().BeEmpty();
        _engine.CallsTo("ReplaceObjectAnimation").Should().BeEmpty("no remap was active, so none is suspended");
        _engine.CallsTo("DelayCommand").Should().BeEmpty();
    }

    [Test]
    public void The_named_animation_service_takes_the_port_and_names_no_remap()
    {
        // The port comes in through the registration the pistol animation service makes at module cache: the pistol service
        // takes the named animation service, so the named animation service cannot take the pistol service by its constructor.
        typeof(NamedAnimationService).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
        typeof(NamedAnimationService).GetMethod(nameof(NamedAnimationService.RegisterExplicitThrowAnimation))!.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(IExplicitThrowAnimation));

        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "SWLOR.Game.Server", "Domain", "Foundation", "NamedAnimationService.cs"));
        source.Should().NotContain("PistolAnimationRemap").And.NotContain("Domain.Combat");
    }

    [Test]
    public void The_remap_lives_in_combat_with_its_five_handlers()
    {
        // The remap folded into the pistol animation service; its five handlers are instance members of the service, beside the
        // module cache handler that registers the port.
        typeof(PistolAnimationService).Namespace.Should().Be("SWLOR.Game.Server.Domain.Combat");
        var server = Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server");
        File.Exists(Path.Combine(server, "Domain", "Combat", nameof(PistolAnimationService) + ".cs")).Should().BeTrue();
        File.Exists(Path.Combine(server, "Domain", "Combat", "PistolAnimationRemap.cs")).Should().BeFalse();
        File.Exists(Path.Combine(server, "Feature", "PistolAnimationRemap.cs")).Should().BeFalse();
        typeof(PistolAnimationService).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttributes<SWLOR.Game.Server.Core.NWNEventHandler>().Any())
            .Select(method => method.Name)
            .Should().BeEquivalentTo(nameof(PistolAnimationService.OnCreatureSpawn), nameof(PistolAnimationService.OnPlayerRespawn),
                nameof(PistolAnimationService.OnItemEquip), nameof(PistolAnimationService.OnItemUnequip),
                nameof(PistolAnimationService.OnWeaponProjectileCreated), nameof(PistolAnimationService.RegisterExplicitThrowAnimation));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
