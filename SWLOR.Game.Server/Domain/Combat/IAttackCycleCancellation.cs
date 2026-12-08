namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// A held-open native attack cycle that a channel ends before it starts: the paired ranged cycle's pending companion shot and the
    /// dual-wield cycle's pending off hand. Both cycle parts implement it; the Twin Pistol ability takes every registration (in the
    /// order the paired ranged cycle, then the off-hand cycle) instead of the two parts, which keeps it within its service limit.
    /// </summary>
    public interface IAttackCycleCancellation
    {
        /// <summary>Drops the actor's pending part of the swing and ends the swing it held open; nothing when none is pending.</summary>
        void CancelAttackCycle(uint actor);
    }
}
