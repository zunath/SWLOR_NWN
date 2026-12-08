using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The active market categories. The handler and the two lists used to be static on the market buy window's view model and
    /// moved here unchanged; the event handler runs on the container's instance, and a hot reload reruns it.
    /// </summary>
    public class MarketCategoryService : IMarketCategoryService
    {
        private readonly IPlayerMarketService _playerMarket;
        private readonly List<MarketCategoryType> _categoryTypes = new();
        private readonly GuiBindingList<string> _categories = new();

        public MarketCategoryService(IPlayerMarketService playerMarket)
        {
            _playerMarket = playerMarket;
        }

        public IReadOnlyList<MarketCategoryType> CategoryTypes => _categoryTypes;

        public GuiBindingList<string> Categories => _categories;

        /// <summary>
        /// When the module loads, set up the category lists so they don't need
        /// to be initialized for every player.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void LoadCategories()
        {
            foreach (var (type, category) in _playerMarket.GetActiveCategories())
            {
                _categoryTypes.Add(type);
                _categories.Add(category.Name);
            }
        }
    }
}
