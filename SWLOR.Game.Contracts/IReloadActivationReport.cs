using System.Collections.Generic;

namespace SWLOR.Game.Contracts;

/// <summary>
/// Where a game build that activates by a hot reload tells the permanent host which of its reload steps failed: a rerun boot
/// handler, an adoption step or a players' restore step that threw. The activation goes on (as the next handler of a boot script
/// runs after one that threw), so the hosting package reports the reload as applied; the host uses this to answer it as applied
/// with errors instead. Text only: the host keeps no object of the build. The host implements it once for the process and hands
/// it to every generation through <c>IHostServices</c>; it is called on the engine thread.
/// </summary>
public interface IReloadActivationReport
{
    /// <summary>
    /// Records that generation <paramref name="generation"/> activated with the reload steps named in
    /// <paramref name="failedSteps"/> (<c>Namespace.Type.Method</c>) failed.
    /// </summary>
    void ReportFailedSteps(long generation, IReadOnlyList<string> failedSteps);
}
