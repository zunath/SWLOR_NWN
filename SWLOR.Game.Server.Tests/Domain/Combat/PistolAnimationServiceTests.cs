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
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;
using static SWLOR.NWN.API.NWScript.NWScript;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The explicit throw port Foundation owns, which the pistol animation service answers by forwarding to the static
/// <see cref="PistolAnimationRemap"/>, and the named animation service that takes it.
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

    [Test]
    public void The_service_is_registered_for_its_port_and_takes_no_services()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);

        var registration = services.Single(descriptor => descriptor.ServiceType == typeof(IPistolAnimationService));

        registration.ImplementationType.Should().Be(typeof(PistolAnimationService));
        registration.Lifetime.Should().Be(ServiceLifetime.Singleton);
        typeof(PistolAnimationService).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
    }

    [Test]
    public void The_foundation_port_is_the_same_instance_as_the_service()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        var wanted = new ServiceCollection();
        foreach (var descriptor in services.Where(descriptor =>
                     descriptor.ServiceType == typeof(IPistolAnimationService) ||
                     descriptor.ServiceType == typeof(IExplicitThrowAnimation)))
            ((ICollection<ServiceDescriptor>)wanted).Add(descriptor);
        using var provider = wanted.BuildServiceProvider();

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
        typeof(IPistolAnimationService).GetMethods().Should().BeEmpty("the service adds nothing to the port");
    }

    [Test]
    public void The_constructor_makes_no_engine_call()
    {
        _engine.ClearCalls();

        _ = new PistolAnimationService();

        _engine.Calls.Should().BeEmpty();
    }

    [Test]
    public void An_immediate_throw_suspends_the_remap_and_plays_at_once_like_the_static_class()
    {
        SetLocalBool(Creature, RemapActive, true);

        new PistolAnimationService().PlayAnimationPreservingExplicitThrow(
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
        new PistolAnimationService().PlayAnimationPreservingExplicitThrow(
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
        typeof(NamedAnimationService).GetConstructors().Should().ContainSingle().Which.GetParameters()
            .Select(parameter => parameter.ParameterType).Should().Equal(typeof(IExplicitThrowAnimation));

        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "SWLOR.Game.Server", "Domain", "Foundation", "NamedAnimationService.cs"));
        source.Should().NotContain("PistolAnimationRemap").And.NotContain("Domain.Combat");
    }

    [Test]
    public void The_remap_lives_in_combat_with_its_five_handlers()
    {
        typeof(PistolAnimationRemap).Namespace.Should().Be("SWLOR.Game.Server.Domain.Combat");
        var server = Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server");
        var file = nameof(PistolAnimationRemap) + ".cs";
        File.Exists(Path.Combine(server, "Domain", "Combat", file)).Should().BeTrue();
        File.Exists(Path.Combine(server, "Feature", file)).Should().BeFalse();
        typeof(PistolAnimationRemap).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Count(method => method.GetCustomAttributes<SWLOR.Game.Server.Core.NWNEventHandler>().Any())
            .Should().Be(5);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
