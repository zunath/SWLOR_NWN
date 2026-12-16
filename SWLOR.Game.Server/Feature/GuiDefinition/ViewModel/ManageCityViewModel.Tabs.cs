using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public partial class ManageCityViewModel
    {
        public const string TabContentElement = "managecity_content";
        public const string CityTabPartial = "MANAGECITY_CITY";
        public const string EdictsTabPartial = "MANAGECITY_EDICTS";
        public const string SuccessionTabPartial = "MANAGECITY_SUCCESSION";
        public const string TreasuryTabPartial = "MANAGECITY_TREASURY";

        private const int CityTabId = 0;
        private const int EdictsTabId = 1;
        private const int SuccessionTabId = 2;
        private const int TreasuryTabId = 3;

        private static readonly GuiTabGroup<ManageCityViewModel, GuiPayloadBase> Tabs =
            new GuiTabGroup<ManageCityViewModel, GuiPayloadBase>()
                .AddTab(CityTabId, CityTabPartial)
                .AddTab(EdictsTabId, EdictsTabPartial, model => model.RefreshEdictsTab())
                .AddTab(SuccessionTabId, SuccessionTabPartial, model => model.RefreshSuccessionTab())
                .AddTab(TreasuryTabId, TreasuryTabPartial, model => model.RefreshTreasuryTab());

        private static readonly GuiToggleGroupSync TabToggles = new(CityTabId, EdictsTabId, SuccessionTabId, TreasuryTabId);

        public int SelectedTabId
        {
            get => Get<int>();
            set => Set(value);
        }

        // Only a genuine click on the tab strip changes tabs; the echo of a programmatic change is ignored.
        public int TabToggleValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                TabToggles.HandleClientChange(value, SelectTab);
            }
        }

        private void InitializeTabs()
        {
            TabToggleValue = CityTabId;
            SelectedTabId = CityTabId;
            InitializeEdictsTab();
            InitializeSuccessionTab();
            InitializeTreasuryTab();
            InitializeStreetLife();
        }

        private void SelectTab(int tabId)
        {
            SelectedTabId = tabId;
            TabToggles.SyncTo(tabId, value => TabToggleValue = value);
            Tabs.Select(this, TabContentElement, tabId, () => FitPanelToWindow(true));
        }

        // Closing a modal rebuilds the window, so the selected tab is selected again to refresh what the modal changed.
        protected override void OnModalClosedRestore() => Tabs.Select(this, TabContentElement, SelectedTabId, () => FitPanelToWindow(true));

        private float _panelWidth;
        private int _panelFitRequest;

        /// <summary>
        /// Sends the open tab again with its panel as wide as the window. A scrolling panel gives its content no width to fill,
        /// so without this a tall tab keeps its narrowest width however wide the window is.
        /// </summary>
        private void FitPanelToWindow(bool force)
        {
            if (Geometry == null)
                return;

            var width = WindowWidthPanel.For(Geometry.Width);
            if (!force && Math.Abs(width - _panelWidth) < 1f)
                return;

            _panelWidth = width;
            var layout = Gui.GetWindowTemplate(WindowType).PartialViewLayouts[Tabs.GetPartialName(SelectedTabId)];
            SetGroupLayout(TabContentElement, JsonParse(WindowWidthPanel.WithWidth(layout, ManageCityDefinition.PanelId, width)));
            RestoreTabInputs();
        }

        // A drag reports many widths; the tab is sent again once the width has settled.
        private void FitPanelToWindowWhenSettled()
        {
            var request = ++_panelFitRequest;
            DelayCommand(0.3f, () =>
            {
                if (request == _panelFitRequest && Gui.IsWindowOpen(Player, WindowType))
                    FitPanelToWindow(false);
            });
        }

        /// <summary>
        /// Pushes the open tab's player inputs again once its layout exists (the City tab's fields, the Succession tab's
        /// pickers), since the client does not keep what a player typed or picked in a layout that was replaced.
        /// </summary>
        private void RestoreTabInputs()
        {
            if (SelectedTabId == CityTabId)
            {
                CityName = CityName;
                TransportationTax = TransportationTax;
                CitizenshipTax = CitizenshipTax;
                ExchangeTariff = ExchangeTariff;
                SalesTax = SalesTax;
                ShipyardFee = ShipyardFee;
            }
            else if (SelectedTabId == SuccessionTabId)
            {
                SelectedActingCandidateIndex = SelectedActingCandidateIndex;
                SelectedActingTermIndex = SelectedActingTermIndex;
                SelectedInterimHolderIndex = SelectedInterimHolderIndex;
            }
        }
    }
}
