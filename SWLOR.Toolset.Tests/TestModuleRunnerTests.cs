using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Services.TestModule;

namespace SWLOR.Toolset.Tests
{
    [TestFixture]
    public class TestModuleRunnerTests
    {
        private string _repo = string.Empty;
        private string _moduleRoot = string.Empty;
        private List<string> _steps = null!;
        private Fakes _fakes = null!;

        private sealed class Fakes : ILocalServerControl, IGameClientLauncher
        {
            public List<string> Steps { get; init; } = null!;
            public string? DockerError;
            public bool? Running = false;
            public string? StartError, RestartError, ReadyError;
            public string[]? LaunchedWith;
            public string? LaunchedPath;

            public Task<string?> CheckDockerAsync() { Steps.Add("docker"); return Task.FromResult(DockerError); }
            public string? RunningFrom;
            public Task<bool?> IsServerRunningAsync(LocalServerConfig config) => Task.FromResult(Running);
            public Task<string?> ServerFolderAsync(LocalServerConfig config) => Task.FromResult<string?>(RunningFrom ?? config.Folder);
            public int ResolvedPort = 5122;
            public string ResolvedPassword = "pw1";
            public string? ResolveError;
            public bool AdminKey;
            public string DmPassword = "";
            public string? ResolvedFrom;
            public Task<(LocalServerConfig? Config, string Error)> ResolveConfigAsync(LocalServerConfig config)
            {
                ResolvedFrom = config.Folder;
                return Task.FromResult<(LocalServerConfig?, string)>(ResolveError != null
                    ? (null, ResolveError)
                    : (config with { Port = ResolvedPort, Password = ResolvedPassword, DmPassword = DmPassword, HasAdminKey = AdminKey }, string.Empty));
            }
            public Task<string?> StartAsync(LocalServerConfig config) { Steps.Add("start"); return Task.FromResult(StartError); }
            public Task<string?> RestartAsync(LocalServerConfig config) { Steps.Add("restart"); return Task.FromResult(RestartError); }
            public Task<string?> WaitUntilReadyAsync(LocalServerConfig config, CancellationToken cancellation) { Steps.Add("ready"); return Task.FromResult(ReadyError); }
            public void Launch(string clientPath, IReadOnlyList<string> arguments)
            {
                Steps.Add("launch");
                LaunchedPath = clientPath;
                LaunchedWith = arguments.ToArray();
            }
        }

        [SetUp]
        public void SetUp()
        {
            _repo = Path.Combine(Path.GetTempPath(), "swlor-testmod-" + Guid.NewGuid().ToString("N"));
            _moduleRoot = Path.Combine(_repo, "Module");
            Directory.CreateDirectory(_moduleRoot);
            Directory.CreateDirectory(Path.Combine(_repo, "debugserver", "modules"));
            File.WriteAllText(Path.Combine(_repo, "debugserver", "docker-compose.yml"),
                "services:\n    swlor-server:\n        ports:\n            - \"5122:5121/udp\"\n");
            _steps = new List<string>();
            _fakes = new Fakes { Steps = _steps };
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_repo, recursive: true);

        private TestModuleRunner Runner(
            bool saveOk = true, bool packOk = true, string? client = "C:\\nwn\\nwmain.exe", bool moduleOpen = true,
            bool serverFound = true, string? serverFolder = null,
            Func<string, string, Task<string?>>? prepare = null) =>
            new(
                saveAll: () => { _steps.Add("save"); return Task.FromResult(saveOk); },
                pack: folder => { _steps.Add("pack"); PackedTo = folder; return Task.FromResult(packOk); },
                moduleRoot: () => moduleOpen ? _moduleRoot : null,
                resolveServerFolder: root => Task.FromResult(
                    serverFound ? serverFolder ?? LocalServerConfig.ResolveFolder(root, null) : null),
                resolveClient: () => { _steps.Add("client"); return Task.FromResult(client); },
                server: _fakes,
                launcher: _fakes,
                log: line => _steps.Add("log:" + line),
                prepare: prepare);

        private string? PackedTo;

        private string[] Actions => _steps.Where(s => !s.StartsWith("log:")).ToArray();
        private string LastLog => _steps.Last(s => s.StartsWith("log:"));

        [Test]
        public async Task RunningServerIsRestartedAfterTheSavePackAndTheClientLaunchesLast()
        {
            _fakes.Running = true;

            (await Runner().RunAsync()).Should().BeTrue();

            Actions.Should().Equal("client", "docker", "save", "pack", "restart", "ready", "launch");
            _fakes.LaunchedPath.Should().Be("C:\\nwn\\nwmain.exe");
            _fakes.LaunchedWith.Should().Equal("+connect", "127.0.0.1:5122", "+password", "pw1");
        }

        [Test]
        public async Task AStoppedServerIsStartedInsteadOfRestarted()
        {
            _fakes.Running = false;

            (await Runner().RunAsync()).Should().BeTrue();

            Actions.Should().Equal("client", "docker", "save", "pack", "start", "ready", "launch");
        }

        [Test]
        public async Task FirstTestPreparesTheChosenServerBeforeComposeAndStopsForMissingClientContent()
        {
            var compose = Path.Combine(_repo, "debugserver", "docker-compose.yml");
            File.Delete(compose);
            var runner = Runner(prepare: (module, folder) =>
            {
                module.Should().Be(_moduleRoot);
                folder.Should().Be(Path.GetDirectoryName(compose));
                _steps.Add("prepare");
                File.WriteAllText(compose, "services: {}");
                return Task.FromResult<string?>("Missing client HAKs");
            });
            (await runner.RunAsync()).Should().BeFalse();
            Actions.Should().Equal("client", "docker", "prepare");
            runner.LastError.Should().Be("Missing client HAKs");

            (await Runner().RunAsync()).Should().BeTrue();
            PackedTo.Should().Be(Path.GetDirectoryName(compose));
        }

        [Test]
        public async Task DmModeUsesTheDmPasswordAndKeepsItOutOfTheLog()
        {
            _fakes.AdminKey = true;
            _fakes.DmPassword = "dm credential";
            (await Runner().RunAsync(asDm: true)).Should().BeTrue();
            _fakes.LaunchedWith.Should().Equal("-dmc", "+connect", "127.0.0.1:5122", "+password", "dm credential");
            _steps.Should().NotContain(step => step.Contains("dm credential"));
        }

        [TestCase(true, "")]
        [TestCase(false, "example")]
        public async Task IncompleteDmSetupExplainsTheLocalFileAndDoesNotPack(bool adminKey, string password)
        {
            _fakes.AdminKey = adminKey;
            _fakes.DmPassword = password;
            var runner = Runner();
            (await runner.RunAsync(asDm: true)).Should().BeFalse();
            runner.LastError.Should().Contain(Path.Combine(_repo, "debugserver", "swlor.env"))
                .And.Contain("SWLOR_SUPER_ADMIN_CD_KEY").And.Contain("NWN_DMPASSWORD");
            Actions.Should().Equal("client", "docker");
        }

        [Test]
        public async Task NoModuleStopsBeforeAnyStep()
        {
            (await Runner(moduleOpen: false).RunAsync()).Should().BeFalse();

            Actions.Should().BeEmpty();
            LastLog.Should().Contain("No module is open");
        }

        [Test]
        public async Task AMissingDebugServerFolderStopsBeforeSavingOrPacking()
        {
            File.Delete(Path.Combine(_repo, "debugserver", "docker-compose.yml"));

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker");
            LastLog.Should().Contain("No local server is deployed");
        }

        [Test]
        public async Task NoServerFolderFoundOrChosenStopsBeforeSavingOrPacking()
        {
            (await Runner(serverFound: false).RunAsync()).Should().BeFalse();

            Actions.Should().BeEmpty();
            LastLog.Should().Contain("No local SWLOR server was found or chosen").And.Contain("Open the repository module");
        }

        [Test]
        public async Task AServerFolderOutsideTheWorkspaceIsUsed()
        {
            // A downloaded workspace has no debugserver beside it; the builder points at one elsewhere.
            var elsewhere = Path.Combine(_repo, "elsewhere", "debugserver");
            Directory.CreateDirectory(Path.Combine(elsewhere, "modules"));
            File.WriteAllText(Path.Combine(elsewhere, "docker-compose.yml"), "services: {}\n");
            Directory.Delete(Path.Combine(_repo, "debugserver"), recursive: true);
            _fakes.ResolvedPort = 5199;
            _fakes.ResolvedPassword = string.Empty;

            (await Runner(serverFolder: elsewhere).RunAsync()).Should().BeTrue();

            _fakes.ResolvedFrom.Should().Be(elsewhere);
            _fakes.LaunchedWith.Should().Equal("+connect", "127.0.0.1:5199");
            PackedTo.Should().Be(elsewhere, "the pack deploys to the server Test Module runs");
        }

        [Test]
        public async Task AServerWithoutAModulesFolderStopsBeforeSavingOrPacking()
        {
            // Pack could not deploy into it, so the server would run an old module.
            Directory.Delete(Path.Combine(_repo, "debugserver", "modules"));

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker");
            LastLog.Should().Contain("has no modules folder");
        }

        [Test]
        public async Task AServerRunningFromAnotherFolderIsNotRestarted()
        {
            _fakes.Running = true;
            _fakes.RunningFrom = Path.Combine(_repo, "other", "debugserver");

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker", "save", "pack");
            LastLog.Should().Contain("was created from").And.Contain("Stop the other local server");
        }

        [Test]
        public void FolderComparisonIgnoresTrailingSeparators()
        {
            var folder = Path.Combine(_repo, "debugserver");

            LocalServerConfig.IsSameFolder(folder + Path.DirectorySeparatorChar, folder).Should().BeTrue();
            LocalServerConfig.IsSameFolder(Path.Combine(_repo, "other"), folder).Should().BeFalse();
            if (OperatingSystem.IsWindows())
                LocalServerConfig.IsSameFolder(folder.ToUpperInvariant(), folder).Should().BeTrue();
        }

        [Test]
        public void TheConfiguredServerFolderWinsOverTheOneBesideTheModule()
        {
            LocalServerConfig.ResolveFolder(_moduleRoot, "  D:\\server\\debugserver ")
                .Should().Be("D:\\server\\debugserver");
            LocalServerConfig.ResolveFolder(_moduleRoot, " ")
                .Should().Be(Path.Combine(_repo, "debugserver"));
            LocalServerConfig.IsServerFolder(Path.Combine(_repo, "debugserver")).Should().BeTrue();
            LocalServerConfig.IsServerFolder(Path.Combine(_repo, "missing")).Should().BeFalse();
        }

        [Test]
        public void ACheckoutNeverDeploysIntoAPreviouslyChosenWorkspaceServer()
        {
            Directory.CreateDirectory(Path.Combine(_repo, "SWLOR.CLI"));
            File.WriteAllText(Path.Combine(_repo, "SWLOR.CLI", "SWLOR.CLI.csproj"), "");
            LocalServerConfig.ResolveFolder(_moduleRoot, Path.Combine(_repo, "other", "debugserver"))
                .Should().Be(Path.Combine(_repo, "debugserver"));
        }

        [Test]
        public async Task NoGameClientStopsBeforePacking()
        {
            (await Runner(client: null).RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client");
            LastLog.Should().Contain("game client");
        }

        [Test]
        public async Task AnUnknownServerStateNeitherStartsNorRestartsIt()
        {
            _fakes.Running = null;

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker", "save", "pack");
            LastLog.Should().Contain("Could not read whether the local server is running");
        }

        [Test]
        public async Task DockerNotRunningStopsBeforePackingAndLaunchesNothing()
        {
            _fakes.DockerError = "Docker is not running or not installed. Start Docker Desktop and try again.";

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker");
            LastLog.Should().Contain("Docker is not running");
        }

        [Test]
        public async Task ASaveFailureStopsBeforePacking()
        {
            (await Runner(saveOk: false).RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker", "save");
            LastLog.Should().Contain("could not be saved");
        }

        [Test]
        public async Task APackFailureStopsBeforeTouchingTheServer()
        {
            (await Runner(packOk: false).RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker", "save", "pack");
            LastLog.Should().Contain("Packing the module failed");
        }

        [TestCase("start")]
        [TestCase("restart")]
        [TestCase("ready")]
        public async Task AServerFailureNeverLaunchesTheClient(string failingStep)
        {
            _fakes.Running = failingStep == "restart";
            if (failingStep == "start") _fakes.StartError = "compose failed";
            if (failingStep == "restart") _fakes.RestartError = "restart failed";
            if (failingStep == "ready") _fakes.ReadyError = "never ready";

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().NotContain("launch");
            _fakes.LaunchedPath.Should().BeNull();
            LastLog.Should().Contain("stopped").And.Contain(failingStep == "start" ? "compose failed" :
                failingStep == "restart" ? "restart failed" : "never ready");
        }

        [Test]
        public async Task ALaunchExceptionIsReportedNotThrown()
        {
            var runner = new TestModuleRunner(
                () => Task.FromResult(true), _ => Task.FromResult(true), () => _moduleRoot,
                root => Task.FromResult(LocalServerConfig.ResolveFolder(root, null)),
                () => Task.FromResult<string?>("C:\\x\\nwmain.exe"), _fakes, new ThrowingLauncher(),
                line => _steps.Add("log:" + line));

            (await runner.RunAsync()).Should().BeFalse();

            LastLog.Should().Contain("could not be launched").And.Contain("boom");
        }

        private sealed class ThrowingLauncher : IGameClientLauncher
        {
            public void Launch(string clientPath, IReadOnlyList<string> arguments) =>
                throw new InvalidOperationException("boom");
        }

        [Test]
        [NonParallelizable]
        public void ARelativeServerFolderGivesComposeAnAbsoluteFile()
        {
            var previousDirectory = Directory.GetCurrentDirectory();
            LocalServerConfig? config;
            try
            {
                Directory.SetCurrentDirectory(_repo);
                config = LocalServerConfig.TryRead("debugserver", out _);
            }
            finally { Directory.SetCurrentDirectory(previousDirectory); }

            config.Should().NotBeNull();
            Path.IsPathFullyQualified(config!.ComposeFile).Should().BeTrue();
            config.ComposeFile.Should().Be(Path.Combine(_repo, "debugserver", "docker-compose.yml"));
            config.Folder.Should().Be(Path.Combine(_repo, "debugserver"));
        }

        [Test]
        public void TheFolderCheckGivesTheRunnersDefaultsUntilComposeFillsThemIn()
        {
            var config = LocalServerConfig.TryRead(Path.Combine(_repo, "debugserver"), out _)!;

            config.Port.Should().Be(5121);
            config.Password.Should().BeEmpty();
            config.ProjectName.Should().Be("debugserver");
            config.ServerContainer.Should().Be("debugserver-swlor-server-1");
            config.ClientArguments().Should().Equal("+connect", "127.0.0.1:5121");
        }

        [Test]
        public async Task SettingsComposeCannotRenderStopBeforeSavingOrPacking()
        {
            _fakes.ResolveError = "docker compose could not read the server's settings: bad interpolation";

            (await Runner().RunAsync()).Should().BeFalse();

            Actions.Should().Equal("client", "docker");
            LastLog.Should().Contain("bad interpolation");
        }
    }

    [TestFixture]
    public class DockerServerControlTests
    {
        private sealed class FakeRunner : IProcessRunner
        {
            public List<string> Calls { get; } = new();
            public Func<IReadOnlyList<string>, ProcessResult> Respond = _ => new ProcessResult(0, "");

            public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string? workingDirectory, TimeSpan timeout)
            {
                Calls.Add(fileName + " " + string.Join(' ', arguments));
                return Task.FromResult(Respond(arguments));
            }
        }

        private static readonly LocalServerConfig Config =
            new("C:\\repo\\debugserver\\docker-compose.yml", "debugserver", "debugserver-swlor-server-1", 5121, "");

        [Test]
        public async Task DockerErrorsAndMissingDockerBothReportNotRunning()
        {
            var runner = new FakeRunner { Respond = _ => new ProcessResult(1, "Cannot connect") };
            (await new DockerServerControl(runner).CheckDockerAsync()).Should().Contain("Docker is not running");

            var missing = new ThrowingRunner();
            (await new DockerServerControl(missing).CheckDockerAsync()).Should().Contain("Docker is not running");

            (await new DockerServerControl(new FakeRunner()).CheckDockerAsync()).Should().BeNull();
        }

        private sealed class ThrowingRunner : IProcessRunner
        {
            public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string? workingDirectory, TimeSpan timeout) =>
                throw new System.ComponentModel.Win32Exception("not found");
        }

        [Test]
        public async Task RunningIsReadFromTheContainerState()
        {
            var runner = new FakeRunner { Respond = _ => new ProcessResult(0, "true\n") };
            (await new DockerServerControl(runner).IsServerRunningAsync(Config)).Should().BeTrue();
            runner.Calls.Single().Should().Be("docker inspect --format {{.State.Running}} debugserver-swlor-server-1");

            var stopped = new FakeRunner { Respond = _ => new ProcessResult(0, "false\n") };
            (await new DockerServerControl(stopped).IsServerRunningAsync(Config)).Should().BeFalse();

            var absent = new FakeRunner { Respond = _ => new ProcessResult(1, "Error: No such object: debugserver-swlor-server-1") };
            (await new DockerServerControl(absent).IsServerRunningAsync(Config)).Should().BeFalse("a container never created is not running");

            var failing = new FakeRunner { Respond = _ => new ProcessResult(1, "permission denied") };
            (await new DockerServerControl(failing).IsServerRunningAsync(Config)).Should().BeNull("an inspect error leaves the state unknown");
            (await new DockerServerControl(new ThrowingRunner()).IsServerRunningAsync(Config)).Should().BeNull();
        }

        [Test]
        public async Task TheServerFolderIsReadFromTheComposeWorkingDirectoryLabel()
        {
            var runner = new FakeRunner { Respond = _ => new ProcessResult(0, "C:\\repo\\debugserver\n") };
            (await new DockerServerControl(runner).ServerFolderAsync(Config)).Should().Be("C:\\repo\\debugserver");
            runner.Calls.Single().Should().Be(
                "docker inspect --format {{index .Config.Labels \"com.docker.compose.project.working_dir\"}} debugserver-swlor-server-1");

            var unlabelled = new FakeRunner { Respond = _ => new ProcessResult(0, "<no value>\n") };
            (await new DockerServerControl(unlabelled).ServerFolderAsync(Config)).Should().BeNull();

            var failing = new FakeRunner { Respond = _ => new ProcessResult(1, "Error: No such object") };
            (await new DockerServerControl(failing).ServerFolderAsync(Config)).Should().BeNull();
            (await new DockerServerControl(new ThrowingRunner()).ServerFolderAsync(Config)).Should().BeNull();
        }

        [Test]
        public async Task AFailedLogReadOrUnknownStateIsNeverReady()
        {
            var noLogs = new FakeRunner
            {
                Respond = args => args[0] == "inspect" ? new ProcessResult(0, "true") : new ProcessResult(1, "log driver error")
            };
            (await new DockerServerControl(noLogs, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10))
                .WaitUntilReadyAsync(Config, CancellationToken.None)).Should().Contain("log driver error");

            var unknown = new FakeRunner { Respond = _ => new ProcessResult(1, "permission denied") };
            (await new DockerServerControl(unknown, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10))
                .WaitUntilReadyAsync(Config, CancellationToken.None)).Should().Contain("Could not read the state");
        }

        [Test]
        public async Task StartUsesTheDebugServerComposeProjectAndRestartAppliesItFirst()
        {
            var runner = new FakeRunner();
            var control = new DockerServerControl(runner);

            (await control.StartAsync(Config)).Should().BeNull();
            (await control.RestartAsync(Config)).Should().BeNull();

            // Compose recreates the server when its file changed (a new port, say); restart loads the module.
            runner.Calls.Should().Equal(
                "docker compose -p debugserver -f C:\\repo\\debugserver\\docker-compose.yml up -d swlor-server",
                "docker compose -p debugserver -f C:\\repo\\debugserver\\docker-compose.yml up -d swlor-server",
                "docker restart debugserver-swlor-server-1");

            runner.Respond = _ => new ProcessResult(1, "boom");
            (await control.StartAsync(Config)).Should().Contain("boom");
            runner.Calls.Clear();
            (await control.RestartAsync(Config)).Should().Contain("docker compose up failed").And.Contain("boom");
            runner.Calls.Should().ContainSingle("a failed reconcile does not restart the old container");
        }

        [Test]
        public async Task ThePortAndPasswordComeFromTheResolvedComposeProject()
        {
            const string rendered = """
                {"name":"debugserver","services":{"swlor-server":{
                  "environment":{"NWN_PLAYERPASSWORD":"from-interpolation","NWN_DMPASSWORD":"dm-only","SWLOR_SUPER_ADMIN_CD_KEY":"ABCD1234"},
                  "ports":[{"mode":"ingress","target":5121,"published":"5199","protocol":"udp"}]}}}
                """;
            // Compose prints warnings on standard error; only standard output is parsed.
            var runner = new FakeRunner
            {
                Respond = _ => new ProcessResult(0, "level=warning msg=\"version is obsolete\"\n" + rendered, rendered)
            };

            var (config, error) = await new DockerServerControl(runner).ResolveConfigAsync(Config);

            error.Should().BeEmpty();
            config!.Port.Should().Be(5199);
            config.Password.Should().Be("from-interpolation");
            config.HasAdminKey.Should().BeTrue();
            config.ClientArguments(true).Should().Equal("-dmc", "+connect", "127.0.0.1:5199", "+password", "dm-only");
            config.ClientArguments().Should().Equal("+connect", "127.0.0.1:5199", "+password", "from-interpolation");
            runner.Calls.Single().Should().Be(
                "docker compose -p debugserver -f C:\\repo\\debugserver\\docker-compose.yml config --format json");
        }

        [Test]
        public async Task ANumericPortAndAnAbsentPasswordAreRead()
        {
            const string rendered = """
                {"services":{"swlor-server":{"ports":[{"target":8081,"published":8081,"protocol":"tcp"},
                  {"target":5121,"published":5123,"protocol":"udp"}]}}}
                """;
            var runner = new FakeRunner { Respond = _ => new ProcessResult(0, rendered, rendered) };

            var (config, _) = await new DockerServerControl(runner).ResolveConfigAsync(Config);

            config!.Port.Should().Be(5123);
            config.Password.Should().BeEmpty();
        }

        [Test]
        public async Task ComposeFailuresAndAMissingServiceAreReported()
        {
            var failing = new FakeRunner { Respond = _ => new ProcessResult(1, "invalid interpolation format") };
            var (none, error) = await new DockerServerControl(failing).ResolveConfigAsync(Config);
            none.Should().BeNull();
            error.Should().Contain("invalid interpolation format");

            var empty = new FakeRunner { Respond = _ => new ProcessResult(0, "{\"services\":{}}", "{\"services\":{}}") };
            (await new DockerServerControl(empty).ResolveConfigAsync(Config)).Error.Should().Contain("has no swlor-server service");

            var garbled = new FakeRunner { Respond = _ => new ProcessResult(0, "not json", "not json") };
            (await new DockerServerControl(garbled).ResolveConfigAsync(Config)).Error.Should().Contain("could not be read");
        }

        [Test]
        public async Task ReadyRequiresTheCurrentBootsModuleLoadedMessage()
        {
            const string started = "2026-12-29T22:07:43.123456789Z";
            var polls = 0;
            var runner = new FakeRunner
            {
                Respond = args => args[0] == "inspect" ? new ProcessResult(0, started)
                    : new ProcessResult(0, ++polls < 3 ? "Loading..." : "Server: Module loaded")
            };
            var control = new DockerServerControl(runner, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10));

            (await control.WaitUntilReadyAsync(Config, CancellationToken.None)).Should().BeNull();
            polls.Should().Be(3);
            runner.Calls.Where(c => c.Contains("docker logs")).Should().OnlyContain(
                c => c.Contains("--since " + started));
        }

        [Test]
        public async Task AContainerThatStopsOrNeverSettlesIsReported()
        {
            var stopped = new FakeRunner { Respond = _ => new ProcessResult(0, "stopped") };
            (await new DockerServerControl(stopped, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10))
                .WaitUntilReadyAsync(Config, CancellationToken.None)).Should().Contain("stopped");

            var counter = 0;
            var chatty = new FakeRunner
            {
                Respond = args => args[0] == "inspect" ? new ProcessResult(0, "true") : new ProcessResult(0, new string('x', ++counter))
            };
            (await new DockerServerControl(chatty, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(5))
                .WaitUntilReadyAsync(Config, CancellationToken.None)).Should().Contain("did not finish starting");
        }
    }

    [TestFixture]
    public class GameClientLocatorTests
    {
        private string _dir = string.Empty;

        [SetUp]
        public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "swlor-client-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
        }

        [Test]
        public void ASavedClientPathWinsAndAnInstallRootYieldsItsWin32Client()
        {
            var exe = Path.Combine(_dir, "bin", "win32", "nwmain.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
            File.WriteAllBytes(exe, new byte[1]);
            var saved = Path.Combine(_dir, "custom.exe");
            File.WriteAllBytes(saved, new byte[1]);

            GameClientLocator.FindInInstall(_dir, System.Runtime.InteropServices.OSPlatform.Windows).Should().Be(exe);
            GameClientLocator.Resolve(saved, null).Should().Be(saved);
        }

        [Test]
        public void AnInstallWithEverySystemsClientYieldsOnlyThisSystemsOne()
        {
            var windows = Path.Combine(_dir, "bin", "win32", "nwmain.exe");
            var linux = Path.Combine(_dir, "bin", "linux-x86", "nwmain-linux");
            foreach (var exe in new[] { windows, linux })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
                File.WriteAllBytes(exe, new byte[1]);
            }

            GameClientLocator.FindInInstall(_dir, System.Runtime.InteropServices.OSPlatform.Linux).Should().Be(linux);
            GameClientLocator.FindInInstall(_dir, System.Runtime.InteropServices.OSPlatform.Windows).Should().Be(windows);
            GameClientLocator.FindInInstall(_dir, System.Runtime.InteropServices.OSPlatform.OSX)
                .Should().BeNull("another system's client is never launched");
        }

        [Test]
        public void ASavedPathThatNoLongerExistsIsNotReturned()
        {
            var missing = Path.Combine(_dir, "gone.exe");
            GameClientLocator.FindInInstall(_dir).Should().BeNull();
            GameClientLocator.FindInInstall("").Should().BeNull();
            GameClientLocator.Resolve(missing, Path.Combine(_dir, "nowhere")).Should().NotBe(missing);
        }
    }
}
