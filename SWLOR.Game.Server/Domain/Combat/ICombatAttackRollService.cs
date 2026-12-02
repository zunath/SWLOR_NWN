namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The native weapon attack roll the engine's roll function is replaced with. Moved from
    /// <c>Native/ResolveAttackRoll.ResolveWeaponRoll</c>; <c>ResolveAttackRollSink</c> and
    /// <see cref="ICombatPairedRangedShotService"/> call it.
    /// </summary>
    public unsafe interface ICombatAttackRollService
    {
        /// <summary>Rolls the attack of the creature at <paramref name="thisPtr"/> against the object at <paramref name="pTarget"/> and writes the result to its current attack data.</summary>
        void ResolveWeaponRoll(void* thisPtr, void* pTarget);
    }
}
