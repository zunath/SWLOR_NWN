namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What the attack settlement and the damage taken parts tell the guard tracking part when a hostile creature pressures a
    /// defender. Both parts sit at the service limit, so each takes <c>IEnumerable&lt;IEmbattledPressureListener&gt;</c> and calls
    /// every registered implementer in place of the old static call; one implementer is registered
    /// (<c>ICombatGuardTrackingService : IEmbattledPressureListener</c>), so the call happens once, at the same place.
    /// </summary>
    public interface IEmbattledPressureListener
    {
        /// <summary>
        /// Records a pressuring attacker against the defender and applies Embattled with the updated
        /// stack count, or restarts the pressure window when the stacks are unchanged. Does nothing
        /// unless the defender owns the Surrounded, Not Outmatched trait, as declared by the per-stack
        /// Defense stat.
        /// </summary>
        void RefreshEmbattled(uint defender, uint attacker);
    }
}
