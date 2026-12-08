using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The help text of the DM command <c>/spawnegg help</c>: the beast types an egg can be spawned for, built once from the beast
    /// catalog. Static callers reach the container's instance through <c>GameServices.BeastEggHelp</c>; the event handler is on
    /// <see cref="BeastEggHelpService"/>.
    /// </summary>
    public interface IBeastEggHelpService
    {
        /// <summary>
        /// The lines <c>/spawnegg help</c> sends, in order: the usage, then the beast types by name, twenty to a line. Empty until
        /// the module cache handler has run.
        /// </summary>
        IReadOnlyList<string> SpawnBeastEggHelpMessages { get; }

        /// <summary>Builds the help lines from the beast types the beast catalog knows.</summary>
        void CacheSpawnBeastEggHelp();
    }
}
