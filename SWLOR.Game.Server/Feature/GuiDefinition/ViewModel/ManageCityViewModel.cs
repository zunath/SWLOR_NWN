using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CityAffairsService;
using SWLOR.Game.Server.Service.CityGazetteService;
using SWLOR.Game.Server.Service.CityProjectService;
using SWLOR.Game.Server.Service.CityStoreService;
using SWLOR.Game.Server.Service.CityTreasuryService;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.EdictService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.StationService;
using SWLOR.Game.Server.Service.TradeService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public partial class ManageCityViewModel : GuiViewModelBase<ManageCityViewModel, GuiPayloadBase>, IGuiAcceptsPriceChange
    {
        private const int MaxUpgradeLevel = 5;
        private string _cityId;

        // Whether the player has a permission record on the city. Only a record holder's save changes the city's name.
        private bool _hasPermissionRecord;

        public string Instructions
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiColor InstructionsColor
        {
            get => Get<GuiColor>();
            set => Set(value);
        }

        public string CityName
        {
            get => Get<string>();
            set => Set(value);
        }

        public string CityLevel
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MedicalCenterLevel
        {
            get => Get<string>();
            set => Set(value);
        }

        public string StarportLevel
        {
            get => Get<string>();
            set => Set(value);
        }

        public string CantinaLevel
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Treasury
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiBindingList<string> CitizenNames
        {
            get => Get<GuiBindingList<string>>();
            set => Set(value);
        }

        public GuiBindingList<string> CitizenCreditsOwed
        {
            get => Get<GuiBindingList<string>>();
            set => Set(value);
        }

        public string CitizenshipTax
        {
            get => Get<string>();
            set => Set(value);
        }

        public string TransportationTax
        {
            get => Get<string>();
            set => Set(value);
        }

        public string ExchangeTariff
        {
            get => Get<string>();
            set => Set(value);
        }

        /// <summary>The Sales tax percent added to every price in the city's stores.</summary>
        public string SalesTax
        {
            get => Get<string>();
            set => Set(value);
        }

        /// <summary>The Shipyard fee per Capital hull (player stations only).</summary>
        public string ShipyardFee
        {
            get => Get<string>();
            set => Set(value);
        }

        /// <summary>Whether the city is a player station, which shows the Jump Beacon upgrade and the Shipyard fee.</summary>
        public bool IsStation
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string JumpBeaconLevel
        {
            get => Get<string>();
            set => Set(value);
        }

        public string JumpBeaconCurrentUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string JumpBeaconNextUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool CanUpgradeJumpBeacons
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool CanEditTaxes
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool CanAccessTreasury
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool CanUpgradeMedicalCenters
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool CanUpgradeStarports
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool CanUpgradeCantinas
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool CanManageUpkeep
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string MedicalCenterCurrentUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string StarportCurrentUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string CantinaCurrentUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MedicalCenterNextUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string StarportNextUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string CantinaNextUpgrade
        {
            get => Get<string>();
            set => Set(value);
        }

        public string UpkeepText
        {
            get => Get<string>();
            set => Set(value);
        }

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            var area = GetArea(TetherObject);
            var propertyId = Property.GetPropertyId(area);
            var dbProperty = DB.Get<WorldProperty>(propertyId);
            var dbBuilding = DB.Get<WorldProperty>(dbProperty.ParentPropertyId);
            _cityId = dbBuilding.ParentPropertyId;

            RefreshPermissions();
            RefreshCitizenList();
            RefreshUpgradeLevels();
            RefreshPropertyDetails();
            RefreshTaxesAndFees();
            RefreshUpkeep();
            InitializeTabs();

            WatchOnClient(model => model.CityName);
            WatchOnClient(model => model.TransportationTax);
            WatchOnClient(model => model.CitizenshipTax);
            WatchOnClient(model => model.ExchangeTariff);
            WatchOnClient(model => model.SalesTax);
            WatchOnClient(model => model.ShipyardFee);
            WatchOnClient(model => model.TabToggleValue);

            // The window is widened to its minimum first, so the first tab is sized to the width the window opens at.
            KeepMinimumWidth();
            SelectTab(CityTabId);
        }

        /// <summary>
        /// Widens a window the player made narrower than its default width. The tabs fill the window, and their one-line labels and
        /// fixed-height texts are sized for the default width, so a narrower window would cut them off.
        /// </summary>
        private void KeepMinimumWidth()
        {
            var widened = MinigameWindowWidth.Widened(Geometry, ManageCityDefinition.WindowWidth);
            if (widened == null)
                return;

            Geometry = widened;
            // A client resize can commit after its watch callback, so the width is published again on the next tick (as Settings does).
            DelayCommand(0.0f, () =>
            {
                if (Gui.IsWindowOpen(Player, WindowType))
                    OnPropertyChanged(nameof(Geometry));
            });
        }

        protected override void OnClientPropertyUpdated(string propertyName)
        {
            if (propertyName != nameof(Geometry))
                return;

            KeepMinimumWidth();
            FitPanelToWindowWhenSettled();
        }

        /// <summary>
        /// Reads what the player may do in this window: their role (mayor, Acting Mayor, or a departed mayor with no
        /// powers) and the permissions on their record. Returns false when they have no standing here.
        /// </summary>
        private bool RefreshPermissions()
        {
            var playerId = GetObjectUUID(Player);
            var dbCity = DB.Get<WorldProperty>(_cityId);
            var access = CityPowers.Resolve(dbCity, playerId);
            IsStation = Station.IsStation(dbCity);
            _hasPermissionRecord = access.HasRecord && access.HasAccess;

            // The permission row is deleted when another manager revokes the player's last permission. A mayor who stepped
            // down has none of the mayor's powers, and a stand-in has only the Acting Mayor's.
            if (!access.HasAccess)
            {
                CanAccessTreasury = false;
                CanEditTaxes = false;
                CanManageUpkeep = false;
                CanManageEdicts = false;
                CanRepealEdicts = false;
                CanUpgradeMedicalCenters = false;
                CanUpgradeStarports = false;
                CanUpgradeCantinas = false;
                CanUpgradeJumpBeacons = false;
                CanStartHomeGround = false;
                return false;
            }

            // Permissions, by role and by what the player's record grants.
            CanAccessTreasury = access.Can(CityPower.WithdrawTreasury);
            CanEditTaxes = access.Can(CityPower.ChangeTaxes);
            CanManageUpkeep = access.Can(CityPower.PayUpkeep);
            CanManageEdicts = access.Can(CityPower.EnactEdicts);
            CanRepealEdicts = access.Can(CityPower.RepealEdicts);

            // Upgrades are City Projects, one of each kind at a time.
            var canStartProjects = access.Can(CityPower.StartProjects);
            var openProjects = GetOpenProjectTypes();
            CanUpgradeMedicalCenters = canStartProjects &&
                              !openProjects.Contains(CityProjectType.MedicalCenterUpgrade) &&
                              dbCity.Upgrades[PropertyUpgradeType.MedicalCenterLevel] < MaxUpgradeLevel &&
                              dbCity.Upgrades[PropertyUpgradeType.CityLevel] >= dbCity.Upgrades[PropertyUpgradeType.MedicalCenterLevel] + 1;
            CanUpgradeStarports = canStartProjects &&
                              !openProjects.Contains(CityProjectType.StarportUpgrade) &&
                              dbCity.Upgrades[PropertyUpgradeType.StarportLevel] < MaxUpgradeLevel &&
                              dbCity.Upgrades[PropertyUpgradeType.CityLevel] >= dbCity.Upgrades[PropertyUpgradeType.StarportLevel] + 1;
            CanUpgradeCantinas = canStartProjects &&
                              !openProjects.Contains(CityProjectType.CantinaUpgrade) &&
                              dbCity.Upgrades[PropertyUpgradeType.CantinaLevel] < MaxUpgradeLevel &&
                              dbCity.Upgrades[PropertyUpgradeType.CityLevel] >= dbCity.Upgrades[PropertyUpgradeType.CantinaLevel] + 1;

            // A player station's Jump Beacon level (1-3) caps the hulls it jumps.
            var beaconLevel = GetJumpBeaconLevel(dbCity);
            CanUpgradeJumpBeacons = IsStation &&
                              canStartProjects &&
                              !openProjects.Contains(CityProjectType.JumpBeaconUpgrade) &&
                              beaconLevel < StationTuning.BeaconMaxLevel &&
                              dbCity.Upgrades[PropertyUpgradeType.CityLevel] >= beaconLevel + 1;

            CanStartHomeGround = canStartProjects &&
                                 !openProjects.Contains(CityProjectType.HomeGround) &&
                                 !CityProjects.HasHomeGround(dbCity);
            return true;
        }

        /// <summary>A station's Jump Beacon upgrade level; stations founded before beacons existed start at 1.</summary>
        private static int GetJumpBeaconLevel(WorldProperty dbCity) =>
            dbCity.Upgrades.GetValueOrDefault(PropertyUpgradeType.JumpBeaconLevel, 1);

        private void RefreshUpgradeLevels()
        {
            var dbCity = DB.Get<WorldProperty>(_cityId);

            RefreshHomeGroundText(dbCity);
            var projects = CityProjects.GetProjects(_cityId);
            string Building(CityProjectType type) =>
                projects.FirstOrDefault(project => project.ProjectType == type) is { } project ? $" (Lvl {project.TargetLevel} being built)" : string.Empty;

            MedicalCenterLevel = $"Medical Center: Lvl {dbCity.Upgrades[PropertyUpgradeType.MedicalCenterLevel]}{Building(CityProjectType.MedicalCenterUpgrade)}";
            StarportLevel = $"Starport: Lvl {dbCity.Upgrades[PropertyUpgradeType.StarportLevel]}{Building(CityProjectType.StarportUpgrade)}";
            CantinaLevel = $"Cantina: Lvl {dbCity.Upgrades[PropertyUpgradeType.CantinaLevel]}{Building(CityProjectType.CantinaUpgrade)}";

            MedicalCenterCurrentUpgrade = GetMedicalCenterUpgrade(dbCity.Upgrades[PropertyUpgradeType.MedicalCenterLevel]);
            MedicalCenterNextUpgrade = GetMedicalCenterUpgrade(dbCity.Upgrades[PropertyUpgradeType.MedicalCenterLevel] + 1);
            StarportCurrentUpgrade = GetStarportUpgrade(dbCity.Upgrades[PropertyUpgradeType.StarportLevel]);
            StarportNextUpgrade = GetStarportUpgrade(dbCity.Upgrades[PropertyUpgradeType.StarportLevel] + 1);
            CantinaCurrentUpgrade = GetCantinaUpgrade(dbCity.Upgrades[PropertyUpgradeType.CantinaLevel]);
            CantinaNextUpgrade = GetCantinaUpgrade(dbCity.Upgrades[PropertyUpgradeType.CantinaLevel] + 1);

            var beaconLevel = GetJumpBeaconLevel(dbCity);
            JumpBeaconLevel = $"Jump Beacon: Lvl {beaconLevel}{Building(CityProjectType.JumpBeaconUpgrade)}";
            JumpBeaconCurrentUpgrade = GetJumpBeaconUpgrade(beaconLevel);
            JumpBeaconNextUpgrade = GetJumpBeaconUpgrade(beaconLevel + 1);
        }

        private void RefreshCitizenList()
        {
            var dbCitizens = DB.Search(new DBQuery<Player>()
                .AddFieldSearch(nameof(Entity.Player.CitizenPropertyId), _cityId, false)
                .AddFieldSearch(nameof(Entity.Player.IsDeleted), false));

            var citizenNames = new GuiBindingList<string>();
            var citizenCreditsOwed = new GuiBindingList<string>();

            foreach (var citizen in dbCitizens)
            {
                citizenNames.Add(PlayerName.GetPlainDisplayNameByPlayerId(Player, citizen.Id, citizen.Name));
                citizenCreditsOwed.Add($"Owes {citizen.PropertyOwedTaxes} cr");
            }

            CitizenNames = citizenNames;
            CitizenCreditsOwed = citizenCreditsOwed;
        }

        private void RefreshPropertyDetails()
        {
            var dbCity = DB.Get<WorldProperty>(_cityId);
            var level = dbCity.Upgrades[PropertyUpgradeType.CityLevel];
            Instructions = string.Empty;
            InstructionsColor = GuiColor.Green;
            CityName = dbCity.CustomName;
            Treasury = $"Treasury: {dbCity.Treasury} cr";
            CityLevel = $"Level: {Property.GetCityLevelName(level)} (Lvl. {level})";
        }

        private void RefreshUpkeep()
        {
            var dbCity = DB.Get<WorldProperty>(_cityId);
            UpkeepText = $"Pay Upkeep ({dbCity.Upkeep} cr)";
        }

        private void RefreshTaxesAndFees()
        {
            var dbCity = DB.Get<WorldProperty>(_cityId);

            CitizenshipTax = $"{dbCity.Taxes[PropertyTaxType.Citizenship]}";
            TransportationTax = $"{dbCity.Taxes[PropertyTaxType.Transportation]}";
            ExchangeTariff = $"{GetStoredExchangeTariff(dbCity)}";
            SalesTax = $"{CityStores.GetSalesTax(dbCity)}";
            ShipyardFee = $"{StationBuildings.GetShipyardFee(dbCity)}";
        }

        /// <summary>The city's Trade Exchange tariff percent. Cities that never set one have none.</summary>
        private static int GetStoredExchangeTariff(WorldProperty dbCity)
        {
            return dbCity.Taxes.TryGetValue(PropertyTaxType.Exchange, out var tariff) ? TradeTariffRules.ClampPercent(tariff) : 0;
        }

        /// <summary>
        /// Parses and clamps the entered Sales tax. Without the Edit Taxes permission, or when the text is not a number,
        /// the stored rate is kept.
        /// </summary>
        public static int ResolveSalesTax(bool canEditTaxes, string salesTaxText, int currentSalesTax)
        {
            if (!canEditTaxes || !int.TryParse(salesTaxText, out var salesTax))
                return SalesTaxRules.ClampPercent(currentSalesTax);

            return SalesTaxRules.ClampPercent(salesTax);
        }

        private string GetMedicalCenterUpgrade(int level)
        {
            switch (level)
            {
                case 1:
                    return "-5% XP debt on death";
                case 2:
                    return "-10% XP debt on death";
                case 3:
                    return "-15% XP debt on death";
                case 4:
                    return "-20% XP debt on death";
                case 5:
                    return "-25% XP debt on death";
                default:
                    return "UPGRADES MAXED";
            }
        }
        private string GetStarportUpgrade(int level)
        {
            switch (level)
            {
                case 1:
                    return "-5% repair price";
                case 2:
                    return "-10% repair price";
                case 3:
                    return "-15% repair price";
                case 4:
                    return "-20% repair price";
                case 5:
                    return "-25% repair price";
                default:
                    return "UPGRADES MAXED";
            }
        }
        private static string GetJumpBeaconUpgrade(int level)
        {
            if (level < 1 || level > StationTuning.BeaconMaxLevel)
                return "UPGRADES MAXED";

            return $"Jumps hulls up to {StationBuildingRules.GetMaxHull(level)}";
        }

        private string GetCantinaUpgrade(int level)
        {
            switch (level)
            {
                case 1:
                    return "+5% RPXP, -10% Training Terminal Costs";
                case 2:
                    return "+10% RPXP, -20% Training Terminal Costs";
                case 3:
                    return "+15% RPXP, -30% Training Terminal Costs";
                case 4:
                    return "+20% RPXP, -40% Training Terminal Costs";
                case 5:
                    return "+25% RPXP, -50% Training Terminal Costs";
                default:
                    return "UPGRADES MAXED";
            }
        }

        public Action Deposit() => () =>
        {
            var payload = new PriceSelectionPayload(GuiWindowType.ManageCity, "DEPOSIT", 0, string.Empty, "Deposit:", "Deposit Credits");
            Gui.TogglePlayerWindow(Player, GuiWindowType.PriceSelection, payload, TetherObject);
        };

        public Action Withdraw() => () =>
        {
            var payload = new PriceSelectionPayload(GuiWindowType.ManageCity, "WITHDRAW", 0, string.Empty, "Withdraw:", "Withdraw Credits");
            Gui.TogglePlayerWindow(Player, GuiWindowType.PriceSelection, payload, TetherObject);
        };

        // The upgrade buttons start City Projects: the treasury holds the credits and anyone donates the materials at City Hall.
        public Action UpgradeMedicalCenterLevel() => () =>
        {
            StartProject(CityProjectType.MedicalCenterUpgrade);
        };

        public Action UpgradeStarportLevel() => () =>
        {
            StartProject(CityProjectType.StarportUpgrade);
        };

        public Action UpgradeCantinaLevel() => () =>
        {
            StartProject(CityProjectType.CantinaUpgrade);
        };

        public Action UpgradeJumpBeaconLevel() => () =>
        {
            if (!Station.IsStation(DB.Get<WorldProperty>(_cityId)))
                return;

            StartProject(CityProjectType.JumpBeaconUpgrade);
        };

        public Action OpenCityAffairs() => () =>
        {
            var error = CityAffairs.TryOpenWindow(Player, _cityId, TetherObject);
            if (string.IsNullOrEmpty(error))
                return;

            Instructions = error;
            InstructionsColor = GuiColor.Red;
        };

        public Action PayUpkeep() => () =>
        {
            // The window's buttons reflect when it loaded: the permission may have been revoked, or the mayor may have stepped down, since.
            RefreshPermissions();
            if (!CanManageUpkeep)
            {
                Instructions = "Insufficient permissions.";
                InstructionsColor = GuiColor.Red;
                return;
            }

            var dbCity = DB.Get<WorldProperty>(_cityId);
            if (dbCity.Upkeep == 0)
            {
                Instructions = "No upkeep is currently due.";
                InstructionsColor = GuiColor.Green;
                return;
            }

            ShowModal($"Your upkeep bill is {dbCity.Upkeep} cr. Note that credits must be deposited into your city's treasury. Will you pay this fee now?",
                () =>
                {
                    RefreshPermissions();
                    dbCity = DB.Get<WorldProperty>(_cityId);
                    if (!CanManageUpkeep)
                    {
                        Instructions = "Insufficient permissions.";
                        InstructionsColor = GuiColor.Red;
                        return;
                    }

                    if (dbCity.Upkeep == 0)
                    {
                        return;
                    }

                    if (!CityTreasuryRules.CanSpend(dbCity, dbCity.Upkeep))
                    {
                        Instructions = "Insufficient treasury funds.";
                        InstructionsColor = GuiColor.Red;
                        return;
                    }

                    Log.Write(LogGroup.Property, $"Player '{GetName(Player)}' ({GetPCPublicCDKey(Player)} / {GetObjectUUID(Player)}) paid city upkeep of {dbCity.Upkeep} credits for property '{dbCity.CustomName}' ({dbCity.Id}).");

                    // Restricted funds pay first, and an Edict the payment lifts out of disrepair adds its part-week.
                    var upkeepPaid = dbCity.Upkeep;
                    var restrictedBefore = dbCity.RestrictedTreasury;
                    if (CityTreasury.PayUpkeep(dbCity, DateTime.UtcNow))
                        CityTreasuryHistoryLog.Record(dbCity, CityTreasuryEntryType.UpkeepPaid, -upkeepPaid,
                            playerId: GetObjectUUID(Player), restricted: dbCity.RestrictedTreasury - restrictedBefore);
                    Property.BroadcastCityUpkeepPaid(dbCity);

                    Instructions = "Upkeep paid successfully.";
                    InstructionsColor = GuiColor.Green;

                    RefreshPropertyDetails();
                    RefreshUpkeep();
                });

        };

        /// <summary>
        /// Parses and clamps the entered taxes. Without the Edit Taxes permission the entered text is ignored
        /// and the stored values are kept.
        /// </summary>
        public static void ResolveTaxes(
            bool canEditTaxes,
            string citizenshipText,
            string transportationText,
            int currentCitizenshipTax,
            int currentTransportationTax,
            out int citizenshipTax,
            out int transportationTax)
        {
            if (!canEditTaxes)
            {
                citizenshipTax = currentCitizenshipTax;
                transportationTax = currentTransportationTax;
                return;
            }

            if (!int.TryParse(citizenshipText, out citizenshipTax))
                citizenshipTax = 0;

            if (!int.TryParse(transportationText, out transportationTax))
                transportationTax = 0;

            citizenshipTax = Math.Clamp(citizenshipTax, 0, 50000);
            transportationTax = Math.Clamp(transportationTax, 0, 25);
        }

        public Action SaveChanges() => () =>
        {
            if (CityName.Length <= 0)
            {
                Instructions = "City name must be at least one character.";
                InstructionsColor = GuiColor.Red;
                return;
            }

            if (!RefreshPermissions())
            {
                Instructions = "Insufficient permissions.";
                InstructionsColor = GuiColor.Red;
                return;
            }

            var dbCity = DB.Get<WorldProperty>(_cityId);
            var citizenshipTaxBefore = dbCity.Taxes[PropertyTaxType.Citizenship];
            var transportationTaxBefore = dbCity.Taxes[PropertyTaxType.Transportation];
            var exchangeTariffBefore = GetStoredExchangeTariff(dbCity);
            var salesTaxBefore = CityStores.GetSalesTax(dbCity);
            var shipyardFeeBefore = Station.IsStation(dbCity) ? StationBuildings.GetShipyardFee(dbCity) : 0;

            ResolveTaxes(
                CanEditTaxes,
                CitizenshipTax,
                TransportationTax,
                dbCity.Taxes[PropertyTaxType.Citizenship],
                dbCity.Taxes[PropertyTaxType.Transportation],
                out var citizenshipTax,
                out var transportationTax);

            // A stand-in with no record, such as an Acting Mayor, has no say in the city's name.
            if (_hasPermissionRecord)
            {
                dbCity.CustomName = CityName;
                if (Station.IsStation(dbCity))
                    Station.RenameExterior(dbCity);
            }

            dbCity.Taxes[PropertyTaxType.Citizenship] = citizenshipTax;
            dbCity.Taxes[PropertyTaxType.Transportation] = transportationTax;

            // The Trade Exchange tariff (0 to the cap) is the city leadership's to set: it needs the Edit Taxes permission.
            var tariffRefused = false;
            if (!int.TryParse(ExchangeTariff, out var exchangeTariff))
                exchangeTariff = GetStoredExchangeTariff(dbCity);
            exchangeTariff = TradeTariffRules.ClampPercent(exchangeTariff);
            if (exchangeTariff != GetStoredExchangeTariff(dbCity))
            {
                if (CanEditTaxes)
                    dbCity.Taxes[PropertyTaxType.Exchange] = exchangeTariff;
                else
                    tariffRefused = true;
            }

            // The Sales tax (0 to 10) is set the same way, with the Edit Taxes permission.
            if (!int.TryParse(SalesTax, out var salesTax))
                salesTax = salesTaxBefore;
            salesTax = SalesTaxRules.ClampPercent(salesTax);
            if (salesTax != salesTaxBefore)
            {
                if (CanEditTaxes)
                    dbCity.Taxes[PropertyTaxType.Sales] = salesTax;
                else
                    tariffRefused = true;
            }

            // A station's Shipyard fee (0 to the cap) is set the same way, with the Edit Taxes permission.
            if (Station.IsStation(dbCity))
            {
                if (!int.TryParse(ShipyardFee, out var shipyardFee))
                    shipyardFee = StationBuildings.GetShipyardFee(dbCity);
                shipyardFee = StationBuildingRules.ClampShipyardFee(shipyardFee);
                if (shipyardFee != StationBuildings.GetShipyardFee(dbCity))
                {
                    if (CanEditTaxes)
                        dbCity.Taxes[PropertyTaxType.Shipyard] = shipyardFee;
                    else
                        tariffRefused = true;
                }
            }

            DB.Set(dbCity);
            PostTaxChangesToGazette(dbCity, citizenshipTaxBefore, transportationTaxBefore, exchangeTariffBefore, salesTaxBefore, shipyardFeeBefore);

            RefreshPropertyDetails();
            RefreshTaxesAndFees();

            Instructions = tariffRefused
                ? "City details saved. You need the Edit Taxes permission to change the exchange tariff, the Sales tax or the Shipyard fee."
                : "City details saved successfully.";
            InstructionsColor = tariffRefused ? GuiColor.Red : GuiColor.Green;

        };

        /// <summary>Publishes the taxes and fees that changed in the Gazette, under the name and title of whoever saved them.</summary>
        private void PostTaxChangesToGazette(
            WorldProperty dbCity,
            int citizenshipTaxBefore,
            int transportationTaxBefore,
            int exchangeTariffBefore,
            int salesTaxBefore,
            int shipyardFeeBefore)
        {
            var changes = new List<(string Name, string Before, string After)>
            {
                ("Citizenship tax", $"{citizenshipTaxBefore} cr per week", $"{dbCity.Taxes[PropertyTaxType.Citizenship]} cr per week"),
                ("Transportation tax", $"{transportationTaxBefore}%", $"{dbCity.Taxes[PropertyTaxType.Transportation]}%"),
                ("Trade Exchange tariff", $"{exchangeTariffBefore}%", $"{GetStoredExchangeTariff(dbCity)}%"),
                ("Sales tax", $"{salesTaxBefore}%", $"{CityStores.GetSalesTax(dbCity)}%")
            };

            if (Station.IsStation(dbCity))
                changes.Add(("Shipyard fee", $"{shipyardFeeBefore} cr", $"{StationBuildings.GetShipyardFee(dbCity)} cr"));

            var text = CityGazetteRules.BuildTaxChangeText(changes);
            if (text.Length == 0)
                return;

            var playerId = GetObjectUUID(Player);
            CityGazette.Post(
                dbCity.Id,
                CityGazetteEntryType.Tax,
                text,
                playerId,
                CityPowers.GetDelegateTitle(dbCity, playerId));
        }

        public Action ResetChanges() => () =>
        {
            RefreshPropertyDetails();
            RefreshTaxesAndFees();
        };

        public void ChangePrice(string recordId, int amount)
        {
            var dbCity = DB.Get<WorldProperty>(_cityId);
            RefreshPermissions();

            if (!CanAccessTreasury)
            {
                Instructions = "Insufficient permissions.";
                InstructionsColor = GuiColor.Red;
                return;
            }

            if (recordId == "WITHDRAW")
            {
                if (dbCity.Treasury < amount)
                {
                    Instructions = "Insufficient funds in treasury.";
                    InstructionsColor = GuiColor.Red;
                    return;
                }

                dbCity.Treasury -= amount;
                DB.Set(dbCity);
                CityTreasuryHistoryLog.Record(dbCity, CityTreasuryEntryType.Withdrawal, -amount, playerId: GetObjectUUID(Player));

                GiveGoldToCreature(Player, amount);
                Log.Write(LogGroup.Property, $"Player '{GetName(Player)}' ({GetPCPublicCDKey(Player)} / {GetObjectUUID(Player)}) withdrew {amount} credits from treasury of property '{dbCity.CustomName}' ({dbCity.Id})");

                RefreshPropertyDetails();
                Instructions = $"Withdrew {amount} credits from treasury.";
                InstructionsColor = GuiColor.Green;
            }
            else if (recordId == "DEPOSIT")
            {
                if (GetGold(Player) < amount)
                {
                    Instructions = "Insufficient credits in your inventory.";
                    InstructionsColor = GuiColor.Red;
                    return;
                }

                AssignCommand(Player, () => TakeGoldFromCreature(amount, Player, true));
                dbCity.Treasury += amount;
                DB.Set(dbCity);
                CityTreasuryHistoryLog.Record(dbCity, CityTreasuryEntryType.Deposit, amount, playerId: GetObjectUUID(Player));
                Log.Write(LogGroup.Property, $"Player '{GetName(Player)}' ({GetPCPublicCDKey(Player)} / {GetObjectUUID(Player)}) deposited {amount} credits into treasury of property '{dbCity.CustomName}' ({dbCity.Id})");

                RefreshPropertyDetails();
                Instructions = $"Deposited {amount} credits into treasury.";
                InstructionsColor = GuiColor.Green;
            }
        }
    }
}
