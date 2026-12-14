namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>
    /// How the local SWLOR server is run: the repository's <c>debugserver</c> compose project, which
    /// SWLOR.Runner also uses (project <c>debugserver</c>, container <c>debugserver-swlor-server-1</c>).
    /// </summary>
    public sealed record LocalServerConfig(
        string ComposeFile,
        string ProjectName,
        string ServerContainer,
        int Port,
        string Password)
    {
        public const string DefaultProjectName = "debugserver";
        public const string DefaultServerContainer = "debugserver-swlor-server-1";
        public const int DefaultPort = 5121;

        /// <summary>The Compose service that runs the game server.</summary>
        public const string ServerService = "swlor-server";

        /// <summary>The server environment variable holding the player password.</summary>
        public const string PasswordKey = "NWN_PLAYERPASSWORD";

        /// <summary>The debugserver folder this configuration was read from.</summary>
        public string Folder => Path.GetDirectoryName(ComposeFile) ?? ComposeFile;

        /// <summary>Whether two folder paths name the same folder (case-insensitive on Windows).</summary>
        public static bool IsSameFolder(string first, string second)
        {
            static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(Normalize(first), Normalize(second), comparison);
        }

        /// <summary>The game client's command line for this server.</summary>
        public IReadOnlyList<string> ClientArguments()
        {
            var arguments = new List<string> { "+connect", $"127.0.0.1:{Port}" };
            if (!string.IsNullOrEmpty(Password))
            {
                arguments.Add("+password");
                arguments.Add(Password);
            }

            return arguments;
        }

        /// <summary>
        /// The debugserver folder Pack deploys to and Test Module runs: the configured folder when one
        /// is set, else the <c>debugserver</c> folder beside the module (a source checkout's layout).
        /// Null when neither can be named.
        /// </summary>
        public static string? ResolveFolder(string moduleRoot, string? configuredFolder)
        {
            if (!string.IsNullOrWhiteSpace(configuredFolder))
                return configuredFolder.Trim();

            var repoRoot = Directory.GetParent(moduleRoot)?.FullName;
            return repoRoot == null ? null : Path.Combine(repoRoot, "debugserver");
        }

        /// <summary>Whether the folder holds a deployed server, that is, its docker-compose.yml.</summary>
        public static bool IsServerFolder(string? folder) =>
            !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "docker-compose.yml"));

        /// <summary>
        /// Checks a deployed debugserver folder. Returns null with a reason when it has not been
        /// deployed (a server build creates it); the port and password are filled in later from Compose.
        /// </summary>
        public static LocalServerConfig? TryRead(string serverFolder, out string error)
        {
            error = string.Empty;
            // Absolute, because Compose runs from the server folder: a relative -f would be resolved a second time there.
            var composeFile = Path.GetFullPath(Path.Combine(serverFolder, "docker-compose.yml"));
            if (!File.Exists(composeFile))
            {
                error = $"No local server is deployed in {serverFolder}: it has no docker-compose.yml. " +
                        "Build SWLOR.Game.Server once in a source checkout (or run the CLI deploy) to create it.";
                return null;
            }

            // Pack deploys the module into this folder; without it the server would run an old module.
            if (!Directory.Exists(Path.Combine(serverFolder, "modules")))
            {
                error = $"The local server in {serverFolder} has no modules folder, so it cannot receive the packed " +
                        "module. Run the CLI's full deploy (-o) once to create it.";
                return null;
            }

            // The port and password come from Compose itself once Docker is known to answer
            // (ILocalServerControl.ResolveConfigAsync), so interpolation and env files match the server.
            return new LocalServerConfig(composeFile, DefaultProjectName, DefaultServerContainer, DefaultPort, string.Empty);
        }
    }
}
