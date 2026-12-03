using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.NativeHooks;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// Proves where the boot builds the service container: after the internal systems are up and before the step that
/// registers the script handlers. A handler (<c>mod_preload</c> ones included) can only run once it is registered, so
/// the container exists before any of them runs. The tests drive the real step list, <see cref="ServerBootstrapper.Steps"/>,
/// which is the list <see cref="ServerBootstrapper.Bootstrap"/> runs.
/// </summary>
[TestFixture]
public class ServerBootstrapperOrderTests
{
    private static readonly string[] StepOrder =
    {
        "InitializeNWNCore",
        "RegisterNativeHandlers",
        "InitializeSWLORSystems",
        "BuildServiceContainer",
        "BindNativeSinks",
        "RegisterEventHandlers",
        "LoadEngineTestAssembly",
        "LoadScripts"
    };

    [Test]
    public void The_boot_runs_its_steps_in_this_order()
    {
        var bootstrapper = new ServerBootstrapper(new ContainerHost());

        bootstrapper.Steps.Select(step => step.Name).Should().Equal(StepOrder,
            "the first four steps are the order the boot always had; the container is built right after them, the sinks it built are bound next, and the handlers load last");
    }

    [Test]
    public void The_host_entry_replaces_the_two_native_steps_and_runs_the_same_five_after_them()
    {
        var bootstrapper = new ServerBootstrapper(new ContainerHost());

        bootstrapper.HostedSteps.Select(step => step.Name).Should().Equal(
            new[] { "InitializeHostedNWNCore" }.Concat(StepOrder.Skip(2)),
            "the host has initialized NWN.Core and registered the native callbacks; everything after that is shared, the sink binding included");
        bootstrapper.HostedSteps.Skip(1).Should().Equal(bootstrapper.Steps.Skip(2),
            "both entries run the very same step objects, so a shared step cannot drift between them");
    }

    [Test]
    public void The_host_entry_needs_what_the_host_hands_it()
    {
        var bootstrapper = new ServerBootstrapper(new ContainerHost());

        var withoutBoot = () => bootstrapper.BootstrapHosted(null);
        var hostedStepAlone = () => bootstrapper.HostedSteps[0].Run();
        var shutdownWithoutHost = () => bootstrapper.ShutdownHosted();

        withoutBoot.Should().Throw<ArgumentNullException>();
        hostedStepAlone.Should().Throw<InvalidOperationException>().WithMessage("*only through BootstrapHosted*");
        shutdownWithoutHost.Should().Throw<InvalidOperationException>().WithMessage("*not booted by the host*");
        bootstrapper.ClosureManager.Should().BeOfType<ClosureManager>("the native entry keeps today's closure manager");
    }

    private sealed class RecordingStaticState : IServerStaticState
    {
        public List<string> Calls { get; } = new();
        public bool FailFlush { get; init; }

        public void ClearScheduler() => Calls.Add(nameof(ClearScheduler));
        public void ClearNwTaskQueue() => Calls.Add(nameof(ClearNwTaskQueue));

        public void FlushLogs()
        {
            Calls.Add(nameof(FlushLogs));
            if (FailFlush)
                throw new InvalidOperationException("flush");
        }

        public void ClearScriptExecutionProvider() => Calls.Add(nameof(ClearScriptExecutionProvider));
        public void ReleaseFrameworkTypeCaches() => Calls.Add(nameof(ReleaseFrameworkTypeCaches));
    }

    [Test]
    public void A_hosted_boot_that_stopped_before_the_container_lets_go_of_the_loggers_and_the_script_provider()
    {
        var state = new RecordingStaticState();

        ServerBootstrapper.ReleasePartialBoot(state);

        state.Calls.Should().Equal("FlushLogs", "ClearScriptExecutionProvider");
    }

    [Test]
    public void The_script_provider_is_cleared_even_when_the_log_flush_fails()
    {
        var state = new RecordingStaticState { FailFlush = true };

        var release = () => ServerBootstrapper.ReleasePartialBoot(state);

        release.Should().Throw<InvalidOperationException>().WithMessage("flush");
        state.Calls.Should().Equal("FlushLogs", "ClearScriptExecutionProvider");
        var withoutState = () => ServerBootstrapper.ReleasePartialBoot(null);
        withoutState.Should().Throw<ArgumentNullException>();
    }

    [Test]
    public void The_container_is_built_before_the_script_handlers_are_registered()
    {
        var container = new ContainerHost();
        var bootstrapper = new ServerBootstrapper(container);
        var ran = new List<string>();
        var builtWhenHandlersLoaded = (bool?)null;
        var builtBeforeContainerStep = false;

        // Every step except the real BuildServiceContainer is replaced by a recorder: the others need the game engine.
        var steps = bootstrapper.Steps.Select(step => step.Name switch
        {
            "BuildServiceContainer" => new BootstrapStep(step.Name, () =>
            {
                builtBeforeContainerStep = container.IsBuilt;
                step.Run();
                ran.Add(step.Name);
            }),
            "LoadScripts" => new BootstrapStep(step.Name, () =>
            {
                builtWhenHandlersLoaded = container.IsBuilt;
                ran.Add(step.Name);
            }),
            _ => new BootstrapStep(step.Name, () => ran.Add(step.Name))
        }).ToList();

        ServerBootstrapper.Run(steps);

        ran.Should().Equal(StepOrder);
        builtBeforeContainerStep.Should().BeFalse();
        builtWhenHandlersLoaded.Should().BeTrue("handlers exist only after LoadScripts, and every handler may need a service from the container");
        container.IsBuilt.Should().BeTrue();
    }

    [Test]
    public void The_sinks_are_bound_after_the_container_is_built_and_before_any_handler_is_registered()
    {
        var container = new ContainerHost();
        var bootstrapper = new ServerBootstrapper(container);
        var ran = new List<string>();
        var builtWhenSinksBound = (bool?)null;
        var handlerStepsRunBeforeBinding = false;

        var steps = bootstrapper.Steps.Select(step => step.Name switch
        {
            "BuildServiceContainer" => new BootstrapStep(step.Name, () =>
            {
                step.Run();
                ran.Add(step.Name);
            }),
            "BindNativeSinks" => new BootstrapStep(step.Name, () =>
            {
                builtWhenSinksBound = container.IsBuilt;
                handlerStepsRunBeforeBinding = ran.Contains("RegisterEventHandlers") || ran.Contains("LoadScripts");
                ran.Add(step.Name);
            }),
            _ => new BootstrapStep(step.Name, () => ran.Add(step.Name))
        }).ToList();

        ServerBootstrapper.Run(steps);

        builtWhenSinksBound.Should().BeTrue("the sink set is built by the container, so there is nothing to bind before it");
        handlerStepsRunBeforeBinding.Should().BeFalse("a handler can enable a hook, so the hook's sink is bound before any handler runs");
        ran.IndexOf("BindNativeSinks").Should().Be(ran.IndexOf("BuildServiceContainer") + 1);
    }

    [Test]
    public void Binding_the_sinks_without_a_container_is_refused()
    {
        var bootstrapper = new ServerBootstrapper(new ContainerHost());
        var bind = bootstrapper.Steps.Single(step => step.Name == "BindNativeSinks");

        var run = () => bind.Run();

        run.Should().Throw<ContainerNotBuiltException>();
    }

    [Test]
    [NonParallelizable]
    public void The_native_entry_binds_the_containers_set_to_every_hook_through_the_processs_own_hook_table()
    {
        var container = new ContainerHost();
        var bootstrapper = new ServerBootstrapper(container);
        bootstrapper.Steps.Single(step => step.Name == "BuildServiceContainer").Run();
        var set = container.Resolve<NativeSinkSet>();

        try
        {
            bootstrapper.Steps.Single(step => step.Name == "BindNativeSinks").Run();

            foreach (var property in typeof(NativeSinkSet).GetProperties())
            {
                var trampolines = typeof(NativeHookTable).Assembly.GetType($"SWLOR.Game.NativeHooks.{property.Name}Trampolines");
                trampolines.Should().NotBeNull(property.Name);
                var bound = trampolines!.GetProperty("Sink", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null);
                bound.Should().BeSameAs(property.GetValue(set), $"the {property.Name} hook forwards to the container's sink");
            }
        }
        finally
        {
            new NativeHookTable().Unbind(set);
        }
    }

    [Test]
    [NonParallelizable]
    public void The_native_entry_binds_the_containers_recording_state_into_the_entry_depth_with_the_sinks()
    {
        var container = new ContainerHost();
        var bootstrapper = new ServerBootstrapper(container);
        bootstrapper.Steps.Single(step => step.Name == "BuildServiceContainer").Run();
        var set = container.Resolve<NativeSinkSet>();
        ManagedEntryDepth.Unbind();

        try
        {
            ManagedEntryDepthProbe.Bound.Should().BeNull("the container is built, but nothing is bound before the step");

            bootstrapper.Steps.Single(step => step.Name == "BindNativeSinks").Run();

            ManagedEntryDepthProbe.Bound.Should().BeSameAs(container.Resolve<ICombatRecordingState>(), "the entry depth reads the container's state");
        }
        finally
        {
            new NativeHookTable().Unbind(set);
            ManagedEntryDepth.Unbind();
        }
    }

    [Test]
    public void The_container_build_step_builds_the_servers_registrations()
    {
        var container = new ContainerHost();
        var bootstrapper = new ServerBootstrapper(container);

        bootstrapper.Steps.Single(step => step.Name == "BuildServiceContainer").Run();

        container.IsBuilt.Should().BeTrue();
    }

    [Test]
    public void Registering_the_script_handlers_without_a_container_is_refused_before_anything_else_happens()
    {
        var bootstrapper = new ServerBootstrapper(new ContainerHost());
        var loadScripts = bootstrapper.Steps.Single(step => step.Name == "LoadScripts");

        var load = () => loadScripts.Run();

        load.Should().Throw<ContainerNotBuiltException>().WithMessage("*before the script handlers are registered*");
    }

    [Test]
    public void No_script_handler_exists_until_the_handlers_are_loaded()
    {
        var registry = new ScriptRegistry(() => ScriptHandlerManifest.Empty);

        registry.HasScript(ScriptName.OnModulePreload).Should().BeFalse();
        registry.GetActionScripts(ScriptName.OnModulePreload).Should().BeEmpty();
    }

    [Test]
    public void A_failing_step_stops_the_boot_and_the_exception_reaches_the_caller()
    {
        var ran = new List<string>();
        var steps = new[]
        {
            new BootstrapStep("first", () => ran.Add("first")),
            new BootstrapStep("second", () => throw new InvalidOperationException("second failed")),
            new BootstrapStep("third", () => ran.Add("third"))
        };

        var run = () => ServerBootstrapper.Run(steps);

        run.Should().Throw<InvalidOperationException>().WithMessage("second failed");
        ran.Should().Equal("first");
    }

    [Test]
    public void A_container_that_fails_to_build_stops_the_boot_before_the_handlers_load()
    {
        var container = new ContainerHost();
        var bootstrapper = new ServerBootstrapper(container);
        var ran = new List<string>();
        var steps = bootstrapper.Steps.Select(step => step.Name switch
        {
            "BuildServiceContainer" => new BootstrapStep(step.Name, () => container.Build(_ => throw new InvalidOperationException("registration failed"))),
            _ => new BootstrapStep(step.Name, () => ran.Add(step.Name))
        }).ToList();

        var run = () => ServerBootstrapper.Run(steps);

        run.Should().Throw<InvalidOperationException>().WithMessage("registration failed");
        ran.Should().NotContain("LoadScripts");
        ran.Should().NotContain("RegisterEventHandlers");
    }

    [Test]
    public void Bootstrap_rejects_a_missing_container_and_steps_reject_missing_parts()
    {
        var withoutContainer = () => new ServerBootstrapper(null);
        var withoutName = () => new BootstrapStep(null, () => { });
        var withoutWork = () => new BootstrapStep("x", null);

        withoutContainer.Should().Throw<ArgumentNullException>();
        withoutName.Should().Throw<ArgumentNullException>();
        withoutWork.Should().Throw<ArgumentNullException>();
    }
}
