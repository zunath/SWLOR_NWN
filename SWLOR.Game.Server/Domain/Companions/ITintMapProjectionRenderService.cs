namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The neck, shoulder and part skin renderers in the order a tint refresh runs them, so <see cref="TintMapApplyService"/> holds one
    /// service for the three. A part of <c>TintMap</c>: no <c>GameServices</c> property.
    /// </summary>
    public interface ITintMapProjectionRenderService
    {
        /// <summary>Runs the neck, shoulder and part skin renderers for the creature, in that order.</summary>
        void Apply(uint creature);
    }
}
