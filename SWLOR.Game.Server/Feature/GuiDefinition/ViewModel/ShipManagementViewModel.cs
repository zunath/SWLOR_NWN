using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.PlayerMarketService;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.TradeService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using PlayerShip = SWLOR.Game.Server.Entity.PlayerShip;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class ShipManagementViewModel : GuiViewModelBase<ShipManagementViewModel, ShipManagementPayload>
    {
        public const string BoardingOutOfCombatVariable = "SHIP_BOARDING_OUT_OF_COMBAT";
        public const string DetailsElement = "ship_management_details";
        public const string DetailsPartial = "SHIP_MANAGEMENT_DETAILS";

        private const string _blank = "Blank";
        private const int ShipsPerPage = 25;

        private int SelectedShipIndex { get; set; }
        private List<string> _shipIds { get; set; } = new List<string>();
        private Location _spaceLocation;
        private Location _landingLocation;
        private PlanetType _planetType;
        private bool _skipPageLoad;
        private List<PlayerShip> _myShips = new();
        private List<string> _sharedPropertyIds = new();

        public GuiBindingList<GuiComboEntry> PageNumbers
        {
            get => Get<GuiBindingList<GuiComboEntry>>();
            set => Set(value);
        }

        public int SelectedPageIndex
        {
            get => Get<int>();
            set
            {
                Set(value);

                if (!_skipPageLoad)
                    LoadPage();
            }
        }

        public string ShipCountRegistered
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiBindingList<string> ShipNames
        {
            get => Get<GuiBindingList<string>>();
            set => Set(value);
        }

        public GuiBindingList<bool> ShipToggles
        {
            get => Get<GuiBindingList<bool>>();
            set => Set(value);
        }

        public bool IsRegisterEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsUnregisterEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string ShipName
        {
            get => Get<string>();
            set => Set(value);
        }

        public string ShipType
        {
            get => Get<string>();
            set => Set(value);
        }

        public float Shields
        {
            get => Get<float>();
            set => Set(value);
        }

        public string ShieldsTooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public float Hull
        {
            get => Get<float>();
            set => Set(value);
        }

        public string HullTooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public float Capacitor
        {
            get => Get<float>();
            set => Set(value);
        }

        public string CapacitorTooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string ShieldRechargeRate
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool HighPower1Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower2Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower3Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower4Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower5Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower6Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower7Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool HighPower8Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string HighPower1Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower2Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower3Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower4Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower5Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower6Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower7Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower8Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HighPower1Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower2Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower3Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower4Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower5Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower6Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower7Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string HighPower8Resref
        {
            get => Get<string>();
            set => Set(value);
        }


        public bool LowPower1Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower2Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower3Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower4Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower5Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower6Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower7Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool LowPower8Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration1Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration2Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration3Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration4Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration5Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration6Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration7Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool Configuration8Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string LowPower1Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower2Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower3Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower4Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower5Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower6Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower7Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower8Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration1Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration2Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration3Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration4Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration5Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration6Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration7Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration8Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string LowPower1Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower2Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower3Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower4Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower5Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower6Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower7Resref
        {
            get => Get<string>();
            set => Set(value);
        }
        public string LowPower8Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration1Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration2Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration3Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration4Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration5Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration6Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration7Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Configuration8Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool MidPower1Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower2Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower3Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower4Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower5Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower6Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower7Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool MidPower8Visible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string MidPower1Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower2Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower3Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower4Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower5Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower6Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower7Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower8Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower1Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower2Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower3Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower4Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower5Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower6Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower7Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string MidPower8Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsMidPowerVisible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsConfigurationVisible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsBoardShipEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsNameEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsRefitEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsTransferEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsSaleEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string SaleButtonText
        {
            get => Get<string>();
            set => Set(value);
        }

        public string SalePrice
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsPermissionsEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsRemoveAccessEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string ShipLocation
        {
            get => Get<string>();
            set => Set(value);
        }

        /// <summary>The selected ship's hull traits (read-only), from the components it was built with.</summary>
        public string HullTraitsText
        {
            get => Get<string>();
            set => Set(value);
        }

        public string HullTraitsTooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        /// <summary>Which slots of the selected ship are crew stations, offline until crewed (empty for a solo hull).</summary>
        public string StationSlotsText
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsStationSlotsVisible
        {
            get => Get<bool>();
            set => Set(value);
        }

        /// <summary>The ship info line on a revamp hull's built-in hull, shield, Defense and Evasion (empty for a legacy ship).</summary>
        public string BuiltInHpText
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsBuiltInHpVisible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsMyShipsToggled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsMyShipsEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsOtherShipsToggled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsOtherShipsEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string RepairText
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsRepairEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        /// <summary>The selected ship's Standard design and the Hull Designs the player unlocked for its model.</summary>
        public GuiBindingList<GuiComboEntry> HullDesignOptions
        {
            get => Get<GuiBindingList<GuiComboEntry>>();
            set => Set(value);
        }

        public int SelectedHullDesignIndex
        {
            get => Get<int>();
            set => Set(value);
        }

        public bool IsHullDesignEnabled
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string RefitDesignText
        {
            get => Get<string>();
            set => Set(value);
        }

        /// <summary>The appearance of each entry in <see cref="HullDesignOptions"/>.</summary>
        private readonly List<AppearanceType> _hullDesignAppearances = new();

        private List<PlayerShip> GetMyShips()
        {
            return PlayerShipAccess.GetOwnedShips(GetObjectUUID(Player));
        }

        private void SetPageIndexWithoutLoad(int pageIndex)
        {
            var wasSkipping = _skipPageLoad;
            _skipPageLoad = true;
            SelectedPageIndex = pageIndex;
            _skipPageLoad = wasSkipping;
        }

        private void UpdatePagination(int totalCount)
        {
            var pagination = GuiPaginationState.Create(totalCount, ShipsPerPage, SelectedPageIndex);
            PageNumbers = pagination.PageNumbers;
            SetPageIndexWithoutLoad(pagination.SelectedPageIndex);
        }

        /// <summary>
        /// Shows the selected page of the active tab. Other Ships reads only that page's ships; the
        /// candidate property Ids are loaded once when the tab opens.
        /// </summary>
        private void LoadPage()
        {
            if (IsOtherShipsToggled)
            {
                var page = PlayerShipAccess.GetSharedShipsPage(_sharedPropertyIds, SelectedPageIndex, ShipsPerPage, out var totalCount);
                UpdatePagination(totalCount);
                LoadShips(page.Select(entry => (entry.Ship.Id, entry.Property.CustomName)));
            }
            else
            {
                UpdatePagination(_myShips.Count);
                LoadShips(_myShips
                    .Skip(SelectedPageIndex * ShipsPerPage)
                    .Take(ShipsPerPage)
                    .Select(ship => (ship.Id, DB.Get<WorldProperty>(ship.PropertyId)?.CustomName ?? "(Unregistered)")));
            }

            ToggleRegisterButtons();
            LoadShip();
        }

        /// <summary>
        /// Duplicate records resolve like Property.HasPropertyPermission. A missing record grants no access.
        /// </summary>
        private WorldPropertyPermission GetShipPermission(string propertyId)
        {
            var permissionQuery = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), GetObjectUUID(Player), false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false);
            return DB.Search(permissionQuery).FirstOrDefault();
        }

        /// <summary>Entering needs Enter Property, or a ship docked aboard that the player may pilot.</summary>
        private bool CanBoardShip(string propertyId)
        {
            return Property.HasPropertyPermission(Player, propertyId, PropertyPermissionType.EnterProperty) ||
                   Space.HasShipDockedAboard(Player, propertyId);
        }

        private int CalculateRepairBill(PlayerShip ship)
        {
            var playerId = GetObjectUUID(Player);
            var dbPlayer = DB.Get<Player>(playerId);
            var starportLevel = Property.GetEffectiveUpgradeLevel(dbPlayer.CitizenPropertyId, PropertyUpgradeType.StarportLevel);
            var detail = Space.FindShipDetail(ship.Status.ItemTag);
            var sizeMultiplier = ShipRepairBill.GetSizeMultiplier(detail?.Hull, ship.Status.CapitalShip);
            var vitals = GetVitalsForPlayer(ship);

            return ShipRepairBill.Calculate(
                vitals.MaxShield - vitals.Shield,
                vitals.MaxHull - vitals.Hull,
                sizeMultiplier,
                starportLevel,
                GetAbilityScore(Player, AbilityType.Social),
                EdictEffects.GetDrydockSubsidyDiscount(dbPlayer));
        }

        /// <summary>
        /// A docked ship's built-in hull and shield follow the Piloting rank of whoever flies it next, so the window
        /// shows and bills a docked ship as the player at the window would fly it, without saving anything: another
        /// player looking at a shared ship never changes it. A ship in space shows its pilot's numbers as saved.
        /// </summary>
        private (int Hull, int MaxHull, int Shield, int MaxShield) GetVitalsForPlayer(PlayerShip ship)
        {
            var status = ship.Status;
            var property = DB.Get<WorldProperty>(ship.PropertyId);
            if (property == null || property.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
                return (status.Hull, status.MaxHull, status.Shield, status.MaxShield);

            var (maxHull, maxShield) = Space.GetShipMaximumsFor(status, Player);
            return (System.Math.Min(status.Hull, maxHull), maxHull, System.Math.Min(status.Shield, maxShield), maxShield);
        }

        protected override void Initialize(ShipManagementPayload initialPayload)
        {
            // The details panel goes in first, so the values set below reach controls that are on screen.
            ChangePartialView(DetailsElement, DetailsPartial);

            _planetType = initialPayload.PlanetType;

            List<PlayerShip> dbPlayerShips;
            if (!string.IsNullOrWhiteSpace(initialPayload.SpecificPropertyId))
            {
                var query = new DBQuery<PlayerShip>()
                    .AddFieldSearch(nameof(PlayerShip.PropertyId), initialPayload.SpecificPropertyId, false);
                dbPlayerShips = DB.Search(query).ToList();

                var dbProperty = DB.Get<WorldProperty>(initialPayload.SpecificPropertyId);
                var spacePropertyLocation = dbProperty.Positions[PropertyLocationType.SpacePosition];
                var spaceArea = Area.GetAreaByResref(spacePropertyLocation.AreaResref);
                var spacePosition = Vector3(spacePropertyLocation.X, spacePropertyLocation.Y, spacePropertyLocation.Z);
                _spaceLocation = Location(spaceArea, spacePosition, spacePropertyLocation.Orientation);

                var landingPropertyLocation = dbProperty.Positions[PropertyLocationType.DockPosition];
                uint landingArea;
                if (string.IsNullOrWhiteSpace(landingPropertyLocation.AreaResref))
                {
                    landingArea = Property.TryGetLoadedInstance(landingPropertyLocation.InstancePropertyId, out var landingInstance)
                        ? landingInstance.Area
                        : OBJECT_INVALID;
                }
                else
                {
                    landingArea = Area.GetAreaByResref(landingPropertyLocation.AreaResref);
                }

                var landingPosition = Vector3(landingPropertyLocation.X, landingPropertyLocation.Y, landingPropertyLocation.Z);
                _landingLocation = Location(landingArea, landingPosition, landingPropertyLocation.Orientation);

                IsOtherShipsEnabled = false;
            }
            else
            {
                _spaceLocation = initialPayload.SpaceLocation;
                _landingLocation = initialPayload.LandingLocation;
                dbPlayerShips = GetMyShips();

                IsOtherShipsEnabled = true;
            }

            _skipPageLoad = true;
            _myShips = dbPlayerShips;
            _sharedPropertyIds = new List<string>();
            ShipCountRegistered = $"Ships: {dbPlayerShips.Count} / {Space.MaxRegisteredShips}";
            IsMyShipsToggled = true;
            IsOtherShipsToggled = false;
            SelectedPageIndex = 0;
            LoadPage();

            SalePrice = string.Empty;
            WatchOnClient(model => model.ShipName);
            WatchOnClient(model => model.SalePrice);
            WatchOnClient(model => model.SelectedPageIndex);
            // The Refit button reads the design the player picked, which only reaches the server through this watch.
            WatchOnClient(model => model.SelectedHullDesignIndex);
            _skipPageLoad = false;
        }

        /// <summary>
        /// The selected ship as saved now, or null when nothing is selected or the ship was unregistered since the list
        /// was built (its record and property are deleted).
        /// </summary>
        private PlayerShip GetSelectedShip()
        {
            if (SelectedShipIndex < 0 || SelectedShipIndex >= _shipIds.Count)
                return null;

            var ship = DB.Get<PlayerShip>(_shipIds[SelectedShipIndex]);
            return ship != null && DB.Get<WorldProperty>(ship.PropertyId) != null ? ship : null;
        }

        private void LoadShip()
        {
            if (SelectedShipIndex > -1 && GetSelectedShip() == null)
            {
                if (SelectedShipIndex < ShipToggles.Count)
                    ShipToggles[SelectedShipIndex] = false;
                SelectedShipIndex = -1;
                FloatingTextStringOnCreature("That ship is no longer registered.", Player, false);
            }

            if (SelectedShipIndex <= -1)
            {
                ShipName = "[Select a Ship]";
                ShipType = string.Empty;

                Shields = 0f;
                ShieldsTooltip = string.Empty;

                Hull = 0f;
                HullTooltip = string.Empty;

                Capacitor = 0f;
                CapacitorTooltip = string.Empty;

                ShieldRechargeRate = string.Empty;

                HighPower1Visible = false;
                HighPower2Visible = false;
                HighPower3Visible = false;
                HighPower4Visible = false;
                HighPower5Visible = false;
                HighPower6Visible = false;
                HighPower7Visible = false;
                HighPower8Visible = false;

                HighPower1Tooltip = string.Empty;
                HighPower2Tooltip = string.Empty;
                HighPower3Tooltip = string.Empty;
                HighPower4Tooltip = string.Empty;
                HighPower5Tooltip = string.Empty;
                HighPower6Tooltip = string.Empty;
                HighPower7Tooltip = string.Empty;
                HighPower8Tooltip = string.Empty;

                HighPower1Resref = _blank;
                HighPower2Resref = _blank;
                HighPower3Resref = _blank;
                HighPower4Resref = _blank;
                HighPower5Resref = _blank;
                HighPower6Resref = _blank;
                HighPower7Resref = _blank;
                HighPower8Resref = _blank;

                for (var slot = 1; slot <= 8; slot++)
                {
                    SetMidSlot(slot, false, _blank, string.Empty);
                }

                IsMidPowerVisible = false;
                IsConfigurationVisible = true;

                LowPower1Visible = false;
                LowPower2Visible = false;
                LowPower3Visible = false;
                LowPower4Visible = false;
                LowPower5Visible = false;
                LowPower6Visible = false;
                LowPower7Visible = false;
                LowPower8Visible = false;

                Configuration1Visible = false;
                Configuration2Visible = false;
                Configuration3Visible = false;
                Configuration4Visible = false;
                Configuration5Visible = false;
                Configuration6Visible = false;
                Configuration7Visible = false;
                Configuration8Visible = false;

                LowPower1Tooltip = string.Empty;
                LowPower2Tooltip = string.Empty;
                LowPower3Tooltip = string.Empty;
                LowPower4Tooltip = string.Empty;
                LowPower5Tooltip = string.Empty;
                LowPower6Tooltip = string.Empty;
                LowPower7Tooltip = string.Empty;
                LowPower8Tooltip = string.Empty;

                LowPower1Resref = _blank;
                LowPower2Resref = _blank;
                LowPower3Resref = _blank;
                LowPower4Resref = _blank;
                LowPower5Resref = _blank;
                LowPower6Resref = _blank;
                LowPower7Resref = _blank;
                LowPower8Resref = _blank;

                Configuration1Resref = _blank;
                Configuration2Resref = _blank;
                Configuration3Resref = _blank;
                Configuration4Resref = _blank;
                Configuration5Resref = _blank;
                Configuration6Resref = _blank;
                Configuration7Resref = _blank;
                Configuration8Resref = _blank;

                IsRefitEnabled = false;
                IsBoardShipEnabled = false;
                IsPermissionsEnabled = false;
                IsNameEnabled = false;
                ShipLocation = string.Empty;
                HullTraitsText = string.Empty;
                HullTraitsTooltip = string.Empty;
                StationSlotsText = string.Empty;
                IsStationSlotsVisible = false;
                BuiltInHpText = string.Empty;
                IsBuiltInHpVisible = false;
                IsRepairEnabled = false;
                RepairText = "Repair";
                LoadHullDesigns(null, null, false);
            }
            else
            {
                var shipId = _shipIds[SelectedShipIndex];
                var ship = DB.Get<PlayerShip>(shipId);
                var shipDetail = Space.GetShipDetailByItemTag(ship.Status.ItemTag);
                var property = DB.Get<WorldProperty>(ship.PropertyId);

                var permission = GetShipPermission(ship.PropertyId);
                var hasAccess = permission != null;
                var isDockedAboard = Space.IsDockedAboardHost(ship, out var hostName);
                var currentLocation = GetShipLocation(ship, property, out var isDockInstanceLoading);
                var isAtCurrentLocation = currentLocation == GetArea(Player);
                var isInSpace = property.Positions.ContainsKey(PropertyLocationType.CurrentPosition);
                var gold = GetGold(Player);
                var repairPrice = CalculateRepairBill(ship);

                ShipName = property.CustomName;
                ShipType = $"Type: {shipDetail.Name}";

                var vitals = GetVitalsForPlayer(ship);
                Shields = (float)vitals.Shield / vitals.MaxShield;
                ShieldsTooltip = $"Shields: {vitals.Shield} / {vitals.MaxShield}";

                Hull = (float)vitals.Hull / vitals.MaxHull;
                HullTooltip = $"Hull: {vitals.Hull} / {vitals.MaxHull}";

                Capacitor = (float)ship.Status.Capacitor / ship.Status.MaxCapacitor;
                CapacitorTooltip = $"Capacitor: {ship.Status.Capacitor} / {ship.Status.MaxCapacitor}";

                ShieldRechargeRate = $"{ship.Status.ShieldRechargeRate}s";

                HighPower1Visible = shipDetail.HighPowerNodes >= 1;
                HighPower2Visible = shipDetail.HighPowerNodes >= 2;
                HighPower3Visible = shipDetail.HighPowerNodes >= 3;
                HighPower4Visible = shipDetail.HighPowerNodes >= 4;
                HighPower5Visible = shipDetail.HighPowerNodes >= 5;
                HighPower6Visible = shipDetail.HighPowerNodes >= 6;
                HighPower7Visible = shipDetail.HighPowerNodes >= 7;
                HighPower8Visible = shipDetail.HighPowerNodes >= 8;

                var module = ship.Status.HighPowerModules.ContainsKey(1)
                    ? ship.Status.HighPowerModules[1]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower1Resref = detail.Texture;
                    HighPower1Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower1Resref = _blank;
                    HighPower1Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(2)
                    ? ship.Status.HighPowerModules[2]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower2Resref = detail.Texture;
                    HighPower2Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower2Resref = _blank;
                    HighPower2Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(3)
                    ? ship.Status.HighPowerModules[3]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower3Resref = detail.Texture;
                    HighPower3Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower3Resref = _blank;
                    HighPower3Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(4)
                    ? ship.Status.HighPowerModules[4]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower4Resref = detail.Texture;
                    HighPower4Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower4Resref = _blank;
                    HighPower4Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(5)
                    ? ship.Status.HighPowerModules[5]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower5Resref = detail.Texture;
                    HighPower5Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower5Resref = _blank;
                    HighPower5Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(6)
                    ? ship.Status.HighPowerModules[6]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower6Resref = detail.Texture;
                    HighPower6Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower6Resref = _blank;
                    HighPower6Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(7)
                    ? ship.Status.HighPowerModules[7]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower7Resref = detail.Texture;
                    HighPower7Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower7Resref = _blank;
                    HighPower7Tooltip = string.Empty;
                }

                module = ship.Status.HighPowerModules.ContainsKey(8)
                    ? ship.Status.HighPowerModules[8]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    HighPower8Resref = detail.Texture;
                    HighPower8Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    HighPower8Resref = _blank;
                    HighPower8Tooltip = string.Empty;
                }

                LowPower1Visible = shipDetail.LowPowerNodes >= 1;
                LowPower2Visible = shipDetail.LowPowerNodes >= 2;
                LowPower3Visible = shipDetail.LowPowerNodes >= 3;
                LowPower4Visible = shipDetail.LowPowerNodes >= 4;
                LowPower5Visible = shipDetail.LowPowerNodes >= 5;
                LowPower6Visible = shipDetail.LowPowerNodes >= 6;
                LowPower7Visible = shipDetail.LowPowerNodes >= 7;
                LowPower8Visible = shipDetail.LowPowerNodes >= 8;

                module = ship.Status.LowPowerModules.ContainsKey(1)
                    ? ship.Status.LowPowerModules[1]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower1Resref = detail.Texture;
                    LowPower1Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower1Resref = _blank;
                    LowPower1Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(2)
                    ? ship.Status.LowPowerModules[2]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower2Resref = detail.Texture;
                    LowPower2Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower2Resref = _blank;
                    LowPower2Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(3)
                    ? ship.Status.LowPowerModules[3]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower3Resref = detail.Texture;
                    LowPower3Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower3Resref = _blank;
                    LowPower3Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(4)
                    ? ship.Status.LowPowerModules[4]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower4Resref = detail.Texture;
                    LowPower4Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower4Resref = _blank;
                    LowPower4Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(5)
                    ? ship.Status.LowPowerModules[5]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower5Resref = detail.Texture;
                    LowPower5Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower5Resref = _blank;
                    LowPower5Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(6)
                    ? ship.Status.LowPowerModules[6]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower6Resref = detail.Texture;
                    LowPower6Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower6Resref = _blank;
                    LowPower6Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(7)
                    ? ship.Status.LowPowerModules[7]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower7Resref = detail.Texture;
                    LowPower7Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower7Resref = _blank;
                    LowPower7Tooltip = string.Empty;
                }

                module = ship.Status.LowPowerModules.ContainsKey(8)
                    ? ship.Status.LowPowerModules[8]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    LowPower8Resref = detail.Texture;
                    LowPower8Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    LowPower8Resref = _blank;
                    LowPower8Tooltip = string.Empty;
                }

                for (var slot = 1; slot <= 8; slot++)
                {
                    var midModule = ship.Status.MidPowerModules.GetValueOrDefault(slot);
                    var midDetail = midModule == null ? null : Space.GetShipModuleDetailByItemTag(midModule.ItemTag);
                    SetMidSlot(slot, shipDetail.MidPowerNodes >= slot, midDetail?.Texture ?? _blank,
                        midDetail == null ? string.Empty : ShipTraitRules.ModuleTooltip(midDetail.Name, midModule.Traits));
                }

                // Legacy hulls have no mid slots and revamp hulls have no configuration slots.
                IsMidPowerVisible = shipDetail.MidPowerNodes > 0;
                IsConfigurationVisible = shipDetail.ConfigurationNodes > 0;

                Configuration1Visible = shipDetail.ConfigurationNodes >= 1;
                Configuration2Visible = shipDetail.ConfigurationNodes >= 2;
                Configuration3Visible = shipDetail.ConfigurationNodes >= 3;
                Configuration4Visible = shipDetail.ConfigurationNodes >= 4;
                Configuration5Visible = shipDetail.ConfigurationNodes >= 5;
                Configuration6Visible = shipDetail.ConfigurationNodes >= 6;
                Configuration7Visible = shipDetail.ConfigurationNodes >= 7;
                Configuration8Visible = shipDetail.ConfigurationNodes >= 8;

                module = ship.Status.ConfigurationModules.ContainsKey(1)
                    ? ship.Status.ConfigurationModules[1]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration1Resref = detail.Texture;
                    Configuration1Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration1Resref = _blank;
                    Configuration1Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(2)
                    ? ship.Status.ConfigurationModules[2]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration2Resref = detail.Texture;
                    Configuration2Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration2Resref = _blank;
                    Configuration2Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(3)
                    ? ship.Status.ConfigurationModules[3]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration3Resref = detail.Texture;
                    Configuration3Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration3Resref = _blank;
                    Configuration3Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(4)
                    ? ship.Status.ConfigurationModules[4]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration4Resref = detail.Texture;
                    Configuration4Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration4Resref = _blank;
                    Configuration4Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(5)
                    ? ship.Status.ConfigurationModules[5]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration5Resref = detail.Texture;
                    Configuration5Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration5Resref = _blank;
                    Configuration5Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(6)
                    ? ship.Status.ConfigurationModules[6]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration6Resref = detail.Texture;
                    Configuration6Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration6Resref = _blank;
                    Configuration6Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(7)
                    ? ship.Status.ConfigurationModules[7]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration7Resref = detail.Texture;
                    Configuration7Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration7Resref = _blank;
                    Configuration7Tooltip = string.Empty;
                }

                module = ship.Status.ConfigurationModules.ContainsKey(8)
                    ? ship.Status.ConfigurationModules[8]
                    : null;
                if (module != null)
                {
                    var detail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                    Configuration8Resref = detail.Texture;
                    Configuration8Tooltip = ShipTraitRules.ModuleTooltip(detail.Name, module.Traits);
                }
                else
                {
                    Configuration8Resref = _blank;
                    Configuration8Tooltip = string.Empty;
                }

                IsBoardShipEnabled = CanBoardShip(ship.PropertyId) && isAtCurrentLocation;
                IsNameEnabled = hasAccess && permission.Permissions.GetValueOrDefault(PropertyPermissionType.RenameProperty) && isAtCurrentLocation;
                IsRefitEnabled = hasAccess && permission.Permissions.GetValueOrDefault(PropertyPermissionType.RefitShip) && isAtCurrentLocation &&
                                 !ShipTransfer.IsListedForSale(ship.Id);
                IsPermissionsEnabled = hasAccess && permission.GrantPermissions.Any(x => x.Value) && isAtCurrentLocation;
                HullTraitsText = ShipTraitRules.HullTraitsText(ship.Status.HullTraits);
                HullTraitsTooltip = ShipTraitRules.HullTraitsTooltip(ship.Status.HullTraits);
                ApplyStationSlotTooltips(ship.Status);
                StationSlotsText = ShipStationSlotRules.GetStationSummary(ship.Status.Size, ship.Status.SlotTags);
                IsStationSlotsVisible = !string.IsNullOrEmpty(StationSlotsText);
                IsBuiltInHpVisible = shipDetail.Hull != null;
                BuiltInHpText = IsBuiltInHpVisible ? ShipHpSteps.Description : string.Empty;
                ShipLocation = isDockedAboard
                    ? $"Docked aboard {hostName}"
                    : isInSpace
                        ? "In Space"
                        : isDockInstanceLoading
                            ? "Docked (loading...)"
                            : PropertyAreaName.ForPlayers(GetName(currentLocation));
                var listing = ShipTransfer.GetListing(ship.Id);
                if (listing is { IsListed: true })
                    ShipLocation += $" - listed for sale ({listing.Price} cr)";
                IsRepairEnabled = (vitals.Shield < vitals.MaxShield ||
                                  vitals.Hull < vitals.MaxHull) &&
                                  gold >= repairPrice &&
                                  isAtCurrentLocation;
                RepairText = $"Repair ({repairPrice} cr)";
                LoadHullDesigns(ship, shipDetail, IsRefitEnabled && !isInSpace && !isDockedAboard);
            }

            ToggleRegisterButtons();
        }

        /// <summary>
        /// Fills the Hull Design list for the selected ship: its Standard design and the designs the player unlocked
        /// for its model, with the ship's current design selected.
        /// </summary>
        private void LoadHullDesigns(PlayerShip ship, ShipDetail shipDetail, bool canRefit)
        {
            _hullDesignAppearances.Clear();
            var options = new GuiBindingList<GuiComboEntry>();
            if (ship == null || shipDetail == null)
            {
                HullDesignOptions = options;
                SelectedHullDesignIndex = 0;
                IsHullDesignEnabled = false;
                RefitDesignText = "Refit Design";
                return;
            }

            var dbPlayer = DB.Get<Player>(GetObjectUUID(Player));
            _hullDesignAppearances.Add(shipDetail.Appearance);
            options.Add(new GuiComboEntry(HullDesignRules.StandardDesignName, 0));
            foreach (var design in HullDesignRules.UnlockedFor(ship.Status.ItemTag, dbPlayer.UnlockedHullDesigns))
            {
                options.Add(new GuiComboEntry(design.Name, _hullDesignAppearances.Count));
                _hullDesignAppearances.Add(design.Appearance);
            }

            var current = Space.GetShipAppearance(ship, shipDetail);
            HullDesignOptions = options;
            SelectedHullDesignIndex = Math.Max(0, _hullDesignAppearances.IndexOf(current));
            IsHullDesignEnabled = canRefit && _hullDesignAppearances.Count > 1;
            RefitDesignText = $"Refit Design ({HullDesignRules.RefitFee(ship.Status.Size)} cr)";
        }

        /// <summary>A starport Refit: changes the selected ship to the chosen Hull Design, for a fee.</summary>
        public Action OnClickRefitDesign() => () =>
        {
            if (SelectedShipIndex <= -1 || SelectedHullDesignIndex < 0 || SelectedHullDesignIndex >= _hullDesignAppearances.Count)
                return;

            var dbShip = GetSelectedShip();
            if (dbShip == null)
            {
                LoadShip();
                return;
            }

            var shipDetail = Space.GetShipDetailByItemTag(dbShip.Status.ItemTag);
            var appearance = _hullDesignAppearances[SelectedHullDesignIndex];
            if (appearance == Space.GetShipAppearance(dbShip, shipDetail))
            {
                FloatingTextStringOnCreature("The ship already has that design.", Player, false);
                return;
            }

            var fee = HullDesignRules.RefitFee(dbShip.Status.Size);
            var designName = HullDesignRules.DesignName(dbShip.Status.ItemTag, shipDetail.Appearance, appearance);
            var shipId = dbShip.Id;
            ShowModal($"A refit to the {designName} design will cost you {fee} credits. Will you pay for the refit?", () =>
            {
                var player = Player;
                AssignCommand(player, () => CompleteRefit(player, shipId, appearance, fee, designName));
            });
        };

        /// <summary>
        /// Runs on the player's queue (TakeGoldFromCreature does nothing from a NUI handler): checks the refit again on
        /// the ship as saved now, takes the fee with a mark naming the ship, then saves the new design with the payment's
        /// id. A restart before that save returns the fee at the next login (<see cref="CreditPayments"/>).
        /// </summary>
        private void CompleteRefit(uint player, string shipId, AppearanceType appearance, int fee, string designName)
        {
            // The ship may have flown, or the Refit Ship permission been revoked, while the fee was confirmed.
            var dbShip = GetShipToRefit(shipId);
            if (dbShip == null)
                return;

            var shipDetail = Space.GetShipDetailByItemTag(dbShip.Status.ItemTag);
            // Another confirmed refit may have given the ship this design since the fee was offered.
            if (appearance == Space.GetShipAppearance(dbShip, shipDetail))
            {
                FloatingTextStringOnCreature("The ship already has that design.", player, false);
                if (Gui.IsWindowOpen(player, GuiWindowType.ShipManagement))
                    LoadShip();
                return;
            }

            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (!HullDesignRules.CanRefitTo(dbShip.Status.ItemTag, shipDetail.Appearance, appearance, dbPlayer.UnlockedHullDesigns))
            {
                FloatingTextStringOnCreature(ColorToken.Red("You have not unlocked that design."), player, false);
                return;
            }

            if (GetGold(player) < fee)
            {
                FloatingTextStringOnCreature(ColorToken.Red("Not enough credits!"), player, false);
                return;
            }

            var mark = CreditPayments.NewMark(CreditPaymentKind.HullRefit, dbShip.Id, fee);
            if (!CreditPayments.TryTakeSaved(player, mark))
            {
                FloatingTextStringOnCreature(ColorToken.Red("Your character could not be saved, so nothing was paid."), player, false);
                return;
            }

            dbShip.HullDesignAppearance = appearance == shipDetail.Appearance ? 0 : (int)appearance;
            CreditPayments.RecordOn(dbShip, player, mark);
            DB.Set(dbShip);
            CreditPayments.Retire(player);

            FloatingTextStringOnCreature(ColorToken.Green($"Ship refitted to the {designName} design!"), player, false);
            if (Gui.IsWindowOpen(player, GuiWindowType.ShipManagement))
                LoadShip();
        }

        /// <summary>
        /// Adds each station slot's seat to its tooltip (plan section 10), so a player sees which slots work only while
        /// crewed. Runs after the slot tooltips are filled.
        /// </summary>
        private void ApplyStationSlotTooltips(ShipStatus status)
        {
            string Tip(string tooltip, ShipModulePowerType row, int slot) =>
                ShipStationSlotRules.GetSlotTooltip(tooltip, status.Size, status.SlotTags, ShipStatCalculator.GetHotbarSlot(row, slot));

            HighPower1Tooltip = Tip(HighPower1Tooltip, ShipModulePowerType.High, 1);
            HighPower2Tooltip = Tip(HighPower2Tooltip, ShipModulePowerType.High, 2);
            HighPower3Tooltip = Tip(HighPower3Tooltip, ShipModulePowerType.High, 3);
            HighPower4Tooltip = Tip(HighPower4Tooltip, ShipModulePowerType.High, 4);
            HighPower5Tooltip = Tip(HighPower5Tooltip, ShipModulePowerType.High, 5);
            HighPower6Tooltip = Tip(HighPower6Tooltip, ShipModulePowerType.High, 6);
            HighPower7Tooltip = Tip(HighPower7Tooltip, ShipModulePowerType.High, 7);
            HighPower8Tooltip = Tip(HighPower8Tooltip, ShipModulePowerType.High, 8);
            MidPower1Tooltip = Tip(MidPower1Tooltip, ShipModulePowerType.Mid, 1);
            MidPower2Tooltip = Tip(MidPower2Tooltip, ShipModulePowerType.Mid, 2);
            MidPower3Tooltip = Tip(MidPower3Tooltip, ShipModulePowerType.Mid, 3);
            MidPower4Tooltip = Tip(MidPower4Tooltip, ShipModulePowerType.Mid, 4);
            MidPower5Tooltip = Tip(MidPower5Tooltip, ShipModulePowerType.Mid, 5);
            MidPower6Tooltip = Tip(MidPower6Tooltip, ShipModulePowerType.Mid, 6);
            MidPower7Tooltip = Tip(MidPower7Tooltip, ShipModulePowerType.Mid, 7);
            MidPower8Tooltip = Tip(MidPower8Tooltip, ShipModulePowerType.Mid, 8);
            LowPower1Tooltip = Tip(LowPower1Tooltip, ShipModulePowerType.Low, 1);
            LowPower2Tooltip = Tip(LowPower2Tooltip, ShipModulePowerType.Low, 2);
            LowPower3Tooltip = Tip(LowPower3Tooltip, ShipModulePowerType.Low, 3);
            LowPower4Tooltip = Tip(LowPower4Tooltip, ShipModulePowerType.Low, 4);
            LowPower5Tooltip = Tip(LowPower5Tooltip, ShipModulePowerType.Low, 5);
            LowPower6Tooltip = Tip(LowPower6Tooltip, ShipModulePowerType.Low, 6);
            LowPower7Tooltip = Tip(LowPower7Tooltip, ShipModulePowerType.Low, 7);
            LowPower8Tooltip = Tip(LowPower8Tooltip, ShipModulePowerType.Low, 8);
        }

        private void SetMidSlot(int slot, bool visible, string resref, string tooltip)
        {
            switch (slot)
            {
                case 1: MidPower1Visible = visible; MidPower1Resref = resref; MidPower1Tooltip = tooltip; break;
                case 2: MidPower2Visible = visible; MidPower2Resref = resref; MidPower2Tooltip = tooltip; break;
                case 3: MidPower3Visible = visible; MidPower3Resref = resref; MidPower3Tooltip = tooltip; break;
                case 4: MidPower4Visible = visible; MidPower4Resref = resref; MidPower4Tooltip = tooltip; break;
                case 5: MidPower5Visible = visible; MidPower5Resref = resref; MidPower5Tooltip = tooltip; break;
                case 6: MidPower6Visible = visible; MidPower6Resref = resref; MidPower6Tooltip = tooltip; break;
                case 7: MidPower7Visible = visible; MidPower7Resref = resref; MidPower7Tooltip = tooltip; break;
                case 8: MidPower8Visible = visible; MidPower8Resref = resref; MidPower8Tooltip = tooltip; break;
            }
        }

        private uint GetShipLocation(PlayerShip ship, WorldProperty property, out bool isDockInstanceLoading)
        {
            isDockInstanceLoading = false;

            // A ship docked aboard another travels with it and is reached through that ship. One docked at a derelict is
            // out at the derelict, not at the starport it last landed at.
            if (property.Positions.ContainsKey(PropertyLocationType.CurrentPosition) ||
                Space.IsDockedAboardHost(ship, out _) ||
                Space.IsDockedAtDerelict(ship, out _))
            {
                return OBJECT_INVALID;
            }

            var landingLocation = property.Positions[PropertyLocationType.DockPosition];
            uint area;
            if (string.IsNullOrWhiteSpace(landingLocation.AreaResref))
            {
                if (Property.TryGetLoadedInstance(landingLocation.InstancePropertyId, out var instance))
                {
                    area = instance.Area;
                }
                else
                {
                    isDockInstanceLoading = true;
                    area = OBJECT_INVALID;
                }
            }
            else
            {
                area = Area.GetAreaByResref(landingLocation.AreaResref);
            }

            return area;
        }

        /// <summary>
        /// The ship as saved now, when it is still docked where the player stands. The window's buttons reflect when it
        /// loaded the ship, which may since have flown, been unregistered or moved. A ship whose pilot is launching it
        /// has no space position until they arrive, but it is leaving: it is not docked here.
        /// </summary>
        private PlayerShip GetShipDockedHere(string shipId)
        {
            var dbShip = DB.Get<PlayerShip>(shipId);
            var dbProperty = dbShip == null ? null : DB.Get<WorldProperty>(dbShip.PropertyId);
            if (dbProperty != null && !Space.IsShipLaunchPending(shipId) && GetShipLocation(dbShip, dbProperty, out _) == GetArea(Player))
                return dbShip;

            FloatingTextStringOnCreature("That ship is no longer docked here.", Player, false);
            RefreshShipIfOpen(dbShip);
            return null;
        }

        /// <summary>
        /// The ship as saved now, when the player may still refit it here (its modules and its design). A ship listed on
        /// the market is locked, so a buyer gets the fittings the listing showed them.
        /// </summary>
        private PlayerShip GetShipToRefit(string shipId)
        {
            var dbShip = GetShipDockedHere(shipId);
            if (dbShip == null)
                return null;

            if (ShipTransfer.IsListedForSale(dbShip.Id))
            {
                FloatingTextStringOnCreature("This ship is listed for sale and cannot be refitted until the listing ends.", Player, false);
                RefreshShipIfOpen(dbShip);
                return null;
            }

            var access = GetShipPermission(dbShip.PropertyId);
            if (access != null && access.Permissions.GetValueOrDefault(PropertyPermissionType.RefitShip))
                return dbShip;

            FloatingTextStringOnCreature("You no longer have permission to refit that ship.", Player, false);
            RefreshShipIfOpen(dbShip);
            return null;
        }

        private void RefreshShipIfOpen(PlayerShip dbShip)
        {
            if (dbShip != null && Gui.IsWindowOpen(Player, GuiWindowType.ShipManagement))
                LoadShip();
        }

        private void ToggleRegisterButtons()
        {
            IsRegisterEnabled = _shipIds.Count < Space.MaxRegisteredShips && IsMyShipsToggled;

            var dbShip = GetSelectedShip();
            if (dbShip != null)
            {
                var playerId = GetObjectUUID(Player);
                var shipId = dbShip.Id;
                var dbProperty = DB.Get<WorldProperty>(dbShip.PropertyId);
                var shipLocation = GetShipLocation(dbShip, dbProperty, out _);
                var isOwner = playerId == dbProperty.OwnerPlayerId;
                var isDockedHere = shipLocation == GetArea(Player);
                var isListed = ShipTransfer.IsListedForSale(shipId);
                IsUnregisterEnabled = isDockedHere && isOwner;
                IsRemoveAccessEnabled = IsOtherShipsToggled && playerId != dbShip.OwnerPlayerId;
                IsTransferEnabled = isDockedHere && isOwner && !isListed;
                IsSaleEnabled = isOwner && (isListed || isDockedHere);
                SaleButtonText = isListed ? "Cancel Sale" : "List for Sale";
            }
            else
            {
                IsUnregisterEnabled = false;
                IsRemoveAccessEnabled = false;
                IsTransferEnabled = false;
                IsSaleEnabled = false;
                SaleButtonText = "List for Sale";
            }
        }

        public Action OnClickShip() => () =>
        {
            if (SelectedShipIndex > -1)
                ShipToggles[SelectedShipIndex] = false;

            var index = NuiGetEventArrayIndex();
            SelectedShipIndex = index;
            ShipToggles[index] = true;

            LoadShip();
        };

        public Action OnClickRegisterShip() => () =>
        {
            Targeting.EnterTargetingMode(Player, ObjectType.Item, "Please click on a ship deed within your inventory.",
                item =>
            {
                if (GetItemPossessor(item) != Player)
                {
                    FloatingTextStringOnCreature("Item must be in your inventory.", Player, false);
                    return;
                }

                if (!Space.IsItemShip(item))
                {
                    FloatingTextStringOnCreature("Only ship deeds may be targeted.", Player, false);
                    return;
                }

                if (!Item.CanCreatureUseItem(Player, item))
                {
                    FloatingTextStringOnCreature("You do not meet the requirements necessary to register this ship.", Player, false);
                    return;
                }

                var playerId = GetObjectUUID(Player);
                var query = new DBQuery<PlayerShip>()
                    .AddFieldSearch(nameof(PlayerShip.OwnerPlayerId), playerId, false);
                var registeredShipCount = (int)DB.SearchCount(query);

                if (registeredShipCount >= Space.MaxRegisteredShips)
                {
                    FloatingTextStringOnCreature($"You may only have {Space.MaxRegisteredShips} ships registered at a time.", Player, false);
                    return;
                }

                // Validation passed. Add the ship and register it under this player.
                var itemTag = GetTag(item);
                var shipDetail = Space.GetShipDetailByItemTag(itemTag);
                var bonuses = Space.GetShipBonuses(item);

                // Spawn the property associated with this ship.
                var property = Property.CreateStarship(
                    Player,
                    shipDetail.Layout,
                    _planetType,
                    _spaceLocation,
                    _landingLocation);

                var ship = new PlayerShip
                {
                    OwnerPlayerId = playerId,
                    PropertyId = property.Id,
                    SerializedItem = ObjectPlugin.Serialize(item),
                    Status = new ShipStatus
                    {
                        ItemTag = itemTag,
                        RequiredSkills = Item.GetRequiredSkills(item),
                        HullTraits = ShipComponents.GetTraitsOrNull(item),
                        DeedBonuses = bonuses,
                        Shield = shipDetail.MaxShield + bonuses.Shield,
                        MaxShield = shipDetail.MaxShield + bonuses.Shield,
                        Hull = shipDetail.MaxHull + bonuses.Hull,
                        MaxHull = shipDetail.MaxHull + bonuses.Hull,
                        Capacitor = shipDetail.MaxCapacitor + bonuses.Capacitor,
                        MaxCapacitor = shipDetail.MaxCapacitor + bonuses.Capacitor,
                        EMDamage = bonuses.EMDamage,
                        ExplosiveDamage = bonuses.ExplosiveDamage,
                        ThermalDamage = bonuses.ThermalDamage,
                        EMDefense = shipDetail.EMDefense + bonuses.EMDefense,
                        ExplosiveDefense = shipDetail.ExplosiveDefense + bonuses.ExplosiveDefense,
                        ThermalDefense = shipDetail.ThermalDefense + bonuses.ThermalDefense,
                        Accuracy = shipDetail.Accuracy + bonuses.Accuracy,
                        Evasion = shipDetail.Evasion + bonuses.Evasion,
                        ShieldRechargeRate = shipDetail.ShieldRechargeRate - bonuses.ShieldRechargeRate,
                        CapitalShip = shipDetail.CapitalShip,
                        Size = shipDetail.Size == ShipSize.Invalid ? ShipSize.Small : shipDetail.Size
                    }
                };
                // A revamp hull takes its stats from the hull and the pilot, and starts full.
                Space.RecalculateShipStats(ship.Status, Player, true);
                // The deed is marked and saved with the character before the ship is saved: a login after a restart in
                // between removes a marked deed whose ship exists (Space.SettleShipItemMoves).
                if (!Space.MarkDeedRegistering(Player, item, ship.Id))
                {
                    Property.DeleteProperty(property);
                    FloatingTextStringOnCreature(ColorToken.Red("Your character could not be saved, so the ship was not registered."), Player, false);
                    return;
                }

                DB.Set(ship);
                // The receipt keeps the deed's removal at the next login even if the ship is sold and unregistered first.
                Space.SaveRegistrationReceipt(Player, ship.Id);

                // Update the UI with the new ship details.
                ShipCountRegistered = $"Ships: {registeredShipCount + 1} / {Space.MaxRegisteredShips}";
                _myShips.Add(ship);
                _shipIds.Add(ship.Id);
                ShipNames.Add(property.CustomName);
                ShipToggles.Add(false);
                ToggleRegisterButtons();

                DestroyObject(item);

                FloatingTextStringOnCreature("Ship registered!", Player, false);
            });
        };

        public Action OnClickUnregisterShip() => () =>
        {
            ShowModal($"Unregistering a ship will convert it back into a deed item. Any structures contained inside will be permanently lost. Are you sure you wish to unregister this ship?",
                () =>
                {
                    var shipId = _shipIds[SelectedShipIndex];
                    var playerId = GetObjectUUID(Player);

                    // The ship may have been sold, transferred or flown away since the window loaded it.
                    var dbShip = GetShipDockedHere(shipId);
                    if (dbShip == null)
                        return;

                    var dbProperty = DB.Get<WorldProperty>(dbShip.PropertyId);
                    if (dbProperty.OwnerPlayerId != playerId)
                    {
                        FloatingTextStringOnCreature("You no longer own this ship.", Player, false);
                        LoadShip();
                        return;
                    }

                    // A buyer could otherwise buy the ship between a restart and the owner's next login, which finishes
                    // the unregistration: the owner would keep the deed and the buyer the ship.
                    if (ShipTransfer.IsListedForSale(shipId))
                    {
                        FloatingTextStringOnCreature("Please cancel the sale of this ship before unregistering it.", Player, false);
                        return;
                    }

                    if (dbShip.Status.HighPowerModules.Count > 0 ||
                        dbShip.Status.MidPowerModules.Count > 0 ||
                        dbShip.Status.LowPowerModules.Count > 0 ||
                        dbShip.Status.ConfigurationModules.Count > 0)
                    {
                        FloatingTextStringOnCreature($"Please uninstall all modules before unregistering your ship.", Player, false);
                        return;
                    }

                    if (dbShip.Cargo.Count > 0)
                    {
                        FloatingTextStringOnCreature("Please sell the cargo in the cargo bay before unregistering your ship.", Player, false);
                        return;
                    }

                    if (dbShip.SealedFreight.Count > 0)
                    {
                        FloatingTextStringOnCreature("Please deliver or abandon the sealed freight aboard before unregistering your ship.", Player, false);
                        return;
                    }

                    if (dbShip.Status.Hull < dbShip.Status.MaxHull ||
                        dbShip.Status.Shield < dbShip.Status.MaxShield)
                    {
                        FloatingTextStringOnCreature("Please repair your ship fully before unregistering it.", Player, false);
                        return;
                    }

                    var deed = ObjectPlugin.Deserialize(dbShip.SerializedItem);
                    if (!Item.TryAcquireItem(Player, deed))
                    {
                        FloatingTextStringOnCreature(Item.InventoryFullMessage, Player, false);
                        return;
                    }

                    // The deed is marked and saved with the character before the ship goes: a login after a restart in
                    // between finishes removing a ship whose marked deed the character holds (Space.SettleShipItemMoves).
                    if (!Space.MarkDeedUnregistered(Player, deed, shipId))
                    {
                        FloatingTextStringOnCreature(ColorToken.Red("Your character could not be saved, so the ship was not unregistered."), Player, false);
                        return;
                    }

                    Space.RemoveUnregisteredShip(shipId);
                    Space.ClearDeedUnregistered(deed);

                    _myShips.RemoveAll(ship => ship.Id == shipId);
                    _shipIds.RemoveAt(SelectedShipIndex);
                    ShipNames.RemoveAt(SelectedShipIndex);
                    ShipToggles.RemoveAt(SelectedShipIndex);
                    SelectedShipIndex = -1;
                    ToggleRegisterButtons();
                    ShipCountRegistered = $"Ships: {_shipIds.Count} / {Space.MaxRegisteredShips}";
                    LoadShip();

                    FloatingTextStringOnCreature("Ship unregistered!", Player, false);
                });
        };

        /// <summary>
        /// Direct transfer (plan section 7): the owner picks another player at the starport where the ship is docked.
        /// The recipient reads the ship's summary and accepts; the giver pays the transfer fee then.
        /// </summary>
        public Action OnClickTransferShip() => () =>
        {
            if (SelectedShipIndex <= -1)
                return;

            var shipId = _shipIds[SelectedShipIndex];
            Targeting.EnterTargetingMode(Player, ObjectType.Creature, "Please click on the player who will receive this ship.",
                target =>
                {
                    var dbShip = DB.Get<PlayerShip>(shipId);
                    if (dbShip == null || dbShip.OwnerPlayerId != GetObjectUUID(Player))
                    {
                        FloatingTextStringOnCreature("You no longer own this ship.", Player, false);
                        return;
                    }

                    ShipTransfer.Offer(Player, dbShip, target);
                });
        };

        /// <summary>
        /// Market sale (plan section 7): lists the ship at the asking price typed in the price box, or cancels its
        /// listing. The ship stays where it is docked and is locked while listed.
        /// </summary>
        public Action OnClickSellShip() => () =>
        {
            if (SelectedShipIndex <= -1)
                return;

            var shipId = _shipIds[SelectedShipIndex];
            var dbShip = DB.Get<PlayerShip>(shipId);
            if (dbShip == null || dbShip.OwnerPlayerId != GetObjectUUID(Player))
                return;

            if (ShipTransfer.IsListedForSale(shipId))
            {
                ShowModal("Cancel this ship's market listing?", () =>
                {
                    // The ship may have sold (and been listed again by its new owner) while the prompt was open.
                    if (DB.Get<PlayerShip>(shipId)?.OwnerPlayerId != GetObjectUUID(Player))
                    {
                        FloatingTextStringOnCreature("You no longer own this ship.", Player, false);
                        return;
                    }

                    ShipTransfer.RemoveListings(shipId);
                    FloatingTextStringOnCreature("Listing cancelled.", Player, false);
                    LoadShip();
                });
                return;
            }

            if (!ShipTransferRules.TryParsePrice(SalePrice, out var price))
            {
                FloatingTextStringOnCreature("Enter an asking price above zero in the price box first.", Player, false);
                return;
            }

            var taxRate = PlayerMarket.GetMarketRegion(MarketRegionType.Global).TaxRate * 100;
            ShowModal($"List this ship on the market for {price} credits? The market keeps {taxRate:0.#}% when it sells. " +
                      "While it is listed, the ship cannot fly, be furnished or be transferred.", () =>
            {
                dbShip = DB.Get<PlayerShip>(shipId);
                if (dbShip == null || !ShipTransfer.List(Player, dbShip, price))
                    return;

                FloatingTextStringOnCreature(ColorToken.Green("Ship listed for sale!"), Player, false);
                LoadShip();
            });
        };

        public Action OnClickSaveShipName() => () =>
        {
            if (string.IsNullOrWhiteSpace(ShipName))
            {
                FloatingTextStringOnCreature("A ship name is required.", Player, false);
                return;
            }

            // The window may predate a transfer, a sale or a permission change: rename only with the permission now.
            var dbShip = GetSelectedShip();
            if (dbShip == null)
            {
                LoadShip();
                return;
            }

            var permission = GetShipPermission(dbShip.PropertyId);
            if (permission == null || !permission.Permissions.GetValueOrDefault(PropertyPermissionType.RenameProperty))
            {
                FloatingTextStringOnCreature("You no longer have permission to rename this ship.", Player, false);
                LoadShip();
                return;
            }

            // A listing shows buyers the ship's name; it is locked like the rest of the ship while listed.
            if (ShipTransfer.IsListedForSale(dbShip.Id))
            {
                FloatingTextStringOnCreature("Please cancel the sale of this ship before renaming it.", Player, false);
                return;
            }

            var dbProperty = DB.Get<WorldProperty>(dbShip.PropertyId);
            dbProperty.CustomName = ShipName;
            DB.Set(dbProperty);

            if (Property.TryGetLoadedInstance(dbShip.PropertyId, out var instance))
                SetName(instance.Area, "{PC} " + ShipName);

            ShipNames[SelectedShipIndex] = ShipName;
        };

        /// <param name="hotbarSlot">The slot (1-30) the module goes into, or 0 for a configuration slot. The owner
        /// fits a crew-station slot without rank checks: its crew is checked when they switch it on.</param>
        private bool ValidateModuleEquip(PlayerShip dbShip, uint item, int hotbarSlot = 0)
        {
            var itemTag = GetTag(item);

            // Not a valid module type.
            if (!Space.IsRegisteredShipModule(itemTag))
            {
                SendMessageToPC(Player, "Only starship modules may be installed.");
                return false;
            }

            if (GetItemPossessor(item) != Player)
            {
                SendMessageToPC(Player, "Item must be in your inventory.");
                return false;
            }

            var moduleDetails = Space.GetShipModuleDetailByItemTag(itemTag);
            var shipDetails = Space.GetShipDetailByItemTag(dbShip.Status.ItemTag);

            // A revamp hull takes only revamp modules, a legacy hull only legacy modules, and capital modules need a capital hull.
            var fitError = ShipFitRules.GetFitError(shipDetails, moduleDetails);
            if (!string.IsNullOrEmpty(fitError))
            {
                SendMessageToPC(Player, fitError);
                return false;
            }

            // No high power nodes available.
            if (moduleDetails.PowerType == ShipModulePowerType.High &&
                dbShip.Status.HighPowerModules.Count >= shipDetails.HighPowerNodes)
            {
                SendMessageToPC(Player, "No high power nodes are available.");
                return false;
            }

            // No mid power nodes available.
            if (moduleDetails.PowerType == ShipModulePowerType.Mid &&
                dbShip.Status.MidPowerModules.Count >= shipDetails.MidPowerNodes)
            {
                SendMessageToPC(Player, "No mid power nodes are available.");
                return false;
            }

            // No low power nodes available.
            if (moduleDetails.PowerType == ShipModulePowerType.Low &&
                dbShip.Status.LowPowerModules.Count >= shipDetails.LowPowerNodes)
            {
                SendMessageToPC(Player, "No low power nodes are available.");
                return false;
            }

            // A crew-station module is checked against its crew, not the owner (plan section 10).
            if (hotbarSlot > 0 && Space.IsStationSlot(dbShip.Status, hotbarSlot))
            {
                // A Cargo Expander or Smuggling Compartment works from a Helm slot only (ShipCargoRules).
                if (ShipCargoRules.IsHelmOnlyModule(itemTag))
                {
                    SendMessageToPC(Player, "Cargo Expanders and Smuggling Compartments fit Helm slots only.");
                    return false;
                }

                return true;
            }

            // Doesn't meet skill requirements.
            var skillError = Item.GetSkillRequirementsError(Player, Item.GetRequiredSkills(item));
            if (!string.IsNullOrEmpty(skillError))
            {
                SendMessageToPC(Player, skillError);
                return false;
            }

            return true;
        }

        private void ProcessHighPower(int slot) => ProcessPower(ShipModulePowerType.High, slot);

        private void ProcessMidPower(int slot) => ProcessPower(ShipModulePowerType.Mid, slot);

        private void ProcessLowPower(int slot) => ProcessPower(ShipModulePowerType.Low, slot);

        private static Dictionary<int, ShipStatus.ShipStatusModule> GetPowerModules(ShipStatus status, ShipModulePowerType row)
        {
            return row switch
            {
                ShipModulePowerType.High => status.HighPowerModules,
                ShipModulePowerType.Mid => status.MidPowerModules,
                _ => status.LowPowerModules
            };
        }

        private static string GetPowerRowName(ShipModulePowerType row)
        {
            return row switch
            {
                ShipModulePowerType.High => "high",
                ShipModulePowerType.Mid => "mid",
                _ => "low"
            };
        }

        private void ProcessPower(ShipModulePowerType row, int slot)
        {
            var rowName = GetPowerRowName(row);
            var dbShip = GetSelectedShip();
            if (dbShip == null)
            {
                LoadShip();
                return;
            }

            var shipId = dbShip.Id;
            var modules = GetPowerModules(dbShip.Status, row);
            var module = modules.ContainsKey(slot)
                ? modules[slot]
                : null;

            // No module is equipped in this slot.
            // Put player into targeting mode to select a module.
            if (module == null)
            {
                Targeting.EnterTargetingMode(Player, ObjectType.Item, $"Please click on a ship {rowName}-powered module within your inventory.",
                    item =>
                {
                    dbShip = GetShipToRefit(shipId);
                    if (dbShip == null)
                        return;

                    modules = GetPowerModules(dbShip.Status, row);
                    if (modules.ContainsKey(slot))
                    {
                        SendMessageToPC(Player, "That slot already holds a module.");
                        LoadShip();
                        return;
                    }

                    var itemTag = GetTag(item);
                    if (!Space.IsRegisteredShipModule(itemTag))
                    {
                        SendMessageToPC(Player, $"Only {rowName}-powered ship modules may be installed to this slot.");
                        return;
                    }

                    var moduleDetails = Space.GetShipModuleDetailByItemTag(itemTag);

                    if (!ValidateModuleEquip(dbShip, item, ShipStatCalculator.GetHotbarSlot(row, slot)))
                        return;

                    if (moduleDetails.PowerType != row)
                    {
                        SendMessageToPC(Player, $"Only {rowName}-powered ship modules may be installed to this slot.");
                        return;
                    }

                    var moduleBonus = Space.GetModuleBonus(item);
                    modules[slot] = new ShipStatus.ShipStatusModule
                    {
                        ItemInstanceId = GetObjectUUID(item),
                        SerializedItem = ObjectPlugin.Serialize(item),
                        ItemTag = itemTag,
                        RecastTime = DateTime.MinValue,
                        ModuleBonus = moduleBonus,
                        Traits = ShipComponents.GetTraitsOrNull(item),
                        RequiredSkills = Item.GetRequiredSkills(item)
                    };

                    moduleDetails.ModuleEquippedAction?.Invoke(dbShip.Status, moduleBonus);
                    Space.RecalculateShipStats(dbShip.Status, Player);

                    // The module is marked and saved with the character before the ship saves it (Space.SettleShipItemMoves).
                    if (!Space.MarkModuleFitting(Player, item, shipId))
                    {
                        FloatingTextStringOnCreature(ColorToken.Red("Your character could not be saved, so the module was not installed."), Player, false);
                        return;
                    }

                    Space.AcknowledgeFitting(dbShip, Player, GetObjectUUID(item));
                    DB.Set(dbShip);
                    Space.SaveModuleReceipt(Player, dbShip, GetObjectUUID(item));
                    Space.RetireModuleRemoval(item);
                    Space.GrantModuleFittedAchievement(Player, moduleDetails);

                    DestroyObject(item);
                    LoadShip();

                    var stationNotice = ShipStationSlotRules.GetInstallNotice(dbShip.Status.Size, dbShip.Status.SlotTags,
                        ShipStatCalculator.GetHotbarSlot(row, slot));
                    if (!string.IsNullOrEmpty(stationNotice))
                        SendMessageToPC(Player, ColorToken.Yellow(stationNotice));
                });
            }
            // A module exists. Prompt user whether they'd like to uninstall it.
            else
            {
                var moduleDetail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                ShowModal($"{moduleDetail.Name} is equipped to {rowName} slot #{slot}. Would you like to uninstall it?", () =>
                {
                    // The ship and the slot are read again: the module may already be out, or the ship changed since.
                    var current = GetShipToRefit(shipId);
                    if (current == null)
                        return;

                    var currentModules = GetPowerModules(current.Status, row);
                    if (!currentModules.TryGetValue(slot, out var fitted) || fitted.SerializedItem != module.SerializedItem)
                    {
                        SendMessageToPC(Player, "That module is no longer in this slot.");
                        LoadShip();
                        return;
                    }

                    // A Cargo Expander stays while the cargo bay would overflow without it.
                    var hullCargo = Space.FindShipDetail(current.Status.ItemTag)?.Hull?.Cargo ?? 0;
                    if (!ShipCargoRules.CanRemoveModule(hullCargo, ShipCargoRules.GetHelmModules(current.Status).ToList(),
                            (fitted.ItemTag, ShipTraitRules.ModuleBonus(fitted)), Trade.GetUsedVolume(current),
                            ShipCargoRules.GetDeedCargoPercent(current.Status)))
                    {
                        SendMessageToPC(Player, "Unload the cargo bay first: its cargo would not fit without this Cargo Expander.");
                        return;
                    }

                    // The removal is keyed by the module's instance id, saved before the module is handed over.
                    Space.EnsureModuleInstanceId(current, fitted);
                    var item = ObjectPlugin.Deserialize(fitted.SerializedItem);
                    var moduleBonus = Space.GetModuleBonus(item);
                    if (!Item.TryAcquireItem(Player, item))
                    {
                        SendMessageToPC(Player, Item.InventoryFullMessage);
                        return;
                    }

                    // The removal record is saved before the ship drops the module, and the character after (Space.SettleShipItemMoves).
                    Space.BeginModuleRemoval(Player, item, shipId, fitted);
                    moduleDetail.ModuleUnequippedAction?.Invoke(current.Status, moduleBonus);
                    currentModules.Remove(slot);
                    Space.RecalculateShipStats(current.Status, Player);
                    DB.Set(current);
                    Space.FinishModuleRemoval(Player, item, fitted.ItemInstanceId);
                    LoadShip();
                });
            }
        }

        private void ProcessConfiguration(int slot)
        {
            var dbShip = GetSelectedShip();
            if (dbShip == null)
            {
                LoadShip();
                return;
            }

            var shipId = dbShip.Id;
            var module = dbShip.Status.ConfigurationModules.ContainsKey(slot)
                ? dbShip.Status.ConfigurationModules[slot]
                : null;

            // No module is equipped in this slot.
            // Put player into targeting mode to select a module.
            if (module == null)
            {
                Targeting.EnterTargetingMode(Player, ObjectType.Item, "Please click on a ship configuration module within your inventory",
                    item =>
                    {
                        dbShip = GetShipToRefit(shipId);
                        if (dbShip == null)
                            return;

                        if (dbShip.Status.ConfigurationModules.ContainsKey(slot))
                        {
                            SendMessageToPC(Player, "That slot already holds a module.");
                            LoadShip();
                            return;
                        }

                        var itemTag = GetTag(item);
                        if (!Space.IsRegisteredShipModule(itemTag))
                        {
                            SendMessageToPC(Player, "Only ship configuration modules may be installed to this slot.");
                            return;
                        }

                        var moduleDetails = Space.GetShipModuleDetailByItemTag(itemTag);
                        var moduleBonus = Space.GetModuleBonus(item);

                        if (!ValidateModuleEquip(dbShip, item))
                            return;

                        if (moduleDetails.PowerType != ShipModulePowerType.Config)
                        {
                            SendMessageToPC(Player, "Only ship configuration modules may be installed to this slot.");
                            return;
                        }

                        dbShip.Status.ConfigurationModules[slot] = new ShipStatus.ShipStatusModule
                        {
                            ItemInstanceId = GetObjectUUID(item),
                            SerializedItem = ObjectPlugin.Serialize(item),
                            ItemTag = itemTag,
                            RecastTime = DateTime.MinValue,
                            ModuleBonus = moduleBonus,
                            RequiredSkills = Item.GetRequiredSkills(item)
                        };

                        moduleDetails.ModuleEquippedAction?.Invoke(dbShip.Status, moduleBonus);

                        // The module is marked and saved with the character before the ship saves it (Space.SettleShipItemMoves).
                        if (!Space.MarkModuleFitting(Player, item, shipId))
                        {
                            FloatingTextStringOnCreature(ColorToken.Red("Your character could not be saved, so the module was not installed."), Player, false);
                            return;
                        }

                        Space.AcknowledgeFitting(dbShip, Player, GetObjectUUID(item));
                        DB.Set(dbShip);
                        Space.SaveModuleReceipt(Player, dbShip, GetObjectUUID(item));
                        Space.RetireModuleRemoval(item);

                        DestroyObject(item);
                        LoadShip();
                    });
            }
            // A module exists. Prompt user whether they'd like to uninstall it.
            else
            {
                var moduleDetail = Space.GetShipModuleDetailByItemTag(module.ItemTag);
                ShowModal($"{moduleDetail.Name} is equipped to ship configuration slot #{slot}. Would you like to uninstall it?", () =>
                {
                    // The ship and the slot are read again: the module may already be out, or the ship changed since.
                    var current = GetShipToRefit(shipId);
                    if (current == null)
                        return;

                    if (!current.Status.ConfigurationModules.TryGetValue(slot, out var fitted) || fitted.SerializedItem != module.SerializedItem)
                    {
                        SendMessageToPC(Player, "That module is no longer in this slot.");
                        LoadShip();
                        return;
                    }

                    // The removal is keyed by the module's instance id, saved before the module is handed over.
                    Space.EnsureModuleInstanceId(current, fitted);
                    var item = ObjectPlugin.Deserialize(fitted.SerializedItem);
                    var moduleBonus = Space.GetModuleBonus(item);
                    if (!Item.TryAcquireItem(Player, item))
                    {
                        SendMessageToPC(Player, Item.InventoryFullMessage);
                        return;
                    }

                    // The removal record is saved before the ship drops the module, and the character after (Space.SettleShipItemMoves).
                    Space.BeginModuleRemoval(Player, item, shipId, fitted);
                    moduleDetail.ModuleUnequippedAction?.Invoke(current.Status, moduleBonus);
                    current.Status.ConfigurationModules.Remove(slot);
                    DB.Set(current);
                    Space.FinishModuleRemoval(Player, item, fitted.ItemInstanceId);
                    LoadShip();
                });
            }

        }

        public Action OnClickHighPower1() => () =>
        {
            ProcessHighPower(1);
        };
        public Action OnClickHighPower2() => () =>
        {
            ProcessHighPower(2);
        };
        public Action OnClickHighPower3() => () =>
        {
            ProcessHighPower(3);
        };
        public Action OnClickHighPower4() => () =>
        {
            ProcessHighPower(4);
        };
        public Action OnClickHighPower5() => () =>
        {
            ProcessHighPower(5);
        };
        public Action OnClickHighPower6() => () =>
        {
            ProcessHighPower(6);
        };
        public Action OnClickHighPower7() => () =>
        {
            ProcessHighPower(7);
        };
        public Action OnClickHighPower8() => () =>
        {
            ProcessHighPower(8);
        };


        public Action OnClickMidPower1() => () =>
        {
            ProcessMidPower(1);
        };

        public Action OnClickMidPower2() => () =>
        {
            ProcessMidPower(2);
        };

        public Action OnClickMidPower3() => () =>
        {
            ProcessMidPower(3);
        };

        public Action OnClickMidPower4() => () =>
        {
            ProcessMidPower(4);
        };

        public Action OnClickMidPower5() => () =>
        {
            ProcessMidPower(5);
        };

        public Action OnClickMidPower6() => () =>
        {
            ProcessMidPower(6);
        };

        public Action OnClickMidPower7() => () =>
        {
            ProcessMidPower(7);
        };

        public Action OnClickMidPower8() => () =>
        {
            ProcessMidPower(8);
        };

        public Action OnClickLowPower1() => () =>
        {
            ProcessLowPower(1);
        };
        public Action OnClickLowPower2() => () =>
        {
            ProcessLowPower(2);
        };
        public Action OnClickLowPower3() => () =>
        {
            ProcessLowPower(3);
        };
        public Action OnClickLowPower4() => () =>
        {
            ProcessLowPower(4);
        };
        public Action OnClickLowPower5() => () =>
        {
            ProcessLowPower(5);
        };
        public Action OnClickLowPower6() => () =>
        {
            ProcessLowPower(6);
        };
        public Action OnClickLowPower7() => () =>
        {
            ProcessLowPower(7);
        };
        public Action OnClickLowPower8() => () =>
        {
            ProcessLowPower(8);
        };

        public Action OnClickConfiguration1() => () =>
        {
            ProcessConfiguration(1);
        };

        public Action OnClickConfiguration2() => () =>
        {
            ProcessConfiguration(2);
        };

        public Action OnClickConfiguration3() => () =>
        {
            ProcessConfiguration(3);
        };

        public Action OnClickConfiguration4() => () =>
        {
            ProcessConfiguration(4);
        };

        public Action OnClickConfiguration5() => () =>
        {
            ProcessConfiguration(5);
        };

        public Action OnClickConfiguration6() => () =>
        {
            ProcessConfiguration(6);
        };

        public Action OnClickConfiguration7() => () =>
        {
            ProcessConfiguration(7);
        };

        public Action OnClickConfiguration8() => () =>
        {
            ProcessConfiguration(8);
        };

        public Action OnClickBoardShip() => () =>
        {
            if (GetLocalBool(TetherObject, BoardingOutOfCombatVariable) &&
                (GetIsInCombat(Player) || Enmity.HasEnmity(Player)))
            {
                SendMessageToPC(Player, "You are in combat.");
                return;
            }

            // The ship may have launched since it was selected: it is boarded only where it is docked.
            var shipId = _shipIds[SelectedShipIndex];
            var dbShip = GetShipDockedHere(shipId);
            if (dbShip == null)
                return;

            // Access can be revoked after the ship was selected.
            if (!CanBoardShip(dbShip.PropertyId))
            {
                FloatingTextStringOnCreature("You do not have permission to access that property.", Player, false);
                LoadShip();
                return;
            }

            var shipDetail = Space.GetShipDetailByItemTag(dbShip.Status.ItemTag);
            if (!Property.TryResolveEnterableInstance(Player, dbShip.PropertyId, out var instance))
                return;

            var entrance = Property.GetEntrancePosition(shipDetail.Layout);
            var location = Location(instance.Area, Vector3(entrance.X, entrance.Y, entrance.Z), entrance.W);

            AssignCommand(Player, () =>
            {
                ActionJumpToLocation(location);
            });

            Gui.TogglePlayerWindow(Player, GuiWindowType.ShipManagement);
        };

        public Action OnClickRemoveAccess() => () =>
        {
            if (SelectedShipIndex <= -1)
                return;

            var playerId = GetObjectUUID(Player);
            var shipId = _shipIds[SelectedShipIndex];
            var dbShip = DB.Get<PlayerShip>(shipId);
            if (dbShip == null || dbShip.OwnerPlayerId == playerId)
                return;

            var dbProperty = DB.Get<WorldProperty>(dbShip.PropertyId);
            ShowModal($"Remove your access to {dbProperty.CustomName}? It will no longer appear under Other Ships, and you would need to be granted permissions again to use it.",
                () =>
                {
                    PlayerShipAccess.RemoveSharedAccess(playerId, DB.Get<PlayerShip>(shipId));
                    _sharedPropertyIds.Remove(dbShip.PropertyId);
                    LoadPage();

                    FloatingTextStringOnCreature("Ship access removed.", Player, false);
                });
        };

        public Action OnClickPermissions() => () =>
        {
            var dbShip = GetSelectedShip();
            if (dbShip == null)
            {
                LoadShip();
                return;
            }

            var payload = new PropertyPermissionPayload(PropertyType.Starship, dbShip.PropertyId, string.Empty, false);
            Gui.TogglePlayerWindow(Player, GuiWindowType.PermissionManagement, payload, TetherObject);
        };

        private void LoadShips(IEnumerable<(string ShipId, string Name)> ships)
        {
            _shipIds.Clear();
            var shipNames = new GuiBindingList<string>();
            var shipToggles = new GuiBindingList<bool>();

            foreach (var (shipId, name) in ships)
            {
                _shipIds.Add(shipId);
                shipToggles.Add(false);
                shipNames.Add(name);
            }

            SelectedShipIndex = -1;
            ShipNames = shipNames;
            ShipToggles = shipToggles;
        }

        public Action OnClickMyShips() => () =>
        {
            IsMyShipsToggled = true;
            IsOtherShipsToggled = false;
            _myShips = GetMyShips();
            SetPageIndexWithoutLoad(0);
            LoadPage();
        };

        public Action OnClickOtherShips() => () =>
        {
            IsMyShipsToggled = false;
            IsOtherShipsToggled = true;
            _sharedPropertyIds = PlayerShipAccess.GetSharedPropertyIds(GetObjectUUID(Player));
            SetPageIndexWithoutLoad(0);
            LoadPage();
        };

        public Action OnPreviousPage() => () =>
        {
            ChangePage(SelectedPageIndex - 1);
        };

        public Action OnNextPage() => () =>
        {
            ChangePage(SelectedPageIndex + 1);
        };

        private void ChangePage(int pageIndex)
        {
            pageIndex = Math.Clamp(pageIndex, 0, Math.Max(0, PageNumbers.Count - 1));
            if (pageIndex == SelectedPageIndex)
                return;

            SetPageIndexWithoutLoad(pageIndex);
            LoadPage();
        }

        public Action OnClickRepair() => () =>
        {
            var dbShip = GetSelectedShip();
            if (dbShip == null)
            {
                LoadShip();
                return;
            }

            var shipId = dbShip.Id;
            var price = CalculateRepairBill(dbShip);

            ShowModal($"Repairs will cost you {price} credits. Will you pay for repairs?", () =>
            {
                // The ship must still be docked here; CompleteRepair re-reads it and re-checks the bill on the queue.
                if (GetShipDockedHere(shipId) == null)
                    return;

                var player = Player;
                AssignCommand(player, () => CompleteRepair(player, shipId, price));
            });
        };

        /// <summary>
        /// Runs on the player's queue (TakeGoldFromCreature does nothing from a NUI handler): checks the bill again on the
        /// ship as saved now, takes it with a mark naming the ship, then saves the repair with the payment's id. A restart
        /// before that save returns the credits at the next login (<see cref="CreditPayments"/>).
        /// </summary>
        private void CompleteRepair(uint player, string shipId, int price)
        {
            var dbShip = GetShipDockedHere(shipId);
            if (dbShip == null)
                return;

            if (CalculateRepairBill(dbShip) != price)
            {
                FloatingTextStringOnCreature(ColorToken.Red("The repair bill has changed. Please try again."), player, false);
                return;
            }

            if (GetGold(player) < price)
            {
                FloatingTextStringOnCreature(ColorToken.Red("Not enough credits!"), player, false);
                return;
            }

            var mark = CreditPayments.NewMark(CreditPaymentKind.ShipRepair, dbShip.Id, price);
            if (!CreditPayments.TryTakeSaved(player, mark))
            {
                FloatingTextStringOnCreature(ColorToken.Red("Your character could not be saved, so nothing was paid."), player, false);
                return;
            }

            // The bill priced the ship as this player would fly it (GetVitalsForPlayer); the repair fills to the same maximums.
            Space.RecalculateShipStats(dbShip.Status, player);
            dbShip.Status.Shield = dbShip.Status.MaxShield;
            dbShip.Status.Hull = dbShip.Status.MaxHull;
            CreditPayments.RecordOn(dbShip, player, mark);
            DB.Set(dbShip);
            CreditPayments.Retire(player);

            FloatingTextStringOnCreature(ColorToken.Green("Ship repaired!"), player, false);
            if (Gui.IsWindowOpen(player, GuiWindowType.ShipManagement))
                LoadShip();
        }
    }
}
