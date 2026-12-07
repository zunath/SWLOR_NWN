using System.Collections.Generic;

namespace SWLOR.Game.Contracts;

/// <summary>
/// Where the game builds of a hot reload tell the permanent host which of their reload steps failed: the build being replaced
/// its quiescence and carry steps, the build being activated its rerun boot handlers, adoption steps and players' restore
/// steps. The reload goes on (as the next handler of a boot script runs after one that threw), so the hosting package reports
/// it as applied; the host uses this to answer it as applied with errors instead. Text only: the host keeps no object of a
/// build. The host implements it once for the process and hands it to every generation through <c>IHostServices</c>; it is
/// called on the engine thread. A host started before this contract existed shares contracts without it, so a build names it
/// only in a method it calls inside a guard for the missing type.
/// </summary>
public interface IReloadActivationReport
{
    /// <summary>
    /// Records that the reload steps named in <paramref name="failedSteps"/> (<c>Namespace.Type.Method</c>) of generation
    /// <paramref name="generation"/> failed.
    /// </summary>
    void ReportFailedSteps(long generation, IReadOnlyList<string> failedSteps);
}
