using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The off-hand cycles of the attack action: the dual-wield swing, which resolves the main hand when the swing begins and
    /// the off hand after the transition, and the paired ranged swing, which resolves the companion pistol after the main
    /// shot. Moved from <c>Native/WeaponAttackCycle</c> and <c>Native/PairedRangedAttackCycle</c> (the attack weapon lookup
    /// stays in <c>Native</c> until the attack weapon part takes it). The attack action sink and the Twin Pistol lifecycle
    /// reach it; static content reaches the instance through <c>GameServices.CombatOffHandCycle</c>.
    /// </summary>
    public interface ICombatOffHandCycleService
    {
        /// <summary>Starts both hands on one time gate, resolving each when its swing begins.</summary>
        void ResolveDualWield(CNWSCreature creature, uint target, int attacks, int cycleDuration);

        /// <summary>Drops the attacker's pending off hand and ends the swing it held open.</summary>
        void CancelPendingHand(uint attacker);

        /// <summary>Resolves the main pistol's rolls now and schedules the companion pistol's shots later in the swing.</summary>
        void Resolve(CNWSCreature creature, uint target, int attacks, int duration);

        /// <summary>Whether the actor has a companion shot scheduled.</summary>
        bool HasPendingCompanion(uint actor);

        /// <summary>Drops the actor's pending companion shot and ends the swing it held open.</summary>
        void Cancel(uint actor);

        /// <summary>
        /// Drops a destroyed actor's pending companion shot and the native attack cycle it held open, without
        /// touching the destroyed object or applying the cycle's deferred effects.
        /// </summary>
        void ForgetDestroyed(uint actor);
    }
}
