namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>The outcome of one external command.</summary>
    public sealed record ProcessResult(int ExitCode, string Output)
    {
        public bool Succeeded => ExitCode == 0;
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

        /// <summary>Brings the compose stack up. Returns null on success, else the reason.</summary>
        Task<string?> StartAsync(LocalServerConfig config);

        /// <summary>Restarts the running server container so it loads the freshly packed module. Null on success, else the reason.</summary>
        Task<string?> RestartAsync(LocalServerConfig config);

        /// <summary>Waits until the server has finished starting. Null when ready, else the reason.</summary>
        Task<string?> WaitUntilReadyAsync(LocalServerConfig config, CancellationToken cancellation);
    }
}
