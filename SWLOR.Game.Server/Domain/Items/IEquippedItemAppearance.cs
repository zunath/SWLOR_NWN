namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// What Items, Combat and the equipment services below Companions ask of a worn item's look: redrawing it for the
    /// client and copying a saved outfit or helmet onto it. Companions answers it through
    /// <c>IItemAppearanceRefreshService</c>.
    /// </summary>
    public interface IEquippedItemAppearance
    {
        /// <summary>
        /// Redraws a worn item on its wearer so the client shows the item's current model and colours, and clears the
        /// wearer's shader overrides first.
        /// </summary>
        /// <param name="creature">The creature wearing the item.</param>
        /// <param name="item">The worn item.</param>
        void Refresh(uint creature, uint item);

        /// <summary>
        /// Redraws a worn item on its wearer, choosing whether the wearer's shader overrides are cleared first.
        /// </summary>
        /// <param name="creature">The creature wearing the item.</param>
        /// <param name="item">The worn item.</param>
        /// <param name="resetShaderOverrides">True to clear the wearer's shader overrides before the colours are written again.</param>
        void Refresh(uint creature, uint item, bool resetShaderOverrides);

        /// <summary>
        /// Copies the look of a saved outfit's template onto the clothes the creature wears in its chest slot, then redraws them.
        /// </summary>
        /// <param name="creature">The creature wearing the clothes.</param>
        /// <param name="clothes">The worn clothes.</param>
        /// <param name="template">The item that holds the saved outfit's look.</param>
        void ApplyOutfit(uint creature, uint clothes, uint template);

        /// <summary>
        /// Copies the look of a saved helmet's template onto the helmet the creature wears in its head slot, then redraws it.
        /// </summary>
        /// <param name="creature">The creature wearing the helmet.</param>
        /// <param name="helmet">The worn helmet.</param>
        /// <param name="template">The item that holds the saved helmet's look.</param>
        void ApplyHelmet(uint creature, uint helmet, uint template);
    }
}
