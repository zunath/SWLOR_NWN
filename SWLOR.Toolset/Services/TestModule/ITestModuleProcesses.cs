namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>
    /// The outcome of one external command: <see cref="Output"/> holds standard output and error as
    /// they arrived, <see cref="StandardOutput"/> standard output alone (for machine-read output).
    /// </summary>
    public sealed record ProcessResult(int ExitCode, string Output, string? StandardOutput = null)
    {
        public bool Succeeded => ExitCode == 0;

        /// <summary>Standard output alone, or the combined output when only that was recorded.</summary>
        public string Stdout => StandardOutput ?? Output;
    }

    /// <summary>Runs an external command to completion. Faked in tests so nothing real is started.</summary>
    public interface IProcessRunner
    {
        Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string? workingDirectory, TimeSpan timeout);
    }

    /// <summary>Starts the game client and does not wait for it. Faked in tests.</summary>
    public interface IGameClientLauncher
    {
        void Launch(string clientPath, IReadOnlyList<string> arguments);
    }

    /// <summary>Controls the local SWLOR server container.</summary>
    public interface ILocalServerControl
    {
        /// <summary>Null when the Docker engine answers; otherwise why it does not.</summary>
        Task<string?> CheckDockerAsync();

        /// <summary>
        /// Whether the server container is running: false when it is stopped or was never created,
        /// null when Docker could not report its state.
        /// </summary>
        Task<bool?> IsServerRunningAsync(LocalServerConfig config);

        /// <summary>
        /// The folder the server container was created from (its Compose working directory), or null
        /// when Docker could not report one.
        /// </summary>
        Task<string?> ServerFolderAsync(LocalServerConfig config);

        /// <summary>
        /// Reads the server's published UDP port and player password as Compose resolves them
        /// (interpolation and env files included). Returns the filled-in configuration, or null with
        /// the reason when Compose could not render the project.
        /// </summary>
        Task<(LocalServerConfig? Config, string Error)> ResolveConfigAsync(LocalServerConfig config);

        /// <summary>Brings the compose stack up. Returns null on success, else the reason.</summary>
        Task<string?> StartAsync(LocalServerConfig config);

        /// <summary>
        /// Applies the Compose file to the running server (recreating it when its configuration
        /// changed), then restarts it so it loads the freshly packed module. Null on success, else the reason.
        /// </summary>
        Task<string?> RestartAsync(LocalServerConfig config);

        /// <summary>Waits until the server has finished starting. Null when ready, else the reason.</summary>
        Task<string?> WaitUntilReadyAsync(LocalServerConfig config, CancellationToken cancellation);
    }
}
