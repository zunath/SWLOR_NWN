using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.FactionService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.IndustryService;
using SWLOR.Game.Server.Service.TradeService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class TradeExchangeViewModel : GuiViewModelBase<TradeExchangeViewModel, TradeExchangePayload>
    {
        public const string TabContentElement = "tradeexchange_content";
        public const string MarketTabPartial = "TRADEEXCHANGE_MARKET";
        public const string FreightTabPartial = "TRADEEXCHANGE_FREIGHT";

        /// <summary>The cargo line, and the reason a freight button is disabled, while no ship of the player's is docked here.</summary>
        public const string NoShipText = "No ship of yours is docked here to trade.";

        private const int MarketTabId = 0;
        private const int FreightTabId = 1;
        private const int DefaultUnits = 10;

        private static readonly GuiTabGroup<TradeExchangeViewModel, TradeExchangePayload> Tabs =
            new GuiTabGroup<TradeExchangeViewModel, TradeExchangePayload>()
                .AddTab(MarketTabId, MarketTabPartial)
                .AddTab(FreightTabId, FreightTabPartial);

        private static readonly GuiToggleGroupSync TabToggles = new(MarketTabId, FreightTabId);

        private TradeExchangeType _exchange;
        private string _dockId = string.Empty;
        private TradeDock _dock = TradeDock.Npc(string.Empty, TradeExchangeType.Invalid);
        private List<string> _shipIds = new();
        private List<CommodityType> _rows = new();
        private List<string> _offerIds = new();
        private List<string> _contractIds = new();
        private bool _loading;

        public int SelectedTabId { get => Get<int>(); set => Set(value); }

        public int TabToggleValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                TabToggles.HandleClientChange(value, SelectTab);
            }
        }

        public string ExchangeName { get => Get<string>(); set => Set(value); }
        public string StandingText { get => Get<string>(); set => Set(value); }
        public bool StandingVisible { get => Get<bool>(); set => Set(value); }
        public string TariffText { get => Get<string>(); set => Set(value); }
        public bool TariffVisible { get => Get<bool>(); set => Set(value); }
        public string PortText { get => Get<string>(); set => Set(value); }
        public bool PortVisible { get => Get<bool>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> ShipOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SelectedShipIndex
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    Refresh();
            }
        }

        public bool HasShip { get => Get<bool>(); set => Set(value); }
        public string CargoText { get => Get<string>(); set => Set(value); }
        public GuiColor CargoColor { get => Get<GuiColor>(); set => Set(value); }
        public string CreditsText { get => Get<string>(); set => Set(value); }
        public string UnitsText { get => Get<string>(); set => Set(value); }
        public string OtherCargoText { get => Get<string>(); set => Set(value); }
        public bool OtherCargoVisible { get => Get<bool>(); set => Set(value); }

        public GuiBindingList<string> RowNames { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowTooltips { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowRoles { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowBuyPrices { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowSellPrices { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> RowAboard { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> RowCanBuy { get => Get<GuiBindingList<bool>>(); set => Set(value); }
        public GuiBindingList<bool> RowCanSell { get => Get<GuiBindingList<bool>>(); set => Set(value); }

        public string OffersTitle { get => Get<string>(); set => Set(value); }
        public GuiBindingList<string> OfferRoutes { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> OfferTooltips { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> OfferVolumes { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> OfferFees { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> OfferDeposits { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> OfferMinutes { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> OfferCanAccept { get => Get<GuiBindingList<bool>>(); set => Set(value); }
        public GuiBindingList<string> OfferAcceptRefusals { get => Get<GuiBindingList<string>>(); set => Set(value); }

        public string ContractsTitle { get => Get<string>(); set => Set(value); }
        public GuiBindingList<string> ContractRoutes { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> ContractTooltips { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> ContractDue { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<GuiColor> ContractDueColors { get => Get<GuiBindingList<GuiColor>>(); set => Set(value); }
        public GuiBindingList<bool> ContractCanDeliver { get => Get<GuiBindingList<bool>>(); set => Set(value); }
        public GuiBindingList<string> ContractDeliverRefusals { get => Get<GuiBindingList<string>>(); set => Set(value); }

        protected override void Initialize(TradeExchangePayload initialPayload)
        {
            _loading = true;
            _exchange = initialPayload.Exchange;
            _dockId = initialPayload.DockId ?? string.Empty;
            _dock = Trade.GetDock(_dockId, _exchange);

            var exchange = TradeLookup.GetExchange(_exchange);
            ExchangeName = exchange == null
                ? "Trade Exchange"
                : _dock.IsCity
                    ? $"{_dock.CityName} Trade Exchange ({exchange.Name} market)"
                    : $"{exchange.Name} Trade Exchange";
            _rows = BuildRows();

            StandingText = string.Empty;
            StandingVisible = false;
            TariffText = string.Empty;
            TariffVisible = false;
            PortText = string.Empty;
            PortVisible = false;
            // Sync quietly: a raw set runs SelectTab before UnitsText exists, and its restore then sends a null.
            TabToggles.SyncTo(MarketTabId, value => TabToggleValue = value);
            SelectedTabId = MarketTabId;
            ShipOptions = new GuiBindingList<GuiComboEntry>();
            SelectedShipIndex = 0;
            HasShip = false;
            CargoText = string.Empty;
            CargoColor = GuiColor.White;
            CreditsText = string.Empty;
            UnitsText = DefaultUnits.ToString();
            OtherCargoText = string.Empty;
            OtherCargoVisible = false;
            RowNames = new GuiBindingList<string>();
            RowTooltips = new GuiBindingList<string>();
            RowRoles = new GuiBindingList<string>();
            RowBuyPrices = new GuiBindingList<string>();
            RowSellPrices = new GuiBindingList<string>();
            RowAboard = new GuiBindingList<string>();
            RowCanBuy = new GuiBindingList<bool>();
            RowCanSell = new GuiBindingList<bool>();
            OffersTitle = string.Empty;
            OfferRoutes = new GuiBindingList<string>();
            OfferTooltips = new GuiBindingList<string>();
            OfferVolumes = new GuiBindingList<string>();
            OfferFees = new GuiBindingList<string>();
            OfferDeposits = new GuiBindingList<string>();
            OfferMinutes = new GuiBindingList<string>();
            OfferCanAccept = new GuiBindingList<bool>();
            OfferAcceptRefusals = new GuiBindingList<string>();
            ContractsTitle = string.Empty;
            ContractRoutes = new GuiBindingList<string>();
            ContractTooltips = new GuiBindingList<string>();
            ContractDue = new GuiBindingList<string>();
            ContractDueColors = new GuiBindingList<GuiColor>();
            ContractCanDeliver = new GuiBindingList<bool>();
            ContractDeliverRefusals = new GuiBindingList<string>();

            WatchOnClient(model => model.TabToggleValue);
            WatchOnClient(model => model.SelectedShipIndex);
            WatchOnClient(model => model.UnitsText);

            LoadShips();
            Refresh();
            _loading = false;

            SelectTab(MarketTabId);
        }

        /// <summary>
        /// The commodities the window lists: what the exchange trades, then the banned goods a city door buys only as contraband
        /// (sale only), which depend on the city's Shadowport Edict.
        /// </summary>
        private List<CommodityType> BuildRows()
        {
            var exchange = TradeLookup.GetExchange(_exchange);
            if (exchange == null)
                return new List<CommodityType>();

            return exchange.Markets
                .OrderBy(x => x.Role == CommodityRole.Producer ? 0 : x.Role == CommodityRole.Consumer ? 1 : 2)
                .ThenBy(x => TradeLookup.GetCommodity(x.Commodity)?.Name)
                .Select(x => x.Commodity)
                .Concat(ShadowportRules.GetContrabandCommodities(exchange, Trade.GetShadowportStance(_dock, _exchange)))
                .ToList();
        }

        private void SelectTab(int tabId)
        {
            SelectedTabId = tabId;
            TabToggles.SyncTo(tabId, value => TabToggleValue = value);
            var units = UnitsText;
            Tabs.Select(this, TabContentElement, tabId, () => UnitsText = units);
        }

        protected override void OnModalClosedRestore() => Tabs.Select(this, TabContentElement, SelectedTabId);

        private void LoadShips()
        {
            var ships = Trade.GetShipsDockedAt(Player, _dockId);
            _shipIds = ships.Select(x => x.Id).ToList();

            var options = new GuiBindingList<GuiComboEntry>();
            for (var index = 0; index < ships.Count; index++)
            {
                var name = DB.Get<WorldProperty>(ships[index].PropertyId)?.CustomName ?? "Ship";
                options.Add(new GuiComboEntry(name, index));
            }

            if (options.Count == 0)
                options.Add(new GuiComboEntry("No ship docked here", 0));

            ShipOptions = options;
            SelectedShipIndex = 0;
        }

        private PlayerShip GetSelectedShip()
        {
            if (SelectedShipIndex < 0 || SelectedShipIndex >= _shipIds.Count)
                return null;

            return DB.Get<PlayerShip>(_shipIds[SelectedShipIndex]);
        }

        private void Refresh()
        {
            // The city's Edicts and tariff can change while the window is open.
            _dock = Trade.GetDock(_dockId, _exchange);
            _rows = BuildRows();
            var ship = GetSelectedShip();
            var hasShip = ship != null && Trade.IsDockedAt(ship, _dockId);
            HasShip = _shipIds.Count > 0;
            RefreshStandingAndTariff();

            var cargo = hasShip ? ship.Cargo : new Dictionary<CommodityType, CargoLot>();
            var capacity = hasShip ? Trade.GetCargoCapacity(ship) : 0;
            // With no ship docked, the cargo line says so: a notice row of its own would hold empty space while hidden.
            CargoText = hasShip ? $"Cargo bay: {Trade.GetUsedVolume(ship)} / {capacity}" : NoShipText;
            CargoColor = hasShip ? GuiColor.White : GuiColor.Red;
            CreditsText = $"Credits: {GetGold(Player)}";

            RefreshMarket(hasShip, cargo, capacity);
            RefreshFreight(hasShip ? ship : null);
        }

        /// <summary>The standing line (what the player's standing with this exchange's faction earns) and the city tariff line.</summary>
        private void RefreshStandingAndTariff()
        {
            var faction = TradeLookup.GetExchange(_exchange)?.StandingFaction ?? FactionType.Invalid;
            if (faction == FactionType.Invalid)
            {
                StandingText = string.Empty;
                StandingVisible = false;
            }
            else
            {
                var tier = Trade.GetStandingTier(Player, faction);
                StandingText = $"Standing with {Service.Faction.GetFactionDetail(faction).Name}: {DescribeTier(tier)}";
                StandingVisible = true;
            }

            TariffText = _dock.IsCity ? TradeTariffRules.Describe(_dock.TariffPercent, _dock.CityName) : string.Empty;
            TariffVisible = _dock.IsCity;

            PortText = ShadowportRules.Describe(Trade.GetShadowportStance(_dock, _exchange));
            PortVisible = PortText.Length > 0;
        }

        private static string DescribeTier(TradeStandingTier tier)
        {
            if (tier == TradeStandingTier.Hostile)
                return "Hostile. Its customs patrols attack you on sight.";
            if (tier == TradeStandingTier.Neutral)
                return "Neutral.";

            return $"{TradeStandingRules.GetTierName(tier)}. Prices {TradeStandingRules.GetPriceBonus(tier) * 100:0.##}% better, " +
                   $"customs scans {TradeStandingRules.GetScanCutPercent(tier)}% less likely.";
        }

        private void RefreshMarket(bool hasShip, Dictionary<CommodityType, CargoLot> cargo, int capacity)
        {
            var exchange = TradeLookup.GetExchange(_exchange);
            var state = Trade.GetExchangeState(_exchange, DateTime.UtcNow);
            var social = GetAbilityScore(Player, AbilityType.Social);
            var standingBonus = Trade.GetPriceBonus(Player, _exchange);

            var names = new GuiBindingList<string>();
            var tooltips = new GuiBindingList<string>();
            var roles = new GuiBindingList<string>();
            var buyPrices = new GuiBindingList<string>();
            var sellPrices = new GuiBindingList<string>();
            var aboard = new GuiBindingList<string>();
            var canBuy = new GuiBindingList<bool>();
            var canSell = new GuiBindingList<bool>();

            foreach (var type in _rows)
            {
                var commodity = TradeLookup.GetCommodity(type);
                var sharedMarket = exchange?.FindMarket(type);
                var saleOnly = sharedMarket == null;
                var market = TradePricing.WithPriceMultiplier(
                    sharedMarket ?? Trade.GetContrabandSaleMarket(_dock, _exchange, type),
                    Space.GetIncursionPriceMultiplier(exchange?.Type ?? TradeExchangeType.Invalid));
                if (commodity == null || market == null)
                    continue;

                var pressure = Trade.GetPressure(state, type);
                var units = CargoHoldRules.GetUnits(cargo, type);
                names.Add(commodity.Name);
                tooltips.Add(saleOnly
                    ? $"{commodity.Description} Volume {commodity.Volume} per unit. This port buys it as contraband and never sells it. Selling risks a customs bust."
                    : commodity.IsHoldingGood
                        ? $"{commodity.Description} Volume {commodity.Volume} per unit. Only Planetary Holdings make it; exchanges buy it but never sell it."
                        : $"{commodity.Description} Volume {commodity.Volume} per unit.");
                roles.Add(saleOnly ? "Contraband, sale only" : GetRoleText(market.Role, commodity.Legality, exchange.IsBlackMarket));
                buyPrices.Add(saleOnly || commodity.IsHoldingGood
                    ? "-"
                    : TradeRules.GetQuotedBuyPrice(commodity, market, pressure, social, standingBonus, _dock.TariffPercent).ToString());
                sellPrices.Add(TradeRules.GetQuotedSellPrice(commodity, Trade.GetSaleMarket(_dock, _exchange, type, market), pressure, social, standingBonus, _dock.TariffPercent).ToString());
                aboard.Add(units.ToString());
                canBuy.Add(hasShip && capacity > 0 && !commodity.IsHoldingGood && !saleOnly);
                canSell.Add(hasShip && units > 0);
            }

            RowNames = names;
            RowTooltips = tooltips;
            RowRoles = roles;
            RowBuyPrices = buyPrices;
            RowSellPrices = sellPrices;
            RowAboard = aboard;
            RowCanBuy = canBuy;
            RowCanSell = canSell;

            var elsewhere = cargo
                .Where(x => x.Value.Units > 0 && !_rows.Contains(x.Key))
                .Select(x => $"{x.Value.Units} {TradeLookup.GetCommodity(x.Key)?.Name}")
                .ToList();
            OtherCargoVisible = elsewhere.Count > 0;
            OtherCargoText = elsewhere.Count > 0 ? $"Aboard and not traded here: {string.Join(", ", elsewhere)}." : string.Empty;
        }

        private void RefreshFreight(PlayerShip ship)
        {
            var now = DateTime.UtcNow;
            var contracts = Trade.GetFreightContracts(Player);
            var taken = DB.Get<Player>(GetObjectUUID(Player))?.FreightOffersTaken ?? new List<string>();
            var offers = FreightContractRules.GetOffers(_exchange, now);
            var freeVolume = ship == null ? 0 : Trade.GetFreeVolume(ship);
            var capacity = ship == null ? 0 : Trade.GetCargoCapacity(ship);
            var credits = GetGold(Player);
            var standing = Trade.GetFreightStanding(Player, _exchange);
            var factionName = TradeLookup.GetExchange(_exchange)?.StandingFaction is { } faction && faction != FactionType.Invalid
                ? Service.Faction.GetFactionDetail(faction).Name
                : "this exchange's faction";

            OffersTitle = $"Freight offered here (new offers at {FreightContractRules.GetNextOfferChange(now):HH:mm} UTC)";
            _offerIds = offers.Select(x => x.Id).ToList();
            var routes = new GuiBindingList<string>();
            var tooltips = new GuiBindingList<string>();
            var volumes = new GuiBindingList<string>();
            var fees = new GuiBindingList<string>();
            var deposits = new GuiBindingList<string>();
            var minutes = new GuiBindingList<string>();
            var canAccept = new GuiBindingList<bool>();
            var acceptRefusals = new GuiBindingList<string>();
            foreach (var offer in offers)
            {
                var refusal = FreightContractRules.CanAccept(offer, contracts, taken, capacity, freeVolume, credits, standing);
                var refusalText = refusal == FreightRefusal.StandingTooLow
                    ? $"Needs {TradeStandingRules.GetTierName(TradeStandingRules.GetTier(offer.MinimumStanding))} standing with {factionName} ({offer.MinimumStanding})."
                    : FreightContractRules.GetRefusalMessage(refusal);
                routes.Add($"{TradeLookup.GetExchange(offer.Destination)?.Name} ({offer.Hops} jumps)");
                tooltips.Add(refusal == FreightRefusal.None
                    ? "The load is sealed: it fills cargo volume, cannot be sold and is not scanned. Deliver late and the deposit is forfeit."
                    : refusalText);
                acceptRefusals.Add(ship == null ? NoShipText : refusalText);
                volumes.Add(offer.Volume.ToString());
                fees.Add(offer.Fee.ToString());
                deposits.Add(offer.Deposit.ToString());
                minutes.Add(offer.DeadlineMinutes.ToString());
                canAccept.Add(ship != null && refusal == FreightRefusal.None);
            }

            OfferRoutes = routes;
            OfferTooltips = tooltips;
            OfferVolumes = volumes;
            OfferFees = fees;
            OfferDeposits = deposits;
            OfferMinutes = minutes;
            OfferCanAccept = canAccept;
            OfferAcceptRefusals = acceptRefusals;

            ContractsTitle = $"Your freight contracts ({FreightContractRules.CountFreight(contracts)} of {TradeTuning.FreightMaximumActive})";
            _contractIds = contracts.Select(x => x.Id).ToList();
            var contractRoutes = new GuiBindingList<string>();
            var contractTooltips = new GuiBindingList<string>();
            var due = new GuiBindingList<string>();
            var dueColors = new GuiBindingList<GuiColor>();
            var canDeliver = new GuiBindingList<bool>();
            var deliverRefusals = new GuiBindingList<string>();
            foreach (var contract in contracts)
            {
                var late = now > contract.Deadline;
                var left = (int)Math.Ceiling((contract.Deadline - now).TotalMinutes);
                var shipName = DB.Get<WorldProperty>(DB.Get<PlayerShip>(contract.ShipId)?.PropertyId ?? string.Empty)?.CustomName ?? "a ship";
                contractRoutes.Add($"{TradeLookup.GetExchange(contract.Origin)?.Name} to {TradeLookup.GetExchange(contract.Destination)?.Name}, {contract.Volume} vol");
                contractTooltips.Add(contract.IsAgentCourier
                    ? $"Aboard {shipName}. A faction agent's courier run: the agent pays on an on-time delivery."
                    : $"Aboard {shipName}. Fee {contract.Fee} credits, deposit {contract.Deposit} credits.");
                due.Add(late ? (contract.IsAgentCourier ? "Late: the agent will not pay" : "Late: deposit lost") : $"Due in {left} min");
                dueColors.Add(late ? GuiColor.Red : GuiColor.Green);
                var deliverRefusal = contract.Destination != _exchange
                    ? FreightContractRules.GetRefusalMessage(FreightRefusal.WrongExchange)
                    : ship == null
                        ? NoShipText
                        : ship.SealedFreight.Any(x => x.ContractId == contract.Id)
                            ? string.Empty
                            : FreightContractRules.GetRefusalMessage(FreightRefusal.LoadNotAboard);
                canDeliver.Add(string.IsNullOrEmpty(deliverRefusal));
                deliverRefusals.Add(deliverRefusal);
            }

            ContractRoutes = contractRoutes;
            ContractTooltips = contractTooltips;
            ContractDue = due;
            ContractDueColors = dueColors;
            ContractCanDeliver = canDeliver;
            ContractDeliverRefusals = deliverRefusals;
        }

        private static string GetRoleText(CommodityRole role, CommodityLegality legality, bool blackMarket)
        {
            var text = role switch
            {
                CommodityRole.Producer => "Export",
                CommodityRole.Consumer => "Import",
                _ => "Traded",
            };

            if (legality == CommodityLegality.Legal)
                return text;

            return blackMarket && role != CommodityRole.Producer ? $"Black market, {legality}" : $"{text}, {legality}";
        }

        private int GetOrderUnits()
        {
            return int.TryParse(UnitsText?.Trim(), out var units) ? units : 0;
        }

        private string GetSelectedShipId()
        {
            return SelectedShipIndex >= 0 && SelectedShipIndex < _shipIds.Count ? _shipIds[SelectedShipIndex] : null;
        }

        private void PlaceOrder(bool buying)
        {
            var index = NuiGetEventArrayIndex();
            var shipId = GetSelectedShipId();
            if (index < 0 || index >= _rows.Count || shipId == null)
                return;

            if (buying)
                Trade.Buy(Player, shipId, _exchange, _dockId, _rows[index], GetOrderUnits());
            else
                Trade.Sell(Player, shipId, _exchange, _dockId, _rows[index], GetOrderUnits());

            Refresh();

            // A purchase completes on the player's queue (TakeGoldFromCreature does nothing from a NUI handler), and a customs
            // bust takes the fine and the cargo there too, so the window refreshes again once those have run.
            AssignCommand(Player, Refresh);
        }

        public Action OnClickBuy() => () => PlaceOrder(true);

        public Action OnClickSell() => () => PlaceOrder(false);

        public Action OnClickAcceptOffer() => () =>
        {
            var index = NuiGetEventArrayIndex();
            var shipId = GetSelectedShipId();
            if (index < 0 || index >= _offerIds.Count || shipId == null)
                return;

            Trade.AcceptFreight(Player, shipId, _exchange, _dockId, _offerIds[index]);
            Refresh();

            // The deposit is taken on the player's queue (TakeGoldFromCreature does nothing from a NUI handler), so the
            // window refreshes again once it has run and shows the credits without it.
            AssignCommand(Player, Refresh);
        };

        public Action OnClickDeliver() => () =>
        {
            var index = NuiGetEventArrayIndex();
            var shipId = GetSelectedShipId();
            if (index < 0 || index >= _contractIds.Count || shipId == null)
                return;

            Trade.DeliverFreight(Player, shipId, _exchange, _dockId, _contractIds[index]);
            Refresh();
        };

        public Action OnClickAbandon() => () =>
        {
            var index = NuiGetEventArrayIndex();
            if (index < 0 || index >= _contractIds.Count)
                return;

            var contractId = _contractIds[index];
            ShowModal("Abandon this contract? The sealed load is unloaded and the deposit is forfeit.", () =>
            {
                Trade.AbandonFreight(Player, contractId);
                Refresh();
            });
        };

        public Action OnClickHoloNet() => () =>
        {
            if (!Gui.IsWindowOpen(Player, GuiWindowType.HoloNetBoard))
                Gui.TogglePlayerWindow(Player, GuiWindowType.HoloNetBoard);
        };
    }
}
