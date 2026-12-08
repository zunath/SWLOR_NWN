using System.Reflection;
using System.Runtime.CompilerServices;
using Nwn.Hosting.Bootstrap;
using Nwn.Hosting.Reload;
using Nwn.Hosting.Testing.Fixtures;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Host.Bootstrap;
using SWLOR.Game.Host.Services;
using SWLOR.Game.Host.Tests.Support;
using SWLOR.Game.NativeHooks;
using static Nwn.Hosting.Testing.Support.TestAssertions;

namespace SWLOR.Game.Host.Tests.Reload;

/// <summary>
/// The player name service subscribes its descriptor setting cache to the end of every script context the first time it fills it.
/// That event (<c>MainLoopProcessor.OnScriptContextEnd</c>) is a static of the game assembly, which each generation loads into its
/// own load context, so it belongs to the generation, not the process: after a reload of the real Release build, the new
/// generation's event holds nothing of the old generation's service, and the old generation, with the service it subscribed,
/// is collected.
/// </summary>
[TestFixture]
public class RealBuildScriptContextEventTests
{
    private const string PlayerNameService = "SWLOR.Game.Server.Domain.Character.IPlayerNameService";
    private const string MainLoopProcessor = "SWLOR.Game.Server.Core.MainLoopProcessor";
    private const string ScriptContextEnd = "OnScriptContextEnd";

    private string _root = null!;
    private string? _logDirectory;
    private TextWriter _consoleOut = null!;
    private TextWriter _consoleError = null!;
    private StreamWriter? _console;

    [SetUp]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "swlor-host-script-context", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _logDirectory = Environment.GetEnvironmentVariable("SWLOR_APP_LOG_DIRECTORY");
        _consoleOut = Console.Out;
        _consoleError = Console.Error;
    }

    [TearDown]
    public void RestoreProcess()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _console?.Dispose();
        Environment.SetEnvironmentVariable("SWLOR_APP_LOG_DIRECTORY", _logDirectory);
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // A load context that is still releasing its images keeps a file mapped; the temp folder is the OS's.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Test]
    public async Task The_old_generations_player_name_service_is_not_subscribed_after_a_reload_and_is_collected()
    {
        var build = RealGameBuild.Locate();
        var gameAssembly = build.CopyTo(Path.Combine(_root, "game"));
        Environment.SetEnvironmentVariable("SWLOR_APP_LOG_DIRECTORY", Path.Combine(_root, "logs") + Path.DirectorySeparatorChar);
        _console = new StreamWriter(Path.Combine(_root, "console.log")) { AutoFlush = true };
        Console.SetOut(TextWriter.Synchronized(_console));
        Console.SetError(TextWriter.Synchronized(_console));

        var fakes = new GenerationEngineFakes(build.FakesAssemblyPath, HostOptions.ContextNamePrefix);
        await using var engine = new FixtureNativeBindings();
        var native = new FakeInstallingBindings(engine, fakes);
        var closures = new CoreFunctionHandler(native.EngineThreadId, null, new RecordingClosureScheduler(), RejectedClosureHandling.Drop);
        var services = new HostServices()
            .Add<global::NWN.Core.ICoreFunctionHandler>(closures)
            .Add<IRedisConnectionSource>(new FakeRedisConnectionSource())
            .Add<IHostCallbacks>(new HostCallbacks())
            .Add<IHookControl>(new RecordingHookControl())
            .Add<INativeSinkBinding>(new NativeHookTable());
        var settings = HostSettings.Read(name => name == HostSettings.CollectibleVariable ? "true" : null, Path.GetDirectoryName(gameAssembly)!);
        var host = new ReloadHost(native, services, HostOptions.LoadOptions(settings), closures);

        (WeakReference Service, WeakReference Cache, WeakReference Event) first = default;
        await using (host)
        {
            var boot = await host.ReloadAsync(gameAssembly, DrainTimeout);
            Require(boot.Outcome == ReloadOutcome.Applied && boot.ActiveGeneration == 1, $"Generation 1 did not activate ({boot.Outcome}): {boot.Detail}");
            await native.RunOnEngineThreadAsync(() => first = SubscribeThePlayerNameService(fakes));

            var reload = await host.ReloadAsync(gameAssembly, DrainTimeout);
            Require(reload.Outcome == ReloadOutcome.Applied && reload.ActiveGeneration == 2, $"Generation 2 did not activate ({reload.Outcome}): {reload.Detail}");
            await native.RunOnEngineThreadAsync(() => RequireNotSubscribedIn(fakes, first.Service, first.Cache, first.Event));
        }

        // The host's dispose retired generation 2; the probe runs after the reload call sites are left, as the package requires.
        await native.RunOnEngineThreadAsync(() => { });
        foreach (var context in fakes.Contexts)
            Require(await LoadedGeneration.ProbeCollectedAsync(context), "A generation's load context was not collected after the host's dispose.");
        Collect();
        Require(!first.Service.IsAlive, "Generation 1's player name service is still reachable after the reload.");
        Require(!first.Cache.IsAlive, "Generation 1's descriptor setting cache, which its script context subscription holds, is still reachable.");
    }

    /// <summary>
    /// Subscribes the active generation's player name service to the end of the script context as it subscribes itself (its
    /// descriptor setting cache's <c>Clear</c>, through its own subscription method), requires the generation's event to hold it, and
    /// returns weak references to the service, the cache and the event's owner type. Nothing of the build stays referenced from here.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Service, WeakReference Cache, WeakReference Event) SubscribeThePlayerNameService(GenerationEngineFakes fakes)
    {
        var game = fakes.ActiveGameAssembly() ?? throw new InvalidOperationException("Generation 1 has no game assembly.");
        var service = Resolve(game, PlayerNameService);
        var cache = service.GetType().GetField("ShowDescriptorsForNamedPlayersByObserverId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service)!;
        var clear = Delegate.CreateDelegate(typeof(Action), cache, "Clear");
        service.GetType().GetMethod("SubscribeScriptContextEnd", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, [clear]);

        var processor = game.GetType(MainLoopProcessor, true)!;
        Require(Subscribers(processor).Any(handler => ReferenceEquals(handler.Target, cache)),
            "Generation 1's script context event does not hold the player name service's subscription.");
        return (new WeakReference(service), new WeakReference(cache), new WeakReference(processor));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RequireNotSubscribedIn(GenerationEngineFakes fakes, WeakReference oldService, WeakReference oldCache, WeakReference oldEvent)
    {
        var game = fakes.ActiveGameAssembly() ?? throw new InvalidOperationException("Generation 2 has no game assembly.");
        var processor = game.GetType(MainLoopProcessor, true)!;
        Require(!ReferenceEquals(processor, oldEvent.Target), "Generation 2 shares generation 1's MainLoopProcessor: the event would be process-wide.");
        Require(!ReferenceEquals(Resolve(game, PlayerNameService), oldService.Target), "Generation 2 reuses generation 1's player name service.");
        Require(Subscribers(processor).All(handler => !ReferenceEquals(handler.Target, oldCache.Target) && !ReferenceEquals(handler.Target, oldService.Target)),
            "Generation 2's script context event holds generation 1's player name service.");
    }

    private static object Resolve(Assembly game, string contract)
    {
        var host = game.GetType("SWLOR.Game.Server.Composition.CompositionRoot", true)!
            .GetProperty("ServerHost", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var provider = (IServiceProvider)host.GetType().GetProperty("Provider")!.GetValue(host)!;
        return provider.GetService(game.GetType(contract, true)!) ?? throw new InvalidOperationException($"The container has no {contract}.");
    }

    /// <summary>The handlers of the event's backing field (a field-like static event keeps them in a static field of its name).</summary>
    private static Delegate[] Subscribers(Type processor)
    {
        var field = processor.GetField(ScriptContextEnd, BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new InvalidOperationException($"{processor.FullName} has no {ScriptContextEnd} field.");
        return (field.GetValue(null) as Delegate)?.GetInvocationList() ?? [];
    }

    private static void Collect()
    {
        for (var pass = 0; pass < 3; pass++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }
}
