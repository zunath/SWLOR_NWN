using System.Text.Json;

namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>Drives the local server through the <c>docker</c> command line.</summary>
    public sealed class DockerServerControl : ILocalServerControl
    {
        private static readonly TimeSpan QuickTimeout = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);

        private readonly IProcessRunner _runner;
        private readonly TimeSpan _readyTimeout;
        private readonly TimeSpan _pollInterval;

        public DockerServerControl(
            IProcessRunner runner,
            TimeSpan? readyTimeout = null,
            TimeSpan? pollInterval = null)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _readyTimeout = readyTimeout ?? TimeSpan.FromMinutes(15);
            _pollInterval = pollInterval ?? TimeSpan.FromSeconds(2);
        }

        public async Task<string?> CheckDockerAsync()
        {
            var result = await TryRunAsync(new[] { "info", "--format", "{{.ServerVersion}}" }, QuickTimeout).ConfigureAwait(false);
            return result is { Succeeded: true }
                ? null
                : "Docker is not running or not installed. Start Docker Desktop and try again.";
        }

        public async Task<bool?> IsServerRunningAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(
                new[] { "inspect", "--format", "{{.State.Running}}", config.ServerContainer }, QuickTimeout).ConfigureAwait(false);
            if (result is { Succeeded: true })
            {
                var state = result.Output.Trim();
                if (state.Equals("true", StringComparison.OrdinalIgnoreCase))
                    return true;
                return state.Equals("false", StringComparison.OrdinalIgnoreCase) ? false : null;
            }

            // A container that was never created is simply not running; any other failure leaves
            // its state unknown, and starting it then could leave a running server on the old module.
            return result != null && result.Output.Contains("No such", StringComparison.OrdinalIgnoreCase)
                ? false
                : null;
        }

        public async Task<string?> ServerFolderAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(
                new[] { "inspect", "--format", "{{index .Config.Labels \"com.docker.compose.project.working_dir\"}}", config.ServerContainer },
                QuickTimeout).ConfigureAwait(false);
            var folder = result is { Succeeded: true } ? result.Output.Trim() : string.Empty;
            return folder.Length == 0 || folder == "<no value>" ? null : folder;
        }

        public async Task<string?> StartAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(
                new[] { "compose", "-p", config.ProjectName, "-f", config.ComposeFile, "up", "-d", LocalServerConfig.ServerService },
                StartTimeout, Path.GetDirectoryName(config.ComposeFile)).ConfigureAwait(false);
            return result is { Succeeded: true } ? null : $"docker compose up failed: {Describe(result)}";
        }

        public async Task<(LocalServerConfig? Config, string Error)> ResolveConfigAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(
                new[] { "compose", "-p", config.ProjectName, "-f", config.ComposeFile, "config", "--format", "json" },
                QuickTimeout, config.Folder).ConfigureAwait(false);
            if (result is not { Succeeded: true })
                return (null, $"docker compose could not read the server's settings: {Describe(result)}");

            try
            {
                using var document = JsonDocument.Parse(result.Stdout);
                if (!document.RootElement.TryGetProperty("services", out var services) ||
                    !services.TryGetProperty(LocalServerConfig.ServerService, out var server))
                    return (null, $"{config.ComposeFile} has no {LocalServerConfig.ServerService} service.");

                var publicKey = Setting(server, "SWLOR_SUPER_ADMIN_CD_KEY");
                return (config with
                {
                    Port = PublishedUdpPort(server) ?? config.Port,
                    Password = Setting(server, LocalServerConfig.PasswordKey),
                    DmPassword = Setting(server, "NWN_DMPASSWORD"),
                    HasAdminKey = publicKey.Length == 8 && publicKey.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c))
                }, string.Empty);
            }
            catch (JsonException exception)
            {
                return (null, $"docker compose returned settings that could not be read: {exception.Message}");
            }
        }

        public async Task<string?> RestartAsync(LocalServerConfig config)
        {
            // A plain restart keeps the container as it was created, so apply the Compose file first:
            // it recreates the server only when its configuration (a port, say) changed.
            var error = await StartAsync(config).ConfigureAwait(false);
            if (error != null)
                return error;

            var result = await TryRunAsync(new[] { "restart", config.ServerContainer }, StartTimeout).ConfigureAwait(false);
            return result is { Succeeded: true } ? null : $"docker restart failed: {Describe(result)}";
        }

        private static int? PublishedUdpPort(JsonElement server)
        {
            if (!server.TryGetProperty("ports", out var ports) || ports.ValueKind != JsonValueKind.Array)
                return null;

            foreach (var port in ports.EnumerateArray())
            {
                if (port.ValueKind != JsonValueKind.Object ||
                    !port.TryGetProperty("protocol", out var protocol) ||
                    !string.Equals(protocol.GetString(), "udp", StringComparison.OrdinalIgnoreCase) ||
                    !port.TryGetProperty("published", out var published))
                    continue;

                if (published.ValueKind == JsonValueKind.Number && published.TryGetInt32(out var number))
                    return number;
                if (published.ValueKind == JsonValueKind.String && int.TryParse(published.GetString(), out var text))
                    return text;
            }

            return null;
        }

        private static string Setting(JsonElement server, string name) =>
            server.TryGetProperty("environment", out var environment) &&
            environment.ValueKind == JsonValueKind.Object &&
            environment.TryGetProperty(name, out var password) &&
            password.ValueKind == JsonValueKind.String
                ? password.GetString() ?? string.Empty
                : string.Empty;

        public async Task<string?> WaitUntilReadyAsync(LocalServerConfig config, CancellationToken cancellation)
        {
            var deadline = DateTime.UtcNow + _readyTimeout;
            while (DateTime.UtcNow < deadline)
            {
                cancellation.ThrowIfCancellationRequested();
                var state = await TryRunAsync(
                    ["inspect", "--format", "{{if .State.Running}}{{.State.StartedAt}}{{else}}stopped{{end}}",
                        config.ServerContainer], QuickTimeout).ConfigureAwait(false);
                if (state is not { Succeeded: true } || string.IsNullOrWhiteSpace(state.Stdout))
                    return "Could not read the state of the local server. Check Docker and try again.";
                if (state.Stdout.Trim() == "stopped")
                    return $"The server container stopped while starting. Check docker logs {config.ServerContainer}.";

                // Docker retains old boot messages across restarts, and a cold module can be silent for minutes.
                var logs = await TryRunAsync(
                    ["logs", "--since", state.Stdout.Trim(), config.ServerContainer], QuickTimeout).ConfigureAwait(false);
                if (logs is not { Succeeded: true })
                    return $"Could not read the server's log: {Describe(logs)}";
                if (logs.Output.Contains("Server: Module loaded", StringComparison.Ordinal))
                    return null;
                await Task.Delay(_pollInterval, cancellation).ConfigureAwait(false);
            }

            return $"The server did not finish starting within {_readyTimeout.TotalSeconds:0} seconds. Check docker logs {config.ServerContainer}.";
        }

        private async Task<ProcessResult?> TryRunAsync(
            IReadOnlyList<string> arguments, TimeSpan timeout, string? workingDirectory = null)
        {
            try
            {
                return await _runner.RunAsync("docker", arguments, workingDirectory, timeout).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Docker missing from PATH, or the command timed out: the callers report that.
                return null;
            }
        }

        private static string Describe(ProcessResult? result) =>
            result == null ? "the docker command could not run." : result.Output.Trim();
    }
}
