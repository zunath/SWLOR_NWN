using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What the recast deadlines ask of the hotbar's recharge display: show a new delay, move its deadline, and clear it. Combat owns
    /// the interface and the ability cooldown visual implements it (<c>IAbilityCooldownVisualService : IRecastDelayDisplay</c>), so
    /// <c>RecastService</c> does not name an Abilities type.
    /// </summary>
    public interface IRecastDelayDisplay
    {
        /// <summary>Displays elapsed recharge on cached ability icons or a supplied texture anchor, using optional separate artwork.</summary>
        void ApplyRecastDelay(uint player, RecastGroup group, DateTime startedAt, DateTime endsAt,
            string sourceTexture = null, string iconTexture = null);

        /// <summary>Updates a deadline while retaining elapsed progress and any active single-texture anchor and artwork.</summary>
        void RefreshRecastDelay(uint player, RecastGroup group, DateTime endsAt);

        void ClearRecastDelay(uint player, RecastGroup group);
    }
}
