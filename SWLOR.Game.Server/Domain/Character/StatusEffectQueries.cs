using System;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Reads over <see cref="IStatusEffectService"/> that take the effect's <see cref="Type"/> where the generic read takes a class.
    /// </summary>
    public static class StatusEffectQueries
    {
        /// <summary>
        /// The first effect a creature has that is of <paramref name="statusEffectClass"/> or a subclass of it, or null: what
        /// <c>GetStatusEffect&lt;T&gt;</c> answers for the class <c>T</c>. Allocates nothing.
        /// </summary>
        public static IStatusEffect FindStatusEffect(this IStatusEffectService statusEffect, uint creature, Type statusEffectClass)
        {
            return statusEffect.TryGetCreatureStatusEffects(creature, out var effects)
                ? effects.FindEffect(statusEffectClass)
                : null;
        }
    }
}
