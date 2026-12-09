namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// What <see cref="ITintMapApplyService"/> asks for when a creature's phenotype changes under its worn cloak: the cloak
    /// is redrawn once the client has the new body. The item appearance refresh service answers it and registers with the
    /// tint map apply service, because the refresh service itself takes that service.
    /// </summary>
    public interface IPhenotypeCloakRefresh
    {
        /// <summary>
        /// Redraws a creature's worn cloak without clearing the creature's shader overrides.
        /// </summary>
        /// <param name="creature">The creature wearing the cloak.</param>
        /// <param name="cloak">The worn cloak.</param>
        void RefreshCloak(uint creature, uint cloak);
    }
}
