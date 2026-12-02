namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The native weapon damage roll the engine's damage roll function is replaced with. Moved from
    /// <c>Native/GetDamageRoll.ResolveWeaponDamage</c>; <c>GetDamageRollSink</c> and <see cref="ICombatPairedRangedShotService"/>
    /// call it.
    /// </summary>
    public unsafe interface ICombatWeaponDamageRollService
    {
        /// <summary>
        /// Rolls the damage of the current swing of the creature at <paramref name="thisPtr"/> against the object at
        /// <paramref name="pTarget"/> and returns its physical share. The three optional actions let the paired ranged shot
        /// defer the converted damage, the impact effects and the damage taken resolution until its bolt arrives.
        /// </summary>
        int ResolveWeaponDamage(void* thisPtr, void* pTarget, int bOffHand,
            int bCritical, int bSneakAttack = 0, int bDeathAttack = 0, int bForceMax = 0,
            Action<Action> convertedDamageScheduler = null,
            Action<Action<int>> weaponImpactScheduler = null,
            Action<Func<int>> damageTakenResolverCapture = null);
    }
}
