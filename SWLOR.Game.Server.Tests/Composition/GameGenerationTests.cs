using FluentAssertions;
using Nwn.Hosting.Contracts.Generations;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Composition;

/// <summary>
/// The game build as the host's generation: validation off the engine thread, activation with what the host hands it,
/// then the script dispatcher, the main loop and the signal handler; dispose unbinds and lets go of the server.
/// </summary>
[TestFixture]
public class GameGenerationTests
{
    private sealed class RecordingBoot : IGenerationBoot
    {
        public List<string> Calls { get; } = new();
        public HostedBoot Boot { get; private set; }
        public int ValidatedOnThread { get; private set; }
        public Exception ActivationFailure { get; set; }

        public void Validate()
        {
            ValidatedOnThread = Environment.CurrentManagedThreadId;
            Calls.Add("validate");
        }

        public NativeSinkSet Activate(HostedBoot boot)
        {
            Calls.Add("activate");
            Boot = boot;
            if (ActivationFailure != null)
                throw ActivationFailure;

            // What the server's BindNativeSinks step does: bind the container's set through the host's binding.
            boot.SinkBinding.Bind(Sinks);
            ManagedEntryDepth.Bind(RecordingState);
            return Sinks;
        }

        /// <summary>The state the server's BindNativeSinks step binds into <see cref="ManagedEntryDepth"/>.</summary>
        public ICombatRecordingState RecordingState { get; } = new CombatRecordSessionCore();

        /// <summary>The set the server's container builds; one container serves every test, as each test has a binding of its own.</summary>
        public NativeSinkSet Sinks { get; } = SharedSinks.Value;

        public void ResumeAfterModuleLoad() => Calls.Add("resume");

        public List<string> Signals { get; } = new();

        public void ProcessSignal(string signal) => Signals.Add(signal);

        public IReadOnlyList<ReloadStepResult> Rebuilt { get; set; } = Array.Empty<ReloadStepResult>();
        public IReadOnlyList<ReloadDigestLine> Caches { get; set; } = new[] { new ReloadDigestLine("cache", "Cache.Owner", 3, "00000000000000aa") };
        public IReadOnlyList<ReloadDigestLine> Adopted { get; set; } = new[] { new ReloadDigestLine("world", "world.dockIds", 2, "00000000000000bb") };
        public Exception CarryFailure { get; set; }
        public Exception RebuildFailure { get; set; }
        public List<Action> NextFrame { get; } = new();

        /// <summary>Asked while the rebuild runs: what the host would hand a script the engine runs then.</summary>
        public Func<object> DuringRebuild { get; set; } = () => null;

        /// <summary>What <see cref="DuringRebuild"/> answered.</summary>
        public object SeenDuringRebuild { get; private set; }

        public IReadOnlyList<ReloadStepResult> RebuildAfterReload()
        {
            Calls.Add("rebuild");
            SeenDuringRebuild = DuringRebuild();
            if (RebuildFailure != null)
                throw RebuildFailure;
            return Rebuilt;
        }

        public IReadOnlyList<ReloadStepResult> Carried { get; set; } = Array.Empty<ReloadStepResult>();

        public IReadOnlyList<ReloadStepResult> CarryForReload()
        {
            Calls.Add("carry");
            if (CarryFailure != null)
                throw CarryFailure;
            return Carried;
        }

        public Exception QuiescePlayersFailure { get; set; }
        public Exception RestorePlayersFailure { get; set; }
        public IReadOnlyList<ReloadStepResult> PlayersQuiesced { get; set; } = Array.Empty<ReloadStepResult>();
        public IReadOnlyList<ReloadStepResult> PlayersRestored { get; set; } = Array.Empty<ReloadStepResult>();

        public IReadOnlyList<ReloadStepResult> QuiescePlayers()
        {
            Calls.Add("quiesce-players");
            if (QuiescePlayersFailure != null)
                throw QuiescePlayersFailure;
            return PlayersQuiesced;
        }

        public IReadOnlyList<ReloadStepResult> RestorePlayers()
        {
            Calls.Add("restore-players");
            if (RestorePlayersFailure != null)
                throw RestorePlayersFailure;
            return PlayersRestored;
        }

        public IReadOnlyList<ReloadDigestLine> DescribeCaches()
        {
            Calls.Add("caches");
            return Caches;
        }

        public IReadOnlyList<ReloadDigestLine> DescribeAdoptedState()
        {
            Calls.Add("adopted");
            return Adopted;
        }

        public void RunNextFrame(Action action)
        {
            Calls.Add("next-frame");
            NextFrame.Add(action);
        }

        public void Retire() => Calls.Add("retire");
    }

    private static readonly Lazy<NativeSinkSet> SharedSinks = new(SWLOR.Game.Server.Tests.Native.NativeSinkBindingTests.BuildSet);

    private sealed class Lifecycle : IHostLifecycle
    {
        public bool ModuleLoaded { get; init; }
        public string Environment => "Test";
        public bool ReloadEnabled { get; init; } = true;
    }

    private sealed class Services : IHostServices
    {
        private readonly Dictionary<Type, object> _services = new();

        public Services With<T>(T service)
        {
            _services[typeof(T)] = service;
            return this;
        }

        public object Resolve(Type serviceType) => _services.GetValueOrDefault(serviceType);
    }

    private static (Services Services, RecordingHostClosures Closures, UnopenedRedisConnectionSource Redis, RecordingHostCallbacks Callbacks, RecordingHookControl Hooks) HostServices()
    {
        var closures = new RecordingHostClosures();
        var redis = new UnopenedRedisConnectionSource();
        var callbacks = new RecordingHostCallbacks();
        var hooks = new RecordingHookControl();
        var services = new Services()
            .With<global::NWN.Core.ICoreFunctionHandler>(closures)
            .With<IRedisConnectionSource>(redis)
            .With<IHostCallbacks>(callbacks)
            .With<IHookControl>(hooks)
            .With<INativeSinkBinding>(hooks);
        return (services, closures, redis, callbacks, hooks);
    }

    private static GenerationActivation Activation(IHostServices services) => new(1, null, null, null, services);

    /// <summary>
    /// Every activation binds <see cref="ManagedEntryDepth"/>, and not every test disposes its generation (or reaches the
    /// dispose when an earlier assertion fails), so the binding is cleared after each test.
    /// </summary>
    [TearDown]
    public void LeaveManagedEntryDepthUnbound() => ManagedEntryDepthProbe.Reset();

    [Test]
    public void Validation_runs_the_container_check_off_the_calling_thread()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);
        var caller = Environment.CurrentManagedThreadId;

        // The calling thread stays blocked until validation is done, so the validation can only have run on another one.
        generation.ValidateAsync(CancellationToken.None).AsTask().Wait();

        boot.Calls.Should().Equal("validate");
        boot.ValidatedOnThread.Should().NotBe(0).And.NotBe(caller);
    }

    [Test]
    public async Task Activation_boots_the_server_with_the_hosts_handler_connection_and_directory_then_exposes_the_callbacks()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);
        var (services, closures, redis, callbacks, hooks) = HostServices();
        generation.ConfigureSourceDirectory("/nwn/home/dotnet/game");

        await generation.ValidateAsync(CancellationToken.None);
        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        boot.Calls.Should().Equal("validate", "activate");
        boot.Boot.HostClosures.Should().BeSameAs(closures);
        boot.Boot.RedisConnection.Should().BeSameAs(redis);
        boot.Boot.HookControl.Should().BeSameAs(hooks);
        boot.Boot.GameDirectory.Should().Be("/nwn/home/dotnet/game");
        generation.Scripts.Should().BeOfType<HostedScriptDispatcher>();
        generation.MainLoop.Should().BeOfType<HostedMainLoop>();
        callbacks.Bound.Should().BeOfType<HostedSignalHandler>();
    }

    [Test]
    public async Task A_generation_activated_before_the_module_loads_is_a_boot_and_logs_nothing()
    {
        var boot = new RecordingBoot();
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false });

        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        boot.Calls.Should().Equal(new[] { "activate" }, "the engine signals the module load to generation 1 itself");
        log.Should().BeEmpty();
    }

    [Test]
    public async Task A_generation_activated_after_the_module_loaded_runs_the_reload_bootstrap_and_logs_its_digests()
    {
        var boot = new RecordingBoot
        {
            Rebuilt = new[]
            {
                new ReloadStepResult(Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun)), 12, null),
                new ReloadStepResult(Step(ReloadStepKind.Adopt, nameof(FixtureOwner.Adopt)), 3, null),
            }
        };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, callbacks, hooks) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true });
        boot.DuringRebuild = () => callbacks.Activating;

        await generation.ActivateAsync(new GenerationActivation(3, null, null, null, services), CancellationToken.None);

        boot.Calls.Should().Equal(new[] { "activate", "resume", "rebuild", "adopted", "restore-players", "next-frame" },
            "the engine signals the module load and runs the boot scripts only for generation 1, so a reload takes the signal, " +
            "reruns and adopts, logs the adopted and world digests as the adoption left them, restores the online players inside " +
            "the pause, and logs the cache digests a frame later");
        hooks.Calls.Should().Equal(new[] { "bind" });
        generation.Scripts.Should().BeOfType<HostedScriptDispatcher>();
        generation.MainLoop.Should().BeOfType<HostedMainLoop>();
        callbacks.Bound.Should().BeOfType<HostedSignalHandler>();
        boot.SeenDuringRebuild.Should().BeSameAs(generation.Scripts,
            "the package makes the build active only after its activation, so the scripts the engine runs from the rebuild come here");
        callbacks.Activating.Should().BeNull();
        callbacks.Calls.Should().Equal("bind-activation", "unbind-activation", "bind");
        log.Should().ContainSingle(line => line.StartsWith("Generation 3 activated", StringComparison.Ordinal)).Which.Should().MatchRegex(
            @"^Generation 3 activated by a reload in \d+ ms: rebuilt the service container and the script dispatch, " +
            @"then the reload bootstrap reran=1 adopted=1 carried=0 failed=0 quiesced=0 restored=0 totalMs=15 " +
            @"slowest=.*FixtureOwner\.Rerun:12,.*FixtureOwner\.Adopt:3; the online players reran=0 adopted=0 carried=0 failed=0 quiesced=0 restored=0 totalMs=0 slowest=$");
        log.Should().Contain("SWLOR_RELOAD_DIGEST generation=3 phase=reload kind=world name=world.dockIds count=2 hash=00000000000000bb");

        boot.NextFrame.Should().ContainSingle();
        boot.NextFrame[0]();
        log.Should().Contain("SWLOR_RELOAD_DIGEST generation=3 phase=reload kind=cache name=Cache.Owner count=3 hash=00000000000000aa");
    }

    [Test]
    public async Task A_rebuild_that_throws_still_unbinds_the_activation_scripts()
    {
        var boot = new RecordingBoot { RebuildFailure = new InvalidOperationException("rebuild") };
        var generation = new GameGeneration(boot, _ => { });
        var (services, _, _, callbacks, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true });

        var activate = async () => await generation.ActivateAsync(Activation(services), CancellationToken.None);

        await activate.Should().ThrowAsync<InvalidOperationException>().WithMessage("rebuild");
        callbacks.Activating.Should().BeNull("no script may reach a build the package will not make active");
        callbacks.Calls.Should().Equal("bind-activation", "unbind-activation");
    }

    [Test]
    public async Task A_boot_binds_no_activation_scripts()
    {
        var generation = new GameGeneration(new RecordingBoot(), _ => { });
        var (services, _, _, callbacks, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false });

        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        callbacks.Calls.Should().Equal("bind");
    }

    [Test]
    public async Task A_reload_with_hot_reload_off_rebuilds_but_logs_no_digest()
    {
        var boot = new RecordingBoot();
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true, ReloadEnabled = false });

        await generation.ActivateAsync(Activation(services), CancellationToken.None);
        await generation.BeginQuiescenceAsync(CancellationToken.None);

        boot.Calls.Should().Equal(new[] { "activate", "resume", "rebuild", "restore-players" },
            "a reload restores the online players whether or not the digests are logged; with hot reload off nothing quiesces");
        log.Should().ContainSingle().Which.Should().StartWith("Generation 1 activated by a reload");
    }

    [Test]
    public async Task A_player_restore_that_fails_is_logged_and_the_activation_goes_on()
    {
        var boot = new RecordingBoot { RestorePlayersFailure = new InvalidOperationException("players") };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, callbacks, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true });

        var activate = async () => await generation.ActivateAsync(Activation(services), CancellationToken.None);

        await activate.Should().NotThrowAsync("the players keep what the engine and Redis hold");
        log.Should().Contain(line => line.StartsWith("Generation 1 could not restore its online players after the reload: System.InvalidOperationException: players", StringComparison.Ordinal));
        generation.Scripts.Should().NotBeNull();
        callbacks.Calls.Should().Equal("bind-activation", "unbind-activation", "bind");
    }

    private sealed class RecordingActivationReport : IReloadActivationReport
    {
        public List<(long Generation, string[] Steps)> Reports { get; } = new();

        public void ReportFailedSteps(long generation, IReadOnlyList<string> failedSteps) => Reports.Add((generation, failedSteps.ToArray()));
    }

    /// <summary>
    /// What a host whose shared contracts predate the report does to the build's report call: the type does not load. (The real
    /// type load is shown by the host's test that runs this build against older contracts.)
    /// </summary>
    private sealed class UnloadableActivationReport : IReloadActivationReport
    {
        public void ReportFailedSteps(long generation, IReadOnlyList<string> failedSteps) =>
            throw new TypeLoadException("Could not load type 'SWLOR.Game.Contracts.IReloadActivationReport' from assembly 'SWLOR.Game.Contracts'.");
    }

    /// <summary>Generation 3, booted with hot reload on, on a host that takes the activation report, ready to quiesce for a reload.</summary>
    private static async Task<(GameGeneration Generation, RecordingActivationReport Report, List<string> Log)> Booted(RecordingBoot boot)
    {
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        var report = new RecordingActivationReport();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false }).With<IReloadActivationReport>(report);

        await generation.ActivateAsync(new GenerationActivation(3, null, null, null, services), CancellationToken.None);
        return (generation, report, log);
    }

    [Test]
    public async Task A_quiescence_whose_carry_and_player_steps_failed_tells_the_host_the_steps_names_in_run_order()
    {
        var quiesce = Step(ReloadStepKind.Quiesce, nameof(FixtureOwner.Quiesce));
        var carry = Step(ReloadStepKind.Carry, nameof(FixtureOwner.Carry));
        var boot = new RecordingBoot
        {
            PlayersQuiesced = new[] { new ReloadStepResult(quiesce, 1, new InvalidOperationException("quiesce")) },
            Carried = new[]
            {
                new ReloadStepResult(Step(ReloadStepKind.Carry, nameof(FixtureOwner.Adopt)), 1, null),
                new ReloadStepResult(carry, 2, new InvalidOperationException("carry")),
            }
        };
        var (generation, report, _) = await Booted(boot);

        await generation.BeginQuiescenceAsync(CancellationToken.None);

        boot.Calls.Should().Equal(new[] { "activate", "quiesce-players", "adopted", "carry" },
            "a failed step stops neither the quiescence nor the carry");
        report.Reports.Should().ContainSingle();
        report.Reports[0].Generation.Should().Be(3, "the build being replaced reports its own failed steps under its own generation");
        report.Reports[0].Steps.Should().Equal(quiesce.Name, carry.Name);
    }

    [Test]
    public async Task A_carry_pass_and_a_players_quiescence_that_throw_are_reported_to_the_host_as_failed_steps()
    {
        var boot = new RecordingBoot
        {
            QuiescePlayersFailure = new InvalidOperationException("players"),
            CarryFailure = new InvalidOperationException("carry"),
        };
        var (generation, report, log) = await Booted(boot);

        await generation.BeginQuiescenceAsync(CancellationToken.None);

        report.Reports.Should().ContainSingle().Which.Steps.Should().Equal(GameGeneration.QuiescePlayersStep, GameGeneration.CarryForReloadStep);
        GameGeneration.QuiescePlayersStep.Should().Be("SWLOR.Game.Server.Core.IGenerationBoot.QuiescePlayers");
        GameGeneration.CarryForReloadStep.Should().Be("SWLOR.Game.Server.Core.IGenerationBoot.CarryForReload");
        log.Should().Contain(line => line.StartsWith("Generation 3 could not carry its state for the reload: System.InvalidOperationException: carry", StringComparison.Ordinal));
    }

    [Test]
    public async Task A_clean_quiescence_reports_nothing_to_the_host()
    {
        var boot = new RecordingBoot
        {
            PlayersQuiesced = new[] { new ReloadStepResult(Step(ReloadStepKind.Quiesce, nameof(FixtureOwner.Quiesce)), 1, null) },
            Carried = new[] { new ReloadStepResult(Step(ReloadStepKind.Carry, nameof(FixtureOwner.Carry)), 2, null) },
        };
        var (generation, report, _) = await Booted(boot);

        await generation.BeginQuiescenceAsync(CancellationToken.None);

        report.Reports.Should().BeEmpty();
    }

    [Test]
    public async Task A_host_whose_contracts_predate_the_report_still_activates_and_quiesces_a_build_whose_steps_failed()
    {
        var rerun = Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun));
        var carry = Step(ReloadStepKind.Carry, nameof(FixtureOwner.Carry));
        var boot = new RecordingBoot
        {
            Rebuilt = new[] { new ReloadStepResult(rerun, 5, new InvalidOperationException("rerun")) },
            Carried = new[] { new ReloadStepResult(carry, 2, new InvalidOperationException("carry")) },
        };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true }).With<IReloadActivationReport>(new UnloadableActivationReport());

        var activate = async () => await generation.ActivateAsync(new GenerationActivation(4, null, null, null, services), CancellationToken.None);
        await activate.Should().NotThrowAsync("the failed steps stay in the log, and the reload goes on");
        var quiesce = async () => await generation.BeginQuiescenceAsync(CancellationToken.None);
        await quiesce.Should().NotThrowAsync();

        generation.Scripts.Should().NotBeNull();
        log.Should().Contain($"Generation 4 cannot tell the host that 1 of its reload steps failed ({rerun.Name}): the host's SWLOR.Game.Contracts " +
                             "predates the reload activation report, so its receipt reads as a clean reload. Restart the server to update the host. " +
                             "Could not load type 'SWLOR.Game.Contracts.IReloadActivationReport' from assembly 'SWLOR.Game.Contracts'.");
        log.Should().Contain(line => line.StartsWith($"Generation 4 cannot tell the host that 1 of its reload steps failed ({carry.Name})", StringComparison.Ordinal));
    }

    /// <summary>A reload of generation 4 on a host that takes the activation report.</summary>
    private static async Task<(GameGeneration Generation, RecordingActivationReport Report, List<string> Log)> Reload(RecordingBoot boot)
    {
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        var report = new RecordingActivationReport();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true }).With<IReloadActivationReport>(report);

        await generation.ActivateAsync(new GenerationActivation(4, null, null, null, services), CancellationToken.None);
        return (generation, report, log);
    }

    [Test]
    public async Task A_reload_whose_rerun_step_failed_activates_and_tells_the_host_the_steps_name()
    {
        var rerun = Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun));
        var adopt = Step(ReloadStepKind.Adopt, nameof(FixtureOwner.Adopt));
        var boot = new RecordingBoot
        {
            Rebuilt = new[]
            {
                new ReloadStepResult(rerun, 5, new InvalidOperationException("rerun")),
                new ReloadStepResult(adopt, 1, null),
            }
        };

        var (generation, report, log) = await Reload(boot);

        generation.Scripts.Should().NotBeNull("a failed step does not stop the activation, as at boot");
        report.Reports.Should().ContainSingle();
        report.Reports[0].Generation.Should().Be(4);
        report.Reports[0].Steps.Should().Equal(rerun.Name);
        log.Should().ContainSingle(line => line.StartsWith("Generation 4 activated", StringComparison.Ordinal))
            .Which.Should().Contain($"failed=1 ").And.Contain($"failedSteps={rerun.Name};");
    }

    [Test]
    public async Task A_reload_whose_player_restore_step_failed_activates_and_tells_the_host_the_steps_name()
    {
        var restore = Step(ReloadStepKind.Restore, nameof(FixtureOwner.Restore));
        var boot = new RecordingBoot
        {
            Rebuilt = new[] { new ReloadStepResult(Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun)), 5, null) },
            PlayersRestored = new[] { new ReloadStepResult(restore, 2, new InvalidOperationException("restore")) }
        };

        var (generation, report, _) = await Reload(boot);

        generation.Scripts.Should().NotBeNull();
        report.Reports.Should().ContainSingle().Which.Steps.Should().Equal(restore.Name);
    }

    [Test]
    public async Task A_reload_whose_steps_failed_in_the_rebuild_and_the_restore_names_each_once_in_run_order()
    {
        var rerun = Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun));
        var restore = Step(ReloadStepKind.Restore, nameof(FixtureOwner.Restore));
        var boot = new RecordingBoot
        {
            Rebuilt = new[] { new ReloadStepResult(rerun, 5, new InvalidOperationException("one")) },
            PlayersRestored = new[]
            {
                new ReloadStepResult(restore, 2, new InvalidOperationException("two")),
                new ReloadStepResult(restore, 2, new InvalidOperationException("three")),
            }
        };

        var (_, report, _) = await Reload(boot);

        report.Reports.Should().ContainSingle().Which.Steps.Should().Equal(rerun.Name, restore.Name);
    }

    [Test]
    public async Task A_player_restore_that_throws_is_reported_to_the_host_as_a_failed_step()
    {
        var boot = new RecordingBoot { RestorePlayersFailure = new InvalidOperationException("players") };

        var (generation, report, _) = await Reload(boot);

        generation.Scripts.Should().NotBeNull();
        report.Reports.Should().ContainSingle().Which.Steps.Should().Equal(GameGeneration.RestorePlayersStep);
        GameGeneration.RestorePlayersStep.Should().Be("SWLOR.Game.Server.Core.IGenerationBoot.RestorePlayers");
    }

    [Test]
    public async Task A_clean_reload_reports_nothing_to_the_host()
    {
        var boot = new RecordingBoot
        {
            Rebuilt = new[] { new ReloadStepResult(Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun)), 5, null) },
            PlayersRestored = new[] { new ReloadStepResult(Step(ReloadStepKind.Restore, nameof(FixtureOwner.Restore)), 2, null) }
        };

        var (_, report, _) = await Reload(boot);

        report.Reports.Should().BeEmpty("the host answers a clean reload as Applied");
    }

    [Test]
    public async Task A_host_that_takes_no_report_still_activates_a_reload_whose_step_failed()
    {
        var rerun = Step(ReloadStepKind.Rerun, nameof(FixtureOwner.Rerun));
        var boot = new RecordingBoot { Rebuilt = new[] { new ReloadStepResult(rerun, 5, new InvalidOperationException("rerun")) } };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true });

        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        generation.Scripts.Should().NotBeNull();
        log.Should().ContainSingle(line => line.StartsWith("Generation 1 activated", StringComparison.Ordinal))
            .Which.Should().Contain($"failedSteps={rerun.Name}");
    }

    [Test]
    public async Task A_player_quiescence_that_fails_is_logged_and_the_carry_goes_on()
    {
        var boot = new RecordingBoot { QuiescePlayersFailure = new InvalidOperationException("players") };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false });
        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        await generation.BeginQuiescenceAsync(CancellationToken.None);

        boot.Calls.Should().Equal("activate", "quiesce-players", "adopted", "carry");
        log.Should().Contain(line => line.StartsWith("Generation 1 could not quiesce its online players for the reload: System.InvalidOperationException: players", StringComparison.Ordinal));
    }

    [Test]
    public async Task The_boot_of_a_server_with_hot_reload_on_logs_its_cache_digests_the_frame_after_the_module_load_script()
    {
        var boot = new RecordingBoot();
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, callbacks, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false });
        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        // The signal handler counts the managed entry through the combat recorder, a facade.
        using var container = new FacadeContainer();
        using var scope = container.Install();
        callbacks.Bound.OnSignal(HostedServerBoot.ModuleLoadFinishSignal);

        boot.Signals.Should().Equal(HostedServerBoot.ModuleLoadFinishSignal);
        boot.NextFrame.Should().BeEmpty("NWNX signals the module load before the boot scripts run");
        generation.Scripts.Should().BeOfType<ModuleLoadedScriptDispatcher>();
    }

    [Test]
    public async Task The_boot_of_a_server_with_hot_reload_off_dispatches_scripts_as_before_and_schedules_no_digest()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot, _ => { });
        var (services, _, _, callbacks, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false, ReloadEnabled = false });
        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        // The signal handler counts the managed entry through the combat recorder, a facade.
        using var container = new FacadeContainer();
        using var scope = container.Install();
        callbacks.Bound.OnSignal("SOME_OTHER_SIGNAL");

        generation.Scripts.Should().BeOfType<HostedScriptDispatcher>();
        boot.NextFrame.Should().BeEmpty();
        boot.Calls.Should().Equal("activate");
    }

    [Test]
    public async Task Quiescence_with_hot_reload_on_logs_the_adopted_digests_then_carries()
    {
        var boot = new RecordingBoot();
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false });
        await generation.ActivateAsync(new GenerationActivation(4, null, null, null, services), CancellationToken.None);

        await generation.BeginQuiescenceAsync(CancellationToken.None);

        boot.Calls.Should().Equal(new[] { "activate", "quiesce-players", "adopted", "carry" },
            "the players' quiescence steps run first, so the digests and the carries see what their logout work left");
        log.Should().Contain("SWLOR_RELOAD_DIGEST generation=4 phase=quiesce kind=world name=world.dockIds count=2 hash=00000000000000bb");
        log.Should().Contain(line => line.StartsWith("Generation 4 quiesced its online players for a reload: reran=0 adopted=0 carried=0 failed=0", StringComparison.Ordinal));
        log.Should().Contain(line => line.StartsWith("Generation 4 quiesced for a reload: reran=0 adopted=0 carried=0 failed=0", StringComparison.Ordinal));
    }

    [Test]
    public async Task A_carry_that_fails_is_logged_and_the_quiescence_goes_on()
    {
        var boot = new RecordingBoot { CarryFailure = new InvalidOperationException("carry") };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false });
        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        var quiesce = async () => await generation.BeginQuiescenceAsync(CancellationToken.None);

        await quiesce.Should().NotThrowAsync();
        log.Should().Contain(line => line.StartsWith("Generation 1 could not carry its state for the reload: System.InvalidOperationException: carry", StringComparison.Ordinal));
    }

    [Test]
    public async Task A_digest_that_fails_is_logged_and_the_activation_goes_on()
    {
        var boot = new RecordingBoot { Adopted = null };
        var log = new List<string>();
        var generation = new GameGeneration(boot, log.Add);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = true });

        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        log.Should().Contain(line => line.StartsWith("SWLOR_RELOAD_DIGESTS generation=1 phase=reload failed: ", StringComparison.Ordinal));
        generation.Scripts.Should().NotBeNull();
    }

    private static ReloadStep Step(ReloadStepKind kind, string method)
    {
        return new ReloadStep(kind, ScriptName.OnModuleLoad, "Fixture.Handler", typeof(FixtureOwner).GetMethod(method), () => { });
    }

    private sealed class FixtureOwner
    {
        public static void Rerun() { }
        public static void Adopt() { }
        public static void Restore() { }
        public static void Quiesce() { }
        public static void Carry() { }
    }

    [Test]
    public void A_generation_needs_a_log()
    {
        var create = () => new GameGeneration(new RecordingBoot(), null);

        create.Should().Throw<ArgumentNullException>();
    }

    [Test]
    public async Task Nothing_is_exposed_before_activation()
    {
        var generation = new GameGeneration(new RecordingBoot());

        await generation.ValidateAsync(CancellationToken.None);

        generation.Scripts.Should().BeNull();
        generation.MainLoop.Should().BeNull();
    }

    [Test]
    public async Task Activation_binds_a_full_set_of_the_games_sinks_before_the_server_boots_and_enables_no_hook()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);
        var (services, _, _, _, hooks) = HostServices();

        await generation.ActivateAsync(Activation(services), CancellationToken.None);

        hooks.Calls.Should().Equal(new[] { "bind" }, "the game's boot handlers enable the hooks later, at their own moments");
        hooks.Bound.Should().NotBeNull().And.BeSameAs(boot.Sinks, "the set the boot bound is the one the generation holds");
        boot.Boot.SinkBinding.Should().BeSameAs(hooks, "the boot binds through the host's binding");
        hooks.Bound.VitalityHitPoints.Should().BeOfType<SWLOR.Game.Server.NativeSinks.VitalityHitPointsSink>();
        hooks.Bound.WeaponAttackAnimation.Should().BeOfType<SWLOR.Game.Server.NativeSinks.WeaponAttackAnimationSink>();
        ManagedEntryDepthProbe.Bound.Should().BeSameAs(boot.RecordingState, "the boot binds the container's recording state with the sinks");

        await generation.DisposeAsync();
    }

    [Test]
    public async Task Dispose_unbinds_the_sinks_and_signals_stops_the_callbacks_and_lets_go_of_the_server_once()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);
        var (services, _, _, callbacks, hooks) = HostServices();
        await generation.ActivateAsync(Activation(services), CancellationToken.None);
        var bound = hooks.Bound;
        ManagedEntryDepthProbe.Bound.Should().BeSameAs(boot.RecordingState);

        await generation.DisposeAsync();
        await generation.DisposeAsync();

        ManagedEntryDepthProbe.Bound.Should().BeNull("the entry depth keeps no state of the retired build");
        boot.Calls.Should().Equal("activate", "retire");
        hooks.Calls.Should().Equal("bind", "unbind");
        hooks.Bound.Should().BeNull("no hook references a type of the retired build");
        bound.Should().NotBeNull();
        callbacks.Calls.Should().Equal("bind", "unbind");
        callbacks.Bound.Should().BeNull();
        generation.Scripts.Should().BeNull();
        generation.MainLoop.Should().BeNull();
    }

    [Test]
    public async Task A_generation_that_never_activated_has_nothing_to_let_go_of()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);

        await generation.ValidateAsync(CancellationToken.None);
        await generation.DisposeAsync();

        boot.Calls.Should().Equal("validate");
    }

    [Test]
    public async Task An_activation_that_fails_part_way_is_still_let_go_of()
    {
        var boot = new RecordingBoot { ActivationFailure = new InvalidOperationException("container") };
        var generation = new GameGeneration(boot);
        var (services, _, _, callbacks, hooks) = HostServices();

        var activate = async () => await generation.ActivateAsync(Activation(services), CancellationToken.None);
        await activate.Should().ThrowAsync<InvalidOperationException>().WithMessage("container");
        await generation.DisposeAsync();

        boot.Calls.Should().Equal("activate", "retire");
        hooks.Calls.Should().BeEmpty("a boot that failed before binding left nothing to unbind; one that failed after it unbinds in the bootstrapper");
        hooks.Bound.Should().BeNull();
        callbacks.Calls.Should().BeEmpty();
        generation.Scripts.Should().BeNull();
    }

    [TestCase(typeof(global::NWN.Core.ICoreFunctionHandler))]
    [TestCase(typeof(IRedisConnectionSource))]
    [TestCase(typeof(IHostCallbacks))]
    [TestCase(typeof(IHookControl))]
    [TestCase(typeof(INativeSinkBinding))]
    public async Task Activation_without_a_host_service_fails_before_the_server_boots(Type missing)
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);
        var (all, closures, redis, callbacks, hooks) = HostServices();
        var services = new Services();
        if (missing != typeof(global::NWN.Core.ICoreFunctionHandler)) services.With<global::NWN.Core.ICoreFunctionHandler>(closures);
        if (missing != typeof(IRedisConnectionSource)) services.With<IRedisConnectionSource>(redis);
        if (missing != typeof(IHostCallbacks)) services.With<IHostCallbacks>(callbacks);
        if (missing != typeof(IHookControl)) services.With<IHookControl>(hooks);
        if (missing != typeof(INativeSinkBinding)) services.With<INativeSinkBinding>(hooks);

        var activate = async () => await generation.ActivateAsync(Activation(services), CancellationToken.None);

        await activate.Should().ThrowAsync<InvalidOperationException>().WithMessage($"*no {missing.Name}*");
        boot.Calls.Should().BeEmpty();
        hooks.Calls.Should().BeEmpty("nothing is bound when the generation cannot boot");
        all.Should().NotBeNull();
    }

    [Test]
    public async Task Activation_needs_the_activation_and_the_host_services()
    {
        var generation = new GameGeneration(new RecordingBoot());

        var withoutActivation = async () => await generation.ActivateAsync(null, CancellationToken.None);
        var withoutServices = async () => await generation.ActivateAsync(Activation(null), CancellationToken.None);
        var withoutBoot = () => new GameGeneration(null);

        await withoutActivation.Should().ThrowAsync<ArgumentNullException>();
        await withoutServices.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no services*");
        withoutBoot.Should().Throw<ArgumentNullException>();
    }

    [Test]
    public async Task Quiescence_and_drain_have_nothing_to_do_while_reload_is_off()
    {
        var boot = new RecordingBoot();
        var generation = new GameGeneration(boot);
        var (services, _, _, _, _) = HostServices();
        services.With<IHostLifecycle>(new Lifecycle { ModuleLoaded = false, ReloadEnabled = false });

        await generation.BeginQuiescenceAsync(CancellationToken.None);
        await generation.ActivateAsync(Activation(services), CancellationToken.None);
        await generation.BeginQuiescenceAsync(CancellationToken.None);
        await generation.DrainAsync(TimeSpan.FromSeconds(1), CancellationToken.None);

        boot.Calls.Should().Equal("activate");
    }

    [Test]
    public void The_build_id_is_the_game_assemblys_module_version()
    {
        new GameGeneration().BuildId.Should().Be(typeof(GameGeneration).Assembly.ManifestModule.ModuleVersionId.ToString("N"));
    }

    [Test]
    public void The_required_schema_is_the_newest_server_migration_of_the_build()
    {
        var expected = typeof(GameGeneration).Assembly.GetTypes()
            .Where(type => typeof(IServerMigration).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
            .Select(type => ((IServerMigration)Activator.CreateInstance(type)).Version)
            .DefaultIfEmpty(MigrationService.RetiredServerMigrationVersion)
            .Max();

        new GameGeneration().RequiredSchemaVersion.Should().Be(expected).And.BeGreaterThanOrEqualTo(MigrationService.RetiredServerMigrationVersion);
    }

    [Test]
    public void A_build_without_server_migrations_requires_the_retired_version()
    {
        GameGeneration.NewestServerMigration(new[] { typeof(string) }).Should().Be(MigrationService.RetiredServerMigrationVersion);
        GameGeneration.NewestServerMigration(new[] { typeof(FixtureMigration), typeof(IServerMigration) }).Should().Be(41);
    }

    [Test]
    public void The_game_assembly_holds_exactly_one_generation_with_a_public_parameterless_constructor()
    {
        var generations = typeof(GameGeneration).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IGameplayGeneration).IsAssignableFrom(type))
            .ToList();

        generations.Should().Equal(typeof(GameGeneration));
        typeof(GameGeneration).GetConstructor(Type.EmptyTypes).Should().NotBeNull("the host creates the generation with Activator.CreateInstance");
    }

    private sealed class FixtureMigration : IServerMigration
    {
        public int Version => 41;
        public MigrationExecutionType ExecutionType => MigrationExecutionType.PostCacheLoad;
        public void Migrate() { }
    }
}
