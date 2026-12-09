using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The neck models a modular body can show and the repair of armor that names one it cannot. The pure model resolution stays static on
    /// <see cref="NeckAppearanceService"/>. Static code reaches the container's instance through <c>GameServices.NeckAppearance</c>.
    /// </summary>
    public interface INeckAppearanceService
    {
        /// <summary>The body model code of a parts-based creature (<c>pmh0</c>), or empty for any other creature.</summary>
        string GetBodyModel(uint creature, bool canonical = false);

        /// <summary>The neck model the creature shows for the style, or empty when its body has none.</summary>
        string GetModel(uint creature, int style);

        /// <summary>The styles that have a model for the creature's body; zero always stays.</summary>
        IReadOnlyList<int> GetAvailableStyles(uint creature, IEnumerable<int> styles);

        /// <summary>Sets the worn armor's neck to zero when the wearer's body has no model for it.</summary>
        bool RemoveUnavailableNeck(uint creature, uint item);
    }
}
