using System.Diagnostics;
using System.Text;

namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>Runs real external commands; the production <see cref="IProcessRunner"/>.</summary>
    public sealed class SystemProcessRunner : IProcessRunner
    {
        public async Task<ProcessResult> RunAsync(
            string fileName, IReadOnlyList<string> arguments, string? workingDirectory, TimeSpan timeout)
        {
            var startInfo = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            if (!string.IsNullOrEmpty(workingDirectory))
                startInfo.WorkingDirectory = workingDirectory;
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);

            var output = new StringBuilder();
            var standardOutput = new StringBuilder();
            using var process = new Process { StartInfo = startInfo };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null)
                    return;
                lock (output)
                {
                    output.AppendLine(e.Data);
                    standardOutput.AppendLine(e.Data);
                }
            };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var cancellation = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (Exception) { /* Already gone. */ }
                throw new TimeoutException($"'{fileName}' did not finish within {timeout.TotalSeconds:0} seconds.");
            }

            lock (output)
                return new ProcessResult(process.ExitCode, output.ToString(), standardOutput.ToString());
        }
    }
}
