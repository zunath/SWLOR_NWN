using System.Reflection;
using System.Runtime.Loader;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Nwn.Hosting.Contracts.Generations;
using NUnit.Framework;
using SWLOR.Game.Host.Bootstrap;
using SWLOR.Game.Host.Tests.Support;
using static Nwn.Hosting.Testing.Support.TestAssertions;

namespace SWLOR.Game.Host.Tests.Reload;

/// <summary>
/// A host keeps the <c>SWLOR.Game.Contracts</c> it started with and shares it with every generation it loads, so a reload can
/// bring a game build compiled against newer contracts than the host's. The real Release build is loaded here as such a host
/// would load it: in its own load context, beside a contracts assembly compiled from this repository's contract sources
/// without <c>IReloadActivationReport</c>, the contract the build reports its failed reload steps to. Its generation must still
/// activate by a reload and quiesce for the next one when steps fail, and leave the failed steps in the log: an activation that
/// threw after the old build quiesced would leave the server without a game build until a restart.
/// </summary>
[TestFixture]
public class RealBuildOlderContractsTests
{
    private const string ContractsAssemblyName = "SWLOR.Game.Contracts";
    private const string NewerContract = "IReloadActivationReport";
    private const string GameNamespace = "SWLOR.Game.Server";
    private const string StandInNamespace = "OlderHostStandIns";

    /// <summary>
    /// The boot and the host's services the generation is handed, compiled against the older contracts and the build: a boot
    /// whose rerun and carry passes each have one step that threw, and a host that says the module has loaded with hot reload on.
    /// </summary>
    private const string StandInSource = """
        using System;
        using System.Collections.Generic;
        using Nwn.Hosting.Contracts.Generations;
        using SWLOR.Game.Contracts;
        using SWLOR.Game.Server.Core;

        namespace OlderHostStandIns
        {
            public static class StepOwner
            {
                public static void RebuildCache() { }
                public static void CarrySpawns() { }
            }

            public sealed class Boot : IGenerationBoot
            {
                public void Validate() { }
                public NativeSinkSet Activate(HostedBoot boot) => null;
                public void ResumeAfterModuleLoad() { }
                public void ProcessSignal(string signal) { }
                public IReadOnlyList<ReloadStepResult> RebuildAfterReload() => Failed(ReloadStepKind.Rerun, nameof(StepOwner.RebuildCache));
                public IReadOnlyList<ReloadStepResult> CarryForReload() => Failed(ReloadStepKind.Carry, nameof(StepOwner.CarrySpawns));
                public IReadOnlyList<ReloadStepResult> QuiescePlayers() => Array.Empty<ReloadStepResult>();
                public IReadOnlyList<ReloadStepResult> RestorePlayers() => Array.Empty<ReloadStepResult>();
                public IReadOnlyList<ReloadDigestLine> DescribeCaches() => Array.Empty<ReloadDigestLine>();
                public IReadOnlyList<ReloadDigestLine> DescribeAdoptedState() => Array.Empty<ReloadDigestLine>();
                public void RunNextFrame(Action action) { }
                public void Retire() { }

                private static IReadOnlyList<ReloadStepResult> Failed(ReloadStepKind kind, string method) => new[]
                {
                    new ReloadStepResult(new ReloadStep(kind, "mod_cache_bef", "Fixture.Handler", typeof(StepOwner).GetMethod(method), () => { }),
                        1, new InvalidOperationException(kind.ToString())),
                };
            }

            public sealed class Host : IHostCallbacks, IRedisConnectionSource, IHookControl, INativeSinkBinding, IHostLifecycle,
                global::NWN.Core.ICoreFunctionHandler
            {
                public ulong Frame => 0;
                public void BindSignals(IHostSignalHandler handler) { }
                public void UnbindSignals(IHostSignalHandler handler) { }
                public void BindActivationScripts(IScriptDispatcher dispatcher) { }
                public void UnbindActivationScripts(IScriptDispatcher dispatcher) { }
                public StackExchange.Redis.IConnectionMultiplexer Open() => null;
                public void Enable(NativeHookId hook) { }
                public bool IsEnabled(NativeHookId hook) => false;
                public void Bind(NativeSinkSet sinks) { }
                public void Unbind(NativeSinkSet sinks) { }
                public bool ModuleLoaded => true;
                public string Environment => "Test";
                public bool ReloadEnabled => true;
                public uint ObjectSelf { get; set; }
                public void ClosureAssignCommand(uint obj, Action func) { }
                public void ClosureDelayCommand(uint obj, float duration, Action func) { }
                public void ClosureActionDoCommand(uint obj, Action func) { }
            }
        }
        """;

    private string _root = null!;

    [SetUp]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "swlor-host-older-contracts", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void DeleteRoot()
    {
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
    public async Task The_real_build_activates_and_quiesces_with_failed_steps_on_a_host_whose_contracts_predate_the_report()
    {
        var gameAssembly = RealGameBuild.Locate().CopyTo(Path.Combine(_root, "game"));
        var gameDirectory = Path.GetDirectoryName(gameAssembly)!;
        var contracts = CompileOlderContracts(AssemblyName.GetAssemblyName(Path.Combine(gameDirectory, ContractsAssemblyName + ".dll")).Version!);
        var context = new OlderHostContext(contracts, gameDirectory);
        List<string> log;
        try
        {
            log = await ReloadOnTheOlderHost(context, gameAssembly, contracts);
        }
        finally
        {
            context.Unload();
        }

        var rerun = $"{StandInNamespace}.StepOwner.RebuildCache";
        var carry = $"{StandInNamespace}.StepOwner.CarrySpawns";
        log.Should().Contain(line => line.StartsWith("Generation 4 activated by a reload", StringComparison.Ordinal) &&
                                     line.Contains($"failedSteps={rerun}", StringComparison.Ordinal));
        log.Should().Contain(line => line.StartsWith($"Generation 4 cannot tell the host that 1 of its reload steps failed ({rerun}): " +
                                                     "the host's SWLOR.Game.Contracts predates the reload activation report", StringComparison.Ordinal) &&
                                     line.Contains(NewerContract, StringComparison.Ordinal),
            "the report's type did not load from the older contracts, and the activation went on");
        log.Should().Contain(line => line.StartsWith($"Generation 4 cannot tell the host that 1 of its reload steps failed ({carry})", StringComparison.Ordinal),
            "the quiescence for the next reload went on as well");
    }

    /// <summary>
    /// Creates the real build's generation in <paramref name="context"/>, activates it as generation 4 of a reload whose rerun
    /// step failed, quiesces it for the next reload with a carry step that failed, disposes it and returns its log.
    /// </summary>
    private static async Task<List<string>> ReloadOnTheOlderHost(OlderHostContext context, string gameAssemblyPath, byte[] contractsImage)
    {
        var game = context.LoadFromAssemblyName(new AssemblyName(Path.GetFileNameWithoutExtension(gameAssemblyPath)));
        var contracts = context.LoadFromAssemblyName(new AssemblyName(ContractsAssemblyName));
        Require(contracts.GetType($"{ContractsAssemblyName}.{NewerContract}") == null, "The older contracts still have the newer contract.");
        var generationType = game.GetType($"{GameNamespace}.Composition.GameGeneration", true)!;
        Require(ReferenceEquals(generationType.GetMethod("ActivateAsync")!.GetParameters()[0].ParameterType.Assembly, typeof(GenerationActivation).Assembly),
            "The build does not share the hosting contracts with this host.");

        var standIns = context.LoadImage(CompileStandIns(contractsImage, gameAssemblyPath));
        var boot = Activator.CreateInstance(standIns.GetType($"{StandInNamespace}.Boot", true)!)!;
        var host = Activator.CreateInstance(standIns.GetType($"{StandInNamespace}.Host", true)!)!;
        var services = new Services(host, new[] { "IHostCallbacks", "IRedisConnectionSource", "IHookControl", "INativeSinkBinding", "IHostLifecycle" }
            .Select(contract => contracts.GetType($"{ContractsAssemblyName}.{contract}", true)!)
            .Append(typeof(NWN.Core.ICoreFunctionHandler)));

        var log = new List<string>();
        var generation = (IGameplayGeneration)Activator.CreateInstance(generationType, boot, (Action<string>)(line =>
        {
            lock (log)
                log.Add(line);
        }))!;

        await generation.ActivateAsync(new GenerationActivation(4, null!, null!, null!, services), CancellationToken.None);
        await generation.BeginQuiescenceAsync(CancellationToken.None);
        await generation.DisposeAsync();
        lock (log)
            return log.ToList();
    }

    /// <summary>
    /// The contracts as a host built before <c>IReloadActivationReport</c> has them: this repository's contract sources without
    /// that file, compiled under the contracts' assembly name and <paramref name="version"/>, the version the build references.
    /// </summary>
    private static byte[] CompileOlderContracts(Version version)
    {
        var sources = Directory.GetFiles(Path.Combine(RealGameBuild.RepositoryRoot(), ContractsAssemblyName), "*.cs")
            .Where(path => Path.GetFileNameWithoutExtension(path) != NewerContract)
            .Select(path => Parse(File.ReadAllText(path), path))
            .ToArray();
        Require(sources.Length > 1, "No contract sources were found.");

        return Compile(ContractsAssemblyName, sources.Append(Parse($"[assembly: System.Reflection.AssemblyVersion(\"{version}\")]", "Version.cs")),
            Framework()
                .Append(MetadataReference.CreateFromFile(typeof(IGameplayGeneration).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(StackExchange.Redis.ConnectionMultiplexer).Assembly.Location)));
    }

    /// <summary>The stand-ins of <see cref="StandInSource"/>, compiled against the older contracts and the copied build.</summary>
    private static byte[] CompileStandIns(byte[] contractsImage, string gameAssemblyPath)
        => Compile(StandInNamespace, [Parse(StandInSource, "StandIns.cs")],
            Framework()
                .Append(MetadataReference.CreateFromImage(contractsImage))
                .Append(MetadataReference.CreateFromFile(gameAssemblyPath))
                .Append(MetadataReference.CreateFromFile(typeof(IGameplayGeneration).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(NWN.Core.ICoreFunctionHandler).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(StackExchange.Redis.ConnectionMultiplexer).Assembly.Location)));

    private static SyntaxTree Parse(string source, string path)
        => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), path);

    private static IEnumerable<MetadataReference> Framework()
    {
        var runtimeDirectory = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory().TrimEnd(Path.DirectorySeparatorChar);
        return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(path => Path.GetDirectoryName(path) == runtimeDirectory)
            .Select(path => MetadataReference.CreateFromFile(path));
    }

    private static byte[] Compile(string assemblyName, IEnumerable<SyntaxTree> sources, IEnumerable<MetadataReference> references)
    {
        var compilation = CSharpCompilation.Create(assemblyName, sources, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));

        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        if (!result.Success)
        {
            throw new InvalidOperationException($"{assemblyName} did not compile: " +
                                                string.Join(Environment.NewLine, result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        }

        return output.ToArray();
    }

    /// <summary>
    /// Loads a generation as the host does (the assemblies the host shares come from the default context, everything else from
    /// the build's folder), except that the shared contracts are the older ones. Images are read into memory, so the folder can
    /// go while the context is still unloading.
    /// </summary>
    private sealed class OlderHostContext(byte[] contracts, string gameDirectory) : AssemblyLoadContext("swlor-older-host", isCollectible: true)
    {
        private static readonly string[] AlwaysShared = ["NWN.Core", "NWN.Native", "NWNX.NET", "Nwn.Hosting.Contracts"];
        private Assembly? _contracts;

        public Assembly LoadImage(byte[] image) => LoadFromStream(new MemoryStream(image));

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name == ContractsAssemblyName)
                return _contracts ??= LoadImage(contracts);
            if (AlwaysShared.Contains(assemblyName.Name) || HostOptions.SharedAssemblyNames.Contains(assemblyName.Name))
                return null;

            var path = Path.Combine(gameDirectory, assemblyName.Name + ".dll");
            return File.Exists(path) ? LoadImage(File.ReadAllBytes(path)) : null;
        }
    }

    /// <summary>The host's services: one stand-in answers for every contract it implements.</summary>
    private sealed class Services(object host, IEnumerable<Type> contracts) : IHostServices
    {
        private readonly HashSet<Type> _contracts = contracts.ToHashSet();

        public object? Resolve(Type serviceType) => _contracts.Contains(serviceType) ? host : null;
    }
}
