using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Keyed temporary hit point pools: grants, replacement, the cap, the engine's 16-bit limit and removal. The constants and the
    /// members that read no service are static on <see cref="TemporaryHitPointEffectsService"/>; static callers reach the container's
    /// instance of this interface through <c>GameServices.TemporaryHitPointEffects</c>.
    /// </summary>
    public interface ITemporaryHitPointEffectsService : ITemporaryHitPointLimitCheck
    {
        /// <summary>
        /// Returns how much more temporary HP the target can hold before the engine's reported HP overflows. Measured from maximum HP,
        /// not current HP, so healing while a pool is active cannot push the total past the limit.
        /// </summary>
        int GetCapacity(uint target);

        /// <summary>Applies a keyed pool of a flat amount plus a percent of maximum HP, at least 1.</summary>
        /// <returns>The amount granted, which is smaller than requested under the cap or at the engine's HP limit.</returns>
        int ApplyFlatPlusPercent(uint target, string effectKey, int flatAmount, int percent, float durationSeconds);

        /// <summary>
        /// Applies a keyed pool. Pools from different abilities stack, but an ability never stacks with itself: the most recent grant
        /// replaces any prior pool carrying the same key, regardless of caster.
        /// </summary>
        /// <returns>The amount granted, which is smaller than requested under the cap or at the engine's HP limit.</returns>
        int ApplyFlat(uint target, string effectKey, int amount, float durationSeconds);

        /// <summary>
        /// Applies a keyed temporary-HP pool and records the creature that granted it. Source ownership is only considered active while
        /// the matching native temporary-HP effect still exists, so consuming the pool immediately invalidates source-dependent riders.
        /// </summary>
        /// <returns>The amount granted, which is smaller than requested under the cap or at the engine's HP limit.</returns>
        int ApplyFlatFromSource(uint source, uint target, string effectKey, int amount, float durationSeconds);

        /// <summary>
        /// Applies a keyed temporary-HP pool owned by a companion status-effect instance. A later application of the same key replaces
        /// both the native pool and its owner, allowing an older status marker to expire without deleting the newer pool.
        /// </summary>
        int ApplyFlatOwned(uint target, string effectKey, int amount, float durationSeconds, string ownerId);

        /// <summary>
        /// Trims pools back under the cap after maximum HP drops, such as when food wears off or a Vitality penalty lands, taking first
        /// from the pools that end soonest.
        /// </summary>
        void EnforceMaximumTotal(uint target);

        /// <summary>Applies a keyed pool with a barrier visual scoped by the same key, so a recast refreshes its own glow.</summary>
        int ApplyFlatWithBarrierVisual(
            uint target,
            string effectKey,
            int amount,
            float durationSeconds,
            VisualEffect barrierVisualEffect = VisualEffect.Vfx_Dur_Aura_Pulse_Cyan_Blue);

        /// <summary>Removes the keyed pool, its owner, source and barrier visual, and cancels a deferred grant of the key.</summary>
        void Remove(uint target, string effectKey);

        /// <summary>Removes a keyed pool only when the caller still owns the most recent application.</summary>
        void RemoveIfCurrent(uint target, string effectKey, string ownerId);
    }
}
