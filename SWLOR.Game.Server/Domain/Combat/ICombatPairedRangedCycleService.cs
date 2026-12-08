using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The paired ranged cycle of the attack action, which resolves the companion pistol after the main shot. Moved from
    /// <c>Native/PairedRangedAttackCycle</c> and split from the dual-wield cycle (<see cref="ICombatOffHandCycleService"/>). The
    /// attack action and swing reach it; static content reaches the instance through <c>GameServices.CombatPairedRangedCycle</c>. A
    /// channel ends its pending companion shot through <see cref="IAttackCycleCancellation"/>.
    /// </summary>
    public interface ICombatPairedRangedCycleService : IAttackCycleCancellation
    {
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
