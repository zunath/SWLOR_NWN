namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What <c>DeathService</c> asks of the part that holds a creature's queued weapon ability. Combat owns the interface and
    /// <see cref="ICombatQueuedWeaponAbilityService"/> extends it, so the death service calls the part without naming it. Callers
    /// take <c>IEnumerable&lt;IQueuedWeaponAbilityClearing&gt;</c> and call each registered implementer in place of the old
    /// static call; one implementer is registered.
    /// </summary>
    public interface IQueuedWeaponAbilityClearing
    {
        /// <summary>
        /// Clears queued ability state and animation replacements, including after death.
        /// </summary>
        /// <param name="player">The player to clear</param>
        void ClearQueuedAbility(uint player);
    }
}
