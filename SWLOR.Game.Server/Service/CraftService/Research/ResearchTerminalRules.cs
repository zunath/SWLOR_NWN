using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.CraftService.Research;

/// <summary>
/// Which saved research job a player reaches at a terminal. A job whose recipe the running build does not define (one kept through
/// a rollback that kept the database) is dormant: it holds no terminal, blocks no one and is never resumed, completed or cancelled
/// here. Its record, blueprint copy and what its owner paid stay saved, so a build that defines the recipe again finishes it as
/// normal. Once it does, a terminal can hold more than one job; each owner always reaches their own, so no owner waits on another
/// to collect.
/// </summary>
public static class ResearchTerminalRules
{
    /// <summary>The message a dormant job's owner gets at its terminal.</summary>
    public const string DormantJobMessage =
        "Your research job on this terminal uses a recipe this server version does not have, so it cannot be resumed here. " +
        "It stays saved, with everything you put into it, and can be finished once the recipe returns.";

    /// <summary>
    /// The job that holds the terminal: the oldest job whose recipe the build defines, or null when there is none and the
    /// terminal is free. Dormant jobs are passed over.
    /// </summary>
    public static ResearchJob SelectActiveJob(IEnumerable<ResearchJob> jobs, Func<RecipeType, bool> isRecipeDefined) =>
        Live(jobs, isRecipeDefined).FirstOrDefault();

    /// <summary>
    /// The job the player reaches at the terminal: of their own jobs whose recipe the build defines, the one that finishes first,
    /// else the terminal's
    /// active job (<see cref="SelectActiveJob"/>), which may be another player's, or null when the terminal is free.
    /// </summary>
    public static ResearchJob SelectJobFor(IEnumerable<ResearchJob> jobs, string playerId, Func<RecipeType, bool> isRecipeDefined)
    {
        var live = Live(jobs, isRecipeDefined);
        // Of the player's own jobs, the one that finishes first: a job that is ready to collect is never held behind an older,
        // slower one of theirs that became live again.
        var own = live
            .Where(job => job.PlayerId == playerId)
            .OrderBy(job => job.DateCompleted)
            .ThenBy(job => job.DateStarted)
            .ThenBy(job => job.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        return own ?? live.FirstOrDefault();
    }

    private static List<ResearchJob> Live(IEnumerable<ResearchJob> jobs, Func<RecipeType, bool> isRecipeDefined) =>
        (jobs ?? Enumerable.Empty<ResearchJob>())
        .Where(job => job != null && isRecipeDefined(job.Recipe))
        .OrderBy(job => job.DateStarted)
        .ThenBy(job => job.Id, StringComparer.Ordinal)
        .ToList();

    /// <summary>
    /// The player's jobs that count toward their concurrent-job limit when starting a job at this terminal: every job on another
    /// terminal, and a dormant job (recipe not defined on this build) on this one too, since a build that defines the recipe
    /// again serves it and the player must never be over the limit then.
    /// </summary>
    public static int CountTowardJobLimit(
        IEnumerable<ResearchJob> playerJobs,
        string terminalPropertyId,
        Func<RecipeType, bool> isRecipeDefined) =>
        (playerJobs ?? Enumerable.Empty<ResearchJob>())
        .Count(job => job != null && (job.ParentPropertyId != terminalPropertyId || !isRecipeDefined(job.Recipe)));

    /// <summary>The player's dormant jobs among the terminal's jobs: the ones whose recipe the build does not define.</summary>
    public static IReadOnlyList<ResearchJob> DormantJobsOwnedBy(
        IEnumerable<ResearchJob> jobs,
        string playerId,
        Func<RecipeType, bool> isRecipeDefined) =>
        (jobs ?? Enumerable.Empty<ResearchJob>())
        .Where(job => job != null && job.PlayerId == playerId && !isRecipeDefined(job.Recipe))
        .ToList();
}
