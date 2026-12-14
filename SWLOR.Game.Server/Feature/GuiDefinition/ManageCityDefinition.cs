using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    public partial class ManageCityDefinition: IGuiWindowDefinition
    {
        private readonly GuiWindowBuilder<ManageCityViewModel> _builder = new();

        /// <summary>The default width, and the narrowest the window may be: the tabs' labels and fixed-height texts fit it.</summary>
        public const float WindowWidth = 720f;
        // The view model sets this tab panel as wide as the window (see WindowWidthPanel).
        public const string PanelId = "managecity_panel";

        private const float TabRowHeight = 28f;
        private const float TabPanelHeight = 48f;
        // A list in a panel without a fixed width collapses to a sliver unless it has a height of its own.
        private const float CitizenListHeight = 360f;

        // A line of status text that may run long: two lines tall, so it wraps instead of being cut off at the panel edge.
        // A text's scroll arrows show even when it fits, so it has none; the window keeps its default width as a minimum.
        private const float WrappedLineHeight = 40f;

        public GuiConstructedWindow BuildWindow()
        {
            var window = _builder.CreateWindow(GuiWindowType.ManageCity)
                .SetIsResizable(true)
                .SetIsCollapsible(true)
                .SetInitialGeometry(0, 0, WindowWidth, 560f)
                .SetTitle("Manage City")
                .DefinePartialView(ManageCityViewModel.CityTabPartial, AddCityTab)
                .DefinePartialView(ManageCityViewModel.EdictsTabPartial, AddEdictsTab)
                .DefinePartialView(ManageCityViewModel.SuccessionTabPartial, AddSuccessionTab)
                .DefinePartialView(ManageCityViewModel.TreasuryTabPartial, AddTreasuryTab);

            window.AddStandardLayout(layout =>
            {
                layout.SetTabPanelHeight(TabPanelHeight);
                layout.AddTabRow(row =>
                {
                    row.SetHeight(TabRowHeight);
                    row.AddToggles()
                        .AddOption("City")
                        .AddOption("Edicts")
                        .AddOption("Succession")
                        .AddOption("Treasury")
                        .BindSelectedValue(model => model.TabToggleValue)
                        .SetWidth(600f)
                        .SetHeight(TabRowHeight);
                });
                layout.SetContentPartialElement(ManageCityViewModel.TabContentElement);
            });

            return _builder.Build();
        }

        /// <summary>
        /// One tab's content in a borderless panel that scrolls down. A scrolling panel gives its content no width to fill,
        /// so the view model sends the tab with the panel as wide as the window (WindowWidthPanel); a fixed width left the
        /// tab in a small block of an enlarged window.
        /// A panel that does not scroll hands its list the height left below the rows above it.
        /// </summary>
        private static void AddPanel(
            GuiGroup<ManageCityViewModel> host,
            System.Action<GuiColumn<ManageCityViewModel>> content,
            NuiScrollbars scrollbars = NuiScrollbars.Y)
        {
            host.AddColumn(col => col.AddRow(row => row.AddGroup(panel =>
            {
                panel.SetId(PanelId);
                panel.SetShowBorder(false);
                panel.SetScrollbars(scrollbars);
                panel.AddColumn(content);
            })));
        }

        private static void AddCityTab(GuiGroup<ManageCityViewModel> host)
        {
            AddPanel(host, layout =>
            {
                layout.AddRow(row =>
                {
                    row.AddText()
                        .BindText(model => model.Instructions)
                        .BindColor(model => model.InstructionsColor)
                        .SetShowBorder(false)
                        .SetScrollbars(NuiScrollbars.None)
                        .SetHeight(WrappedLineHeight);
                });

                layout.AddRow(layoutRow =>
                {
                    layoutRow.AddColumn(col =>
                    {
                        col.AddRow(row =>
                        {
                            row.AddTextEdit()
                                .BindValue(model => model.CityName)
                                .SetPlaceholder("Name");
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .BindText(model => model.CityLevel)
                                .SetHeight(25f)
                                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                                .SetVerticalAlign(NuiVerticalAlign.Middle);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetText("Upgrades")
                                .SetHeight(25f)
                                .SetHorizontalAlign(NuiHorizontalAlign.Center)
                                .SetVerticalAlign(NuiVerticalAlign.Middle);
                        });

                        col.AddRow(row =>
                        {
                            row.AddText()
                                .BindText(model => model.MedicalCenterLevel)
                                .BindTooltip(model => model.MedicalCenterCurrentUpgrade)
                                .SetShowBorder(false)
                                .SetScrollbars(NuiScrollbars.None)
                                .SetHeight(WrappedLineHeight);

                            row.AddButton()
                                .SetText("Upgrade Med. Centers")
                                .SetHeight(35f)
                                .BindOnClicked(model => model.UpgradeMedicalCenterLevel())
                                .BindIsEnabled(model => model.CanUpgradeMedicalCenters)
                                .BindTooltip(model => model.MedicalCenterNextUpgrade);
                        });

                        col.AddRow(row =>
                        {
                            row.AddText()
                                .BindText(model => model.StarportLevel)
                                .BindTooltip(model => model.StarportCurrentUpgrade)
                                .SetShowBorder(false)
                                .SetScrollbars(NuiScrollbars.None)
                                .SetHeight(WrappedLineHeight);

                            row.AddButton()
                                .SetText("Upgrade Starports")
                                .SetHeight(35f)
                                .BindOnClicked(model => model.UpgradeStarportLevel())
                                .BindIsEnabled(model => model.CanUpgradeStarports)
                                .BindTooltip(model => model.StarportNextUpgrade);
                        });

                        col.AddRow(row =>
                        {
                            row.AddText()
                                .BindText(model => model.CantinaLevel)
                                .BindTooltip(model => model.CantinaCurrentUpgrade)
                                .SetShowBorder(false)
                                .SetScrollbars(NuiScrollbars.None)
                                .SetHeight(WrappedLineHeight);

                            row.AddButton()
                                .SetText("Upgrade Cantinas")
                                .SetHeight(35f)
                                .BindOnClicked(model => model.UpgradeCantinaLevel())
                                .BindIsEnabled(model => model.CanUpgradeCantinas)
                                .BindTooltip(model => model.CantinaNextUpgrade);
                        });

                        col.AddRow(row =>
                        {
                            row.AddText()
                                .BindText(model => model.JumpBeaconLevel)
                                .BindTooltip(model => model.JumpBeaconCurrentUpgrade)
                                .SetShowBorder(false)
                                .SetScrollbars(NuiScrollbars.None)
                                .SetHeight(WrappedLineHeight);

                            row.AddButton()
                                .SetText("Upgrade Jump Beacon")
                                .SetHeight(35f)
                                .BindOnClicked(model => model.UpgradeJumpBeaconLevel())
                                .BindIsEnabled(model => model.CanUpgradeJumpBeacons)
                                .BindTooltip(model => model.JumpBeaconNextUpgrade);

                            row.BindIsVisible(model => model.IsStation);
                        });

                        col.AddRow(row =>
                        {
                            row.AddText()
                                .BindText(model => model.HomeGroundLevel)
                                .BindTooltip(model => model.HomeGroundTooltip)
                                .SetShowBorder(false)
                                .SetScrollbars(NuiScrollbars.None)
                                .SetHeight(WrappedLineHeight);

                            row.AddButton()
                                .SetText("Build Home Ground")
                                .SetHeight(35f)
                                .BindOnClicked(model => model.StartHomeGround())
                                .BindIsEnabled(model => model.CanStartHomeGround)
                                .BindTooltip(model => model.HomeGroundTooltip);
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();

                            row.AddButton()
                                .SetText("City Projects")
                                .SetHeight(35f)
                                .BindOnClicked(model => model.OpenCityProjects());

                            row.AddSpacer();
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetText("Taxes & Fees")
                                .SetHeight(25f)
                                .SetHorizontalAlign(NuiHorizontalAlign.Center)
                                .SetVerticalAlign(NuiVerticalAlign.Middle);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetText("Transportation:")
                                .SetHeight(25f)
                                .SetTooltip("A percentage rate added to all transportation fees. (Range: 0%-25%)");
                        });

                        col.AddRow(row =>
                        {
                            row.AddTextEdit()
                                .BindValue(model => model.TransportationTax)
                                .BindIsEnabled(model => model.CanEditTaxes);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetText("Citizenship:")
                                .SetHeight(25f)
                                .SetTooltip("A flat rate of credits charged to each citizen once a week. (Range: 0-50000)");
                        });

                        col.AddRow(row =>
                        {
                            row.AddTextEdit()
                                .BindValue(model => model.CitizenshipTax)
                                .BindIsEnabled(model => model.CanEditTaxes);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetText("Exchange Tariff:")
                                .SetHeight(25f)
                                .SetTooltip("A percentage added to purchases and taken from sales at your starport's Trade Exchange, paid into the treasury. The exchange opens at starport level 2. (Range: 0%-10%)");
                        });

                        col.AddRow(row =>
                        {
                            row.AddTextEdit()
                                .BindValue(model => model.ExchangeTariff);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetText("Sales Tax:")
                                .SetHeight(25f)
                                .SetTooltip("A percentage added to every price in your city's stores and stalls, paid into the treasury. Stores only sell. (Range: 0%-10%)");
                        });

                        col.AddRow(row =>
                        {
                            row.AddTextEdit()
                                .BindValue(model => model.SalesTax);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetHorizontalAlign(NuiHorizontalAlign.Left)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetText("Shipyard Fee:")
                                .SetHeight(25f)
                                .SetTooltip("Flat credits charged for each Capital hull built at your station's Shipyard, paid into the treasury. (Range: 0-50000)");

                            row.BindIsVisible(model => model.IsStation);
                        });

                        col.AddRow(row =>
                        {
                            row.AddTextEdit()
                                .BindValue(model => model.ShipyardFee);

                            row.BindIsVisible(model => model.IsStation);
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();

                            row.AddLabel()
                                .BindText(model => model.Treasury)
                                .SetHeight(25f);

                            row.AddSpacer();
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();
                            row.AddButton()
                                .BindOnClicked(model => model.Withdraw())
                                .SetHeight(35f)
                                .SetText("Withdraw")
                                .BindIsEnabled(model => model.CanAccessTreasury);

                            row.AddButton()
                                .BindOnClicked(model => model.Deposit())
                                .SetHeight(35f)
                                .SetText("Deposit")
                                .BindIsEnabled(model => model.CanAccessTreasury);
                            row.AddSpacer();
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();
                            row.AddButton()
                                .SetText("Save Changes")
                                .BindOnClicked(model => model.SaveChanges())
                                .SetHeight(35f);

                            row.AddButton()
                                .SetText("Reset")
                                .BindOnClicked(model => model.ResetChanges())
                                .SetHeight(35f);
                            row.AddSpacer();
                        });
                    });

                    layoutRow.AddColumn(col =>
                    {
                        col.AddRow(row =>
                        {
                            row.AddList(template =>
                                {
                                    template.AddCell(cell =>
                                    {
                                        cell.AddToggleButton()
                                            .BindText(model => model.CitizenNames)
                                            .BindTooltip(model => model.CitizenNames);
                                    });

                                    template.AddCell(cell =>
                                    {
                                        cell.AddLabel()
                                            .BindText(model => model.CitizenCreditsOwed)
                                            .BindTooltip(model => model.CitizenCreditsOwed);
                                    });
                                })
                                .BindRowCount(model => model.CitizenNames)
                                .SetHeight(CitizenListHeight);
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetText("Upkeep")
                                .SetHorizontalAlign(NuiHorizontalAlign.Center)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetHeight(25f);
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();
                            row.AddButton()
                                .BindText(model => model.UpkeepText)
                                .BindOnClicked(model => model.PayUpkeep())
                                .BindIsEnabled(model => model.CanManageUpkeep)
                                .SetHeight(35f);
                            row.AddSpacer();
                        });

                        col.AddRow(row =>
                        {
                            row.AddLabel()
                                .SetText("City Affairs")
                                .SetHorizontalAlign(NuiHorizontalAlign.Center)
                                .SetVerticalAlign(NuiVerticalAlign.Middle)
                                .SetHeight(25f);
                        });

                        col.AddRow(row =>
                        {
                            row.AddSpacer();
                            row.AddButton()
                                .SetText("Open City Affairs")
                                .SetTooltip("Decide the city's open situations and appoint officers.")
                                .BindOnClicked(model => model.OpenCityAffairs())
                                .SetHeight(35f);
                            row.AddSpacer();
                        });

                        AddStreetLifeSection(col);
                    });
                });
            });
        }
    }
}
