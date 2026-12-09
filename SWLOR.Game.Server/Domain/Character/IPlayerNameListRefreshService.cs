namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Who a player list refresh request reaches: the name services and the holocom publish through <see cref="IPlayerListRefresh"/>,
    /// and this relay passes each request on to every listener registered with it (supply rule 3 of
    /// MaintainabilityRefactorDomainOrder.md). The player list is Social's, above Character, so it registers at boot instead of
    /// being taken by constructor, and the publishers reach no higher domain when the container builds them.
    /// </summary>
    public interface IPlayerNameListRefreshService : IPlayerListRefresh
    {
        /// <summary>
        /// Registers who is told when a refresh is requested, in registration order. Registering the same listener twice keeps
        /// one entry; the list holds service instances, so a reload rebuilds it through the boot handler that registers the listener.
        /// </summary>
        void RegisterPlayerListRefresh(IPlayerListRefresh listener);
    }
}
