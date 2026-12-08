namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The recurring and batched impacts a cast captures (a part of the ability split,
    /// Readmes/MaintainabilityRefactorAbilitySplit.md): each later pulse or portion lands as an impact of the cast that
    /// captured it, begun and ended through <see cref="IAbilityImpactLifecycleService"/>.
    /// </summary>
    public interface IAbilityRepeatedImpactService
    {
        /// <summary>
        /// Retains the originating ability and cast sequence for recurring impacts without
        /// consuming another activation's pending bonuses or replacing its impact tracker.
        /// </summary>
        Action CaptureRepeatedAbilityImpact(
            uint activator, Action impactAction, int baseDamage = 0, bool requiresLivingActivator = true);

        /// <summary>
        /// Captures one cast's recurring impact context while allowing each delayed impact
        /// to retain its own target or payload. Bonuses are consumed only when an impact lands.
        /// </summary>
        Action<T> CaptureRepeatedAbilityImpact<T>(
            uint activator, Action<T> impactAction, int baseDamage = 0, bool requiresLivingActivator = true,
            bool retainCapturedBonuses = false);

        Func<int, Action<T>> CaptureRepeatedAbilityImpactBatch<T>(
            uint activator, Action<T> impactAction, int baseDamage = 0);
    }
}
