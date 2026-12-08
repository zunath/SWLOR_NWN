using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The active market categories, set up once so the market window does not build them for every player. Static callers reach
    /// the container's instance through <c>GameServices.MarketCategory</c>; the event handler is on <see cref="MarketCategoryService"/>.
    /// </summary>
    public interface IMarketCategoryService
    {
        /// <summary>The active categories, in the order the market lists them.</summary>
        IReadOnlyList<MarketCategoryType> CategoryTypes { get; }

        /// <summary>
        /// The names of <see cref="CategoryTypes"/>, in the same order: the one list every market window binds its category names to.
        /// </summary>
        GuiBindingList<string> Categories { get; }

        /// <summary>
        /// When the module loads, set up the category lists so they don't need
        /// to be initialized for every player.
        /// </summary>
        void LoadCategories();
    }
}
