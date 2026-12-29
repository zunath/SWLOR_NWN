namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>
    /// Build &gt; Test Module: save every open document, pack the module, make sure the local SWLOR
    /// server is running the new module, then launch the game client pointed at it. Every step reports
    /// to the Output panel, and a missing prerequisite stops the run before anything is launched.
    /// </summary>
    public sealed class TestModuleRunner
    {
        private readonly Func<Task<bool>> _saveAll;
        private readonly Func<string, Task<bool>> _pack;
        private readonly Func<string?> _moduleRoot;
        private readonly Func<string, Task<string?>> _resolveServerFolder;
        private readonly Func<Task<string?>> _resolveClient;
        private readonly ILocalServerControl _server;
        private readonly IGameClientLauncher _launcher;
        private readonly Action<string> _log;
        private readonly Func<string, string, Task<string?>>? _prepare;
        public string? LastError { get; private set; }

        public TestModuleRunner(
            Func<Task<bool>> saveAll,
            Func<string, Task<bool>> pack,
            Func<string?> moduleRoot,
            Func<string, Task<string?>> resolveServerFolder,
            Func<Task<string?>> resolveClient,
            ILocalServerControl server,
            IGameClientLauncher launcher,
            Action<string> log,
            Func<string, string, Task<string?>>? prepare = null)
        {
            _saveAll = saveAll ?? throw new ArgumentNullException(nameof(saveAll));
            _pack = pack ?? throw new ArgumentNullException(nameof(pack));
            _moduleRoot = moduleRoot ?? throw new ArgumentNullException(nameof(moduleRoot));
            _resolveServerFolder = resolveServerFolder ?? throw new ArgumentNullException(nameof(resolveServerFolder));
            _resolveClient = resolveClient ?? throw new ArgumentNullException(nameof(resolveClient));
            _server = server ?? throw new ArgumentNullException(nameof(server));
            _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
            _prepare = prepare;
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>Returns true when the client was launched.</summary>
        public async Task<bool> RunAsync(CancellationToken cancellation = default, bool asDm = false)
        {
            LastError = null;
            _log("[test] Test Module started.");

            // Cheap prerequisites first, so a missing client or a stopped Docker does not cost a pack.
            var moduleRoot = _moduleRoot();
            if (moduleRoot == null)
                return Stop("No module is open.");

            // A downloaded workspace has no debugserver beside it, so the folder can be chosen.
            var serverFolder = await _resolveServerFolder(moduleRoot).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(serverFolder))
                return Stop("No local SWLOR server was found or chosen. Test Module needs a deployed debugserver " +
                            "folder. Open the repository module and run Test Module once to create it, then choose it here.");

            _log($"[test] Editing {moduleRoot}. Deploying to {serverFolder}.");
            var clientPath = await _resolveClient().ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(clientPath))
                return Stop("No NWN:EE game client was found or chosen. Set it when Test Module asks, " +
                            "or put its nwmain.exe path in the toolset settings as gameClientPath.");

            var dockerError = await _server.CheckDockerAsync().ConfigureAwait(true);
            if (dockerError != null)
                return Stop(dockerError);

            if (_prepare != null)
            {
                var problem = await _prepare(moduleRoot, serverFolder).ConfigureAwait(true);
                if (problem != null) return Stop(problem);
            }
            var config = LocalServerConfig.TryRead(serverFolder, out var configError);
            if (config == null) return Stop(configError);

            // The client needs the port and password the server really gets, as Compose resolves them.
            var (resolved, resolveError) = await _server.ResolveConfigAsync(config).ConfigureAwait(true);
            if (resolved == null)
                return Stop(resolveError);
            config = resolved;
            if (asDm && (!config.HasAdminKey || string.IsNullOrWhiteSpace(config.DmPassword)))
                return Stop($"For DM testing, set NWN_DMPASSWORD and SWLOR_SUPER_ADMIN_CD_KEY in " +
                            $"{Path.Combine(config.Folder, "swlor.env")}. Use your 8-character public key from the local server's " +
                            "Joined as Player log entry. Never enter your private key. Test as a player first if needed.");

            _log("[test] Saving all open documents...");
            if (!await _saveAll().ConfigureAwait(true))
                return Stop("An open document could not be saved.");

            _log("[test] Packing the module...");
            // The pack deploys to the same folder the server is run from.
            if (!await _pack(serverFolder).ConfigureAwait(true))
                return Stop("Packing the module failed - see the pack output above.");

            cancellation.ThrowIfCancellationRequested();
            string? serverError;
            var running = await _server.IsServerRunningAsync(config).ConfigureAwait(true);
            if (running == null)
                return Stop("Could not read whether the local server is running, so it was neither started nor restarted. Check Docker and try again.");

            if (running == true)
            {
                // A restart reuses the container as it was created, so it must be this folder's server.
                var runningFrom = await _server.ServerFolderAsync(config).ConfigureAwait(true);
                if (runningFrom == null)
                    return Stop($"Could not tell which folder the running server container {config.ServerContainer} " +
                                "was created from, so it was not restarted. Stop it and try again.");
                if (!LocalServerConfig.IsSameFolder(runningFrom, config.Folder))
                    return Stop($"The running server container {config.ServerContainer} was created from {runningFrom}, " +
                                $"not {config.Folder}. Stop the other local server and try again.");

                _log("[test] The local server is running; restarting it to load the packed module...");
                serverError = await _server.RestartAsync(config).ConfigureAwait(true);
            }
            else
            {
                _log("[test] The local server is not running; starting it...");
                serverError = await _server.StartAsync(config).ConfigureAwait(true);
            }

            if (serverError != null)
                return Stop(serverError);

            _log("[test] Waiting for the server to finish starting...");
            serverError = await _server.WaitUntilReadyAsync(config, cancellation).ConfigureAwait(true);
            if (serverError != null)
                return Stop(serverError);

            _log($"[test] Launching the game client against 127.0.0.1:{config.Port}...");
            try
            {
                _launcher.Launch(clientPath, config.ClientArguments(asDm));
            }
            catch (Exception exception)
            {
                return Stop($"The game client could not be launched: {exception.Message}");
            }

            _log("[test] Game client launched.");
            return true;
        }

        private bool Stop(string reason)
        {
            LastError = reason;
            _log($"[test] Test Module stopped: {reason}");
            return false;
        }
    }
}
