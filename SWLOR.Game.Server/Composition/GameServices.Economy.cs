using SWLOR.Game.Server.Domain.Economy;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The global bank (the facade <c>Service.Bank</c> until it was removed).</summary>
        public static IBankService Bank => FacadeAccessor.Resolve<IBankService>();

        /// <summary>The bank terminal waypoints of each property bank area (static on the bank property layout until it moved).</summary>
        public static IBankWaypointService BankWaypoint => FacadeAccessor.Resolve<IBankWaypointService>();

        /// <summary>The casino slot machines (the facade <c>Service.CasinoSlot</c> until it was removed).</summary>
        public static ICasinoSlotService CasinoSlot => FacadeAccessor.Resolve<ICasinoSlotService>();

        /// <summary>The currencies a player holds (the facade <c>Service.Currency</c> until it was removed).</summary>
        public static ICurrencyService Currency => FacadeAccessor.Resolve<ICurrencyService>();

        /// <summary>The guilds, guild points and guild tasks (the facade <c>Service.Guild</c> until it was removed).</summary>
        public static IGuildService Guild => FacadeAccessor.Resolve<IGuildService>();

        /// <summary>The skill XP a crafting guild hand-in gives (the facade <c>Service.GuildTaskXp</c> until it was removed).</summary>
        public static IGuildTaskXpService GuildTaskXp => FacadeAccessor.Resolve<IGuildTaskXpService>();

        /// <summary>The active market categories (static on the market buy window's view model until it moved).</summary>
        public static IMarketCategoryService MarketCategory => FacadeAccessor.Resolve<IMarketCategoryService>();

        /// <summary>The player market (the facade <c>Service.PlayerMarket</c> until it was removed).</summary>
        public static IPlayerMarketService PlayerMarket => FacadeAccessor.Resolve<IPlayerMarketService>();

        /// <summary>The NPC stores, their stock marks and the hourly clean-up (static on <c>StoreManagement</c> until it moved).</summary>
        public static IStoreStockService StoreStock => FacadeAccessor.Resolve<IStoreStockService>();
    }
}
