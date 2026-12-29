using System.Diagnostics;

namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>Starts the NWN:EE client as a detached process; the production <see cref="IGameClientLauncher"/>.</summary>
    public sealed class ProcessGameClientLauncher : IGameClientLauncher
    {
        public void Launch(string clientPath, IReadOnlyList<string> arguments)
        {
            var startInfo = new ProcessStartInfo(clientPath)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(clientPath) ?? string.Empty
            };
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException($"'{clientPath}' did not start.");
        }
    }
}
