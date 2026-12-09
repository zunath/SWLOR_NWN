namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The damage a ship takes from a weapon module: to the shields first and then the hull, or to the hull alone, with the
    /// explosion at zero and the damage message to the players nearby. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceDamageService
    {
        /// <summary>
        /// Applies damage to a ship target. Damage will first be taken to the shields.
        /// When shields reaches zero, damage will be taken on the hull.
        /// When hull reaches zero, the ship will explode.
        /// </summary>
        /// <param name="attacker">The attacking ship</param>
        /// <param name="target">The defending, targeted ship</param>
        /// <param name="amount">The amount of damage to apply to the target.</param>
        void ApplyShipDamage(uint attacker, uint target, int amount);

        /// <summary>
        /// Applies damage to a ship target's armor only. This bypasses shields.
        /// When hull reaches zero, the ship will explode.
        /// </summary>
        /// <param name="attacker">The attacking ship</param>
        /// <param name="target">The defending, targeted ship</param>
        /// <param name="amount">The amount of damage to apply to the target.</param>
        void ApplyHullDamage(uint attacker, uint target, int amount);
    }
}
