namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Who restoring FP or Stamina tells: the pools in <see cref="StatService"/> reach their <see cref="IResourceRestoredListener"/>
    /// through this relay, which passes each call on to every listener registered with it (supply rule 3 of
    /// MaintainabilityRefactorDomainOrder.md). The riders a restore grants are Combat's, above Character, so their service
    /// registers at boot instead of being taken by constructor, and the pools reach no higher domain when the container builds them.
    /// </summary>
    public interface IStatRestoreListenersService : IResourceRestoredListener
    {
        /// <summary>
        /// Registers who is told when FP or Stamina is restored, in registration order. Registering the same listener twice keeps
        /// one entry; the list holds service instances, so a reload rebuilds it through the boot handler that registers the listener.
        /// </summary>
        void RegisterResourceRestoredListener(IResourceRestoredListener listener);
    }
}
