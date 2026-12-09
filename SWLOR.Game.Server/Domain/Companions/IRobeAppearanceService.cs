using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The robe styles a modular body can show and the repair of armor that names one it cannot. The style filter stays static on
    /// <see cref="RobeAppearanceService"/>. Static code reaches the container's instance through <c>GameServices.RobeAppearance</c>.
    /// </summary>
    public interface IRobeAppearanceService
    {
        /// <summary>The robe styles that have a model for the creature's body; zero always stays.</summary>
        IReadOnlyList<int> GetAvailableStyles(uint creature, IEnumerable<int> styles);

        /// <summary>Sets the worn armor's robe to zero when the wearer's body has no model for it.</summary>
        bool RemoveUnavailableRobe(uint creature, uint item);
    }
}
