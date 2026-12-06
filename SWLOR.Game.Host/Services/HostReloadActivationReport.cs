using SWLOR.Game.Contracts;

namespace SWLOR.Game.Host.Services;

/// <summary>
/// The host's <see cref="IReloadActivationReport"/>: keeps the failed reload steps the latest activating generation reported
/// until the reload that activated it takes them for its receipt. The step names are copied into the host's own array, so no
/// object of the generation stays referenced. The generation reports on the engine thread; the reload takes them off it.
/// </summary>
public sealed class HostReloadActivationReport : IReloadActivationReport
{
    private readonly object _gate = new();
    private long _generation;
    private string[] _failedSteps = [];

    /// <inheritdoc/>
    public void ReportFailedSteps(long generation, IReadOnlyList<string> failedSteps)
    {
        ArgumentNullException.ThrowIfNull(failedSteps);
        var steps = failedSteps.Where(step => !string.IsNullOrWhiteSpace(step)).ToArray();
        lock (_gate)
        {
            _generation = generation;
            _failedSteps = steps;
        }
    }

    /// <summary>
    /// The failed steps <paramref name="generation"/> reported, or none, and forgets what was reported: a report is read
    /// once, by the reload that activated the generation.
    /// </summary>
    public IReadOnlyList<string> Take(long generation)
    {
        lock (_gate)
        {
            var steps = _generation == generation ? _failedSteps : [];
            _generation = 0;
            _failedSteps = [];
            return steps;
        }
    }
}
