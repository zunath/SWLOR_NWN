using System.Text.RegularExpressions;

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
        /// Reads the deployed <c>debugserver</c> folder next to the module root. Returns null with a
        /// reason when it has not been deployed yet (a server build creates it).
        /// </summary>
        public static LocalServerConfig? TryRead(string moduleRoot, out string error)
        {
            error = string.Empty;
            var repoRoot = Directory.GetParent(moduleRoot)?.FullName;
            var composeFile = repoRoot == null ? null : Path.Combine(repoRoot, "debugserver", "docker-compose.yml");
            if (composeFile == null || !File.Exists(composeFile))
            {
                error = "The local server is not deployed: debugserver\\docker-compose.yml was not found. " +
                        "Build SWLOR.Game.Server once (or run the CLI deploy) to create it.";
                return null;
            }

            var port = DefaultPort;
            var match = Regex.Match(File.ReadAllText(composeFile), "\"?(\\d+):\\d+/udp\"?");
            if (match.Success && int.TryParse(match.Groups[1].Value, out var parsed))
                port = parsed;

            var password = string.Empty;
            var envFile = Path.Combine(Path.GetDirectoryName(composeFile)!, "swlor.env");
            if (File.Exists(envFile))
            {
                foreach (var line in File.ReadLines(envFile))
                {
                    const string key = "NWN_PLAYERPASSWORD=";
                    if (!line.StartsWith(key, StringComparison.Ordinal))
                        continue;

                    password = line[key.Length..].Trim().Trim('"');
                    break;
                }
            }

            return new LocalServerConfig(composeFile, DefaultProjectName, DefaultServerContainer, port, password);
        }
    }
}
