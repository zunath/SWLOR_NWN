namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The combat stats of a ship that the weapon modules roll with: the chance to hit, the attack, the defense and the attack
    /// stat. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceCombatStatService
    {
        /// <summary>
        /// Calculates attacker's chance to hit target.
        /// </summary>
        /// <param name="attacker">The creature attacking.</param>
        /// <param name="defender">The creature being targeted.</param>
        int CalculateChanceToHit(uint attacker, uint defender);

        /// <summary>
        /// Calculates the attack of a ship.
        /// Does not take into account any equipped gear on the player, only modules attached to the ship.
        /// </summary>
        /// <param name="attacker">The attacker to check</param>
        /// <param name="attackBonus">The attack bonus to apply</param>
        /// <returns>The attack of the ship</returns>
        int GetShipAttack(uint attacker, int attackBonus);

        /// <summary>
        /// Calculates the defense of a ship.
        /// Does not take into account any equipped gear on the player, only modules attached to the ship.
        /// </summary>
        /// <param name="defender">The defender to check</param>
        /// <param name="defenseBonus">The defense bonus to apply</param>
        /// <returns>The defense of the ship</returns>
        int GetShipDefense(uint defender, int defenseBonus);

        /// <summary>
        /// Gets the ability score stat used by the attacking ship.
        /// If attacker can use Willpower for module effectiveness and WIL > PER, then WIL is returned.
        /// Otherwise returns PER
        /// </summary>
        /// <param name="attacker">The attacker to check</param>
        /// <returns>The raw stat value of the attacker. This will be either WIL or PER depending on available stat adjustments.</returns>
        int GetAttackStat(uint attacker);
    }
}
