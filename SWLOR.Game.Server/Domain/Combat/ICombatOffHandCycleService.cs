using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The dual-wield off-hand cycle of the attack action, which resolves the main hand when the swing begins and the off hand
    /// after the transition. Moved from <c>Native/WeaponAttackCycle</c> (the attack weapon lookup is
    /// <see cref="ICombatAttackWeaponService"/>); the paired ranged swing is <see cref="ICombatPairedRangedCycleService"/>. The
    /// attack action and swing reach it; static content reaches the instance through <c>GameServices.CombatOffHandCycle</c>. A
    /// channel ends its pending off hand through <see cref="IAttackCycleCancellation"/>.
    /// </summary>
    public interface ICombatOffHandCycleService : IAttackCycleCancellation
    {
        /// <summary>Starts both hands on one time gate, resolving each when its swing begins.</summary>
        void ResolveDualWield(CNWSCreature creature, uint target, int attacks, int cycleDuration);

        /// <summary>Drops the attacker's pending off hand and ends the swing it held open.</summary>
        void CancelPendingHand(uint attacker);
    }
}
