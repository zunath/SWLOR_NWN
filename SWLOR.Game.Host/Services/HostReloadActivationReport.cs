using SWLOR.Game.Contracts;

namespace SWLOR.Game.Host.Services;

/// <summary>
/// The host's <see cref="IReloadActivationReport"/>: keeps the failed reload steps the generations of a reload report (the
/// build it replaces, from its quiescence and carry steps, then the build it activates, from its rerun, adoption and restore
/// steps) until the reload takes them for its receipt. The step names are copied into the host's own list, so no object of a
/// generation stays referenced. The generations report on the engine thread; the reload takes them off it.
/// </summary>
public sealed class HostReloadActivationReport : IReloadActivationReport
{
    private readonly object _gate = new();
    private readonly List<(long Generation, string Step)> _reported = [];

    /// <inheritdoc/>
    public void ReportFailedSteps(long generation, IReadOnlyList<string> failedSteps)
    {
        ArgumentNullException.ThrowIfNull(failedSteps);
        lock (_gate)
        {
            foreach (var step in failedSteps)
            {
                if (!string.IsNullOrWhiteSpace(step))
                    _reported.Add((generation, step));
            }
        }
    }

    /// <summary>
    /// The failed steps the reload's two generations reported (<paramref name="previousGeneration"/>, the build it replaced, and
    /// <paramref name="activeGeneration"/>, the build it activated), each once, in the order they were reported, and forgets
    /// every report: a reload reads them once, whatever its outcome.
    /// </summary>
    public IReadOnlyList<string> Take(long? previousGeneration, long? activeGeneration)
    {
        lock (_gate)
        {
            var steps = _reported
                .Where(report => report.Generation == previousGeneration || report.Generation == activeGeneration)
                .Select(report => report.Step)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            _reported.Clear();
            return steps;
        }
    }
}
