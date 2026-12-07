using System.Text;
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

        private const string PasswordKey = "NWN_PLAYERPASSWORD";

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
        /// Reads a deployed debugserver folder. Returns null with a reason when it has not been
        /// deployed (a server build creates it) or cannot be read.
        /// </summary>
        public static LocalServerConfig? TryRead(string serverFolder, out string error)
        {
            error = string.Empty;
            var composeFile = Path.Combine(serverFolder, "docker-compose.yml");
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

            var envFile = Path.Combine(serverFolder, "swlor.env");
            string composeText;
            string[]? envLines;
            try
            {
                composeText = File.ReadAllText(composeFile);
                envLines = File.Exists(envFile) ? File.ReadAllLines(envFile) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = $"The local server's settings could not be read: {ex.Message}";
                return null;
            }

            var port = DefaultPort;
            var match = Regex.Match(composeText, "\"?(\\d+):\\d+/udp\"?");
            if (match.Success && int.TryParse(match.Groups[1].Value, out var parsed))
                port = parsed;

            var password = string.Empty;
            if (envLines != null && !TryReadEnvValue(envLines, PasswordKey, out password))
            {
                error = $"swlor.env's {PasswordKey} has a quote that is never closed.";
                return null;
            }

            return new LocalServerConfig(composeFile, DefaultProjectName, DefaultServerContainer, port, password);
        }

        /// <summary>
        /// Reads one variable from an env file the way Docker Compose does, so the client gets the
        /// password the server was given: single quotes are literal, double quotes take backslash
        /// escapes, an unquoted value ends at a <c> #</c> comment, and either quoted form may be
        /// followed by a comment. An absent variable reads as empty; false means an unclosed quote.
        /// </summary>
        public static bool TryReadEnvValue(IEnumerable<string> lines, string key, out string value)
        {
            value = string.Empty;
            foreach (var rawLine in lines)
            {
                var line = rawLine.TrimStart();
                if (line.StartsWith("export ", StringComparison.Ordinal))
                    line = line["export ".Length..].TrimStart();

                var equals = line.IndexOf('=');
                if (equals <= 0 || !line[..equals].TrimEnd().Equals(key, StringComparison.Ordinal))
                    continue;

                return TryParseEnvValue(line[(equals + 1)..], out value);
            }

            return true;
        }

        private static bool TryParseEnvValue(string raw, out string value)
        {
            var text = raw.TrimStart();
            if (text.Length > 0 && text[0] == '\'')
            {
                var end = text.IndexOf('\'', 1);
                value = end < 0 ? string.Empty : text[1..end];
                return end >= 0;
            }

            if (text.Length > 0 && text[0] == '"')
            {
                var builder = new StringBuilder();
                for (var i = 1; i < text.Length; i++)
                {
                    var character = text[i];
                    if (character == '"')
                    {
                        value = builder.ToString();
                        return true;
                    }

                    if (character == '\\' && i + 1 < text.Length)
                    {
                        // Compose keeps the backslash before an escape it does not recognize.
                        i++;
                        switch (text[i])
                        {
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case '\\':
                            case '"': builder.Append(text[i]); break;
                            default: builder.Append('\\').Append(text[i]); break;
                        }

                        continue;
                    }

                    builder.Append(character);
                }

                value = string.Empty;
                return false;
            }

            var comment = Regex.Match(text, "\\s#");
            value = (comment.Success ? text[..comment.Index] : text).Trim();
            return true;
        }
    }
}
