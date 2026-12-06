namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>Drives the local server through the <c>docker</c> command line.</summary>
    public sealed class DockerServerControl : ILocalServerControl
    {
        private static readonly TimeSpan QuickTimeout = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);

        private readonly IProcessRunner _runner;
        private readonly TimeSpan _readyTimeout;
        private readonly TimeSpan _quietPeriod;
        private readonly TimeSpan _pollInterval;

        public DockerServerControl(
            IProcessRunner runner,
            TimeSpan? readyTimeout = null,
            TimeSpan? quietPeriod = null,
            TimeSpan? pollInterval = null)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _readyTimeout = readyTimeout ?? TimeSpan.FromSeconds(120);
            _quietPeriod = quietPeriod ?? TimeSpan.FromSeconds(6);
            _pollInterval = pollInterval ?? TimeSpan.FromSeconds(2);
        }

        public async Task<string?> CheckDockerAsync()
        {
            var result = await TryRunAsync(new[] { "info", "--format", "{{.ServerVersion}}" }, QuickTimeout).ConfigureAwait(false);
            return result is { Succeeded: true }
                ? null
                : "Docker is not running or not installed. Start Docker Desktop and try again.";
        }

        public async Task<bool> IsServerRunningAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(
                new[] { "inspect", "--format", "{{.State.Running}}", config.ServerContainer }, QuickTimeout).ConfigureAwait(false);
            return result is { Succeeded: true } &&
                   result.Output.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<string?> StartAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(
                new[] { "compose", "-p", config.ProjectName, "-f", config.ComposeFile, "up", "-d" },
                StartTimeout, Path.GetDirectoryName(config.ComposeFile)).ConfigureAwait(false);
            return result is { Succeeded: true } ? null : $"docker compose up failed: {Describe(result)}";
        }

        public async Task<string?> RestartAsync(LocalServerConfig config)
        {
            var result = await TryRunAsync(new[] { "restart", config.ServerContainer }, StartTimeout).ConfigureAwait(false);
            return result is { Succeeded: true } ? null : $"docker restart failed: {Describe(result)}";
        }

        /// <summary>
        /// The server prints no single "ready" line this tool can rely on, so ready means: the
        /// container is running and its log has stopped growing for a quiet period.
        /// </summary>
        public async Task<string?> WaitUntilReadyAsync(LocalServerConfig config, CancellationToken cancellation)
        {
            var deadline = DateTime.UtcNow + _readyTimeout;
            var lastLength = -1;
            var lastChange = DateTime.UtcNow;
            while (DateTime.UtcNow < deadline)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!await IsServerRunningAsync(config).ConfigureAwait(false))
                    return "The server container stopped while starting. Check its logs with 'docker logs " +
                           config.ServerContainer + "'.";

                var logs = await TryRunAsync(new[] { "logs", config.ServerContainer }, QuickTimeout).ConfigureAwait(false);
                var length = logs?.Output.Length ?? 0;
                if (length != lastLength)
                {
                    lastLength = length;
                    lastChange = DateTime.UtcNow;
                }
                else if (DateTime.UtcNow - lastChange >= _quietPeriod)
                {
                    return null;
                }

                await Task.Delay(_pollInterval, cancellation).ConfigureAwait(false);
            }

            return $"The server did not finish starting within {_readyTimeout.TotalSeconds:0} seconds.";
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
