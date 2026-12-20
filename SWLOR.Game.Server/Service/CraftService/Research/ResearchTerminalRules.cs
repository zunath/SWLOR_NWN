using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.CraftService.Research;

/// <summary>
/// Which saved research job holds a terminal. A job whose recipe the running build does not define (one kept through a rollback
/// that kept the database) is dormant: it holds no terminal, blocks no one and is never resumed, completed or cancelled here. Its
/// record, blueprint copy and what its owner paid stay saved, so a build that defines the recipe again finishes it as normal.
/// </summary>
public static class ResearchTerminalRules
{
    /// <summary>The message a dormant job's owner gets at its terminal.</summary>
    public const string DormantJobMessage =
        "Your research job on this terminal uses a recipe this server version does not have, so it cannot be resumed here. " +
        "It stays saved, with its blueprint and the credits you paid, and can be finished once the recipe returns.";

    /// <summary>
    /// The job that holds the terminal: the oldest job whose recipe the build defines, or null when there is none and the
    /// terminal is free. Dormant jobs are passed over.
    /// </summary>
    public static ResearchJob SelectActiveJob(IEnumerable<ResearchJob> jobs, Func<RecipeType, bool> isRecipeDefined) =>
        (jobs ?? Enumerable.Empty<ResearchJob>())
        .Where(job => job != null && isRecipeDefined(job.Recipe))
        .OrderBy(job => job.DateStarted)
        .ThenBy(job => job.Id, StringComparer.Ordinal)
        .FirstOrDefault();

    /// <summary>The player's dormant jobs among the terminal's jobs: the ones whose recipe the build does not define.</summary>
    public static IReadOnlyList<ResearchJob> DormantJobsOwnedBy(
        IEnumerable<ResearchJob> jobs,
        string playerId,
        Func<RecipeType, bool> isRecipeDefined) =>
        (jobs ?? Enumerable.Empty<ResearchJob>())
        .Where(job => job != null && job.PlayerId == playerId && !isRecipeDefined(job.Recipe))
        .ToList();
}
