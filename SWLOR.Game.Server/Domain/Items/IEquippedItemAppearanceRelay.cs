namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The container's <see cref="IEquippedItemAppearance"/>: it answers each call with the service that registered
    /// itself (Companions' item appearance refresh), so a service that the refresh itself depends on can still ask for a
    /// worn item's redraw.
    /// </summary>
    public interface IEquippedItemAppearanceRelay : IEquippedItemAppearance
    {
        /// <summary>
        /// Sets the service every later call is answered by. Called once per build from the refresh service's
        /// <c>OnModuleCacheBefore</c> handler, so a hot reload registers the new build's instance.
        /// </summary>
        /// <param name="target">The service that redraws worn items.</param>
        void Register(IEquippedItemAppearance target);
    }
}
