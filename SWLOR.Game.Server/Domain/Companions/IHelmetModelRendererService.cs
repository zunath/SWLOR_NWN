using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Renders a worn helmet through the head of a parts-based body and keeps the creature's own head size apart from the helmet scale
    /// the render adds. It also answers Character's head scale port (<see cref="IHeadScaleAppearance"/>), as the same instance. The
    /// questions that read no state (<c>ResolveHead</c>, <c>IsShownByOwner</c>, <c>SupportsRgb</c>, <c>RendersThroughHead</c> and the others)
    /// stay static on <see cref="HelmetModelRendererService"/>. Static code reaches the container's instance through
    /// <c>GameServices.HelmetModelRenderer</c>.
    /// </summary>
    public interface IHelmetModelRendererService : IHeadScaleAppearance
    {
        /// <summary>Applies the owner's show/hide choice. Every writer of a helmet's hidden flag other than the render-head projection goes through here.</summary>
        void SetShownByOwner(uint helmet, bool shown);

        /// <summary>Restores the native flag of a helmet that leaves the head slot while it renders through the head.</summary>
        void Release(uint helmet);

        /// <summary>Renders the worn helmet through the head, or restores the native helmet attachment.</summary>
        void Apply(uint creature, IReadOnlyList<TintMapMaterialSelection> selections);

        /// <summary>
        /// The creature's own head scale (for example a player's chosen head size). While a helmet renders through the head, the applied
        /// head transform also carries the helmet scale, so callers read and write head size through these members.
        /// </summary>
        float GetHeadScale(uint creature);
    }
}
