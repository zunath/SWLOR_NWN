namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What the off-hand cycle and the queued weapon ability part ask of the part that resolves a queued weapon ability's hit.
    /// Combat owns the interface and the Abilities queued hit part implements it (<c>IAbilityQueuedWeaponHitService :
    /// IQueuedWeaponAbilityHitListener</c>), so no Combat code names an Abilities type. The queued weapon ability part keeps the
    /// registered implementers (filled from a boot handler) and the off-hand cycle takes <c>IEnumerable&lt;IQueuedWeaponAbilityHitListener&gt;</c>;
    /// each calls every implementer in place of the old static call, and one implementer is registered.
    /// </summary>
    public interface IQueuedWeaponAbilityHitListener
    {
        /// <summary>Shared native/scripted weapon-hit entry point; the reserved launcher owns the ability.</summary>
        void ResolveQueuedWeaponAbilityHit(uint activator, uint target, uint item);

        /// <summary>Resolves the hit of the queued weapon ability once the caller has checked what the hit belongs to.</summary>
        void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item,
            string expectedAbilityId, AbilityQueuedWeaponAttack expectedReservation, Action beforeImpact);
    }
}
