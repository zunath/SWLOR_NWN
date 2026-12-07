using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The recurring and batched impacts a cast captures (a part of the ability split,
    /// Readmes/MaintainabilityRefactorAbilitySplit.md), moved from <see cref="AbilityImpactLifecycleService"/> unchanged: each
    /// begins, ends or aborts its impact through the lifecycle (<see cref="IAbilityImpactLifecycleService"/>), which keeps
    /// begin, end and abort. The call into the hit riders sits behind a <c>protected virtual</c> method whose body is the
    /// original call, so a unit test can answer it.
    /// </summary>
    public class AbilityRepeatedImpactService : IAbilityRepeatedImpactService
    {
        private readonly IAbilityImpactLifecycleService _lifecycle;
        private readonly IAbilityImpactState _impactState;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly IAbilityDamageDeliveryService _damageDelivery;
        private readonly ICombatAbilityHitRidersService _hitRiders;

        public AbilityRepeatedImpactService(
            IAbilityImpactLifecycleService lifecycle,
            IAbilityImpactState impactState,
            ICombatRecorderService combatRecorder,
            IAbilityDamageDeliveryService damageDelivery,
            ICombatAbilityHitRidersService hitRiders)
        {
            _lifecycle = lifecycle;
            _impactState = impactState;
            _combatRecorder = combatRecorder;
            _damageDelivery = damageDelivery;
            _hitRiders = hitRiders;
        }

        /// <summary>
        /// Retains the originating ability and cast sequence for recurring impacts without
        /// consuming another activation's pending bonuses or replacing its impact tracker.
        /// </summary>
        public Action CaptureRepeatedAbilityImpact(
            uint activator, Action impactAction, int baseDamage = 0, bool requiresLivingActivator = true)
        {
            ArgumentNullException.ThrowIfNull(impactAction);
            var applyImpact = CaptureRepeatedAbilityImpact<Action>(
                activator, action => action(), baseDamage, requiresLivingActivator);
            return () => applyImpact(impactAction);
        }

        /// <summary>
        /// Captures one cast's recurring impact context while allowing each delayed impact
        /// to retain its own target or payload. Bonuses are consumed only when an impact lands.
        /// </summary>
        public Action<T> CaptureRepeatedAbilityImpact<T>(
            uint activator, Action<T> impactAction, int baseDamage = 0, bool requiresLivingActivator = true,
            bool retainCapturedBonuses = false)
        {
            ArgumentNullException.ThrowIfNull(impactAction);
            // Scheduled damage belongs to this cast. Resolve its armed bonuses now so
            // later pulses cannot consume bonuses earned after the field was created.
            _lifecycle.PrepareCombatImpactDamageBonuses(activator, baseDamage);
            var originatingImpact = _impactState.GetTrackedAbilityImpact(activator);
            if (originatingImpact == null)
                return impactAction;

            var ability = originatingImpact.Ability;
            var sequence = originatingImpact.Sequence;
            var copyPartitionedBonuses = retainCapturedBonuses
                ? originatingImpact.CapturePartitionedDamageBonuses() : null;
            return payload =>
            {
                if (!GetIsObjectValid(activator) || requiresLivingActivator && GetCurrentHitPoints(activator) <= 0)
                    return;

                using var recorderAttribution = _combatRecorder.BeginAbilityAttribution(activator, ability);
                var previousImpact = _impactState.GetTrackedAbilityImpact(activator);
                _lifecycle.BeginAbilityImpact(activator, ability, 0, 0, countsAsAttackAttempt: false, sequence: sequence,
                    triggeringWeaponDamage: originatingImpact.TriggeringWeaponDamage,
                    triggeringWeaponDamageType: originatingImpact.TriggeringWeaponDamageType);
                if (copyPartitionedBonuses != null)
                    copyPartitionedBonuses(_impactState.GetTrackedAbilityImpact(activator));
                else
                    _impactState.GetTrackedAbilityImpact(activator).CopyRepeatedDamageBonusesFrom(originatingImpact);
                var completed = false;
                try
                {
                    impactAction(payload);
                    var summary = _lifecycle.EndAbilityImpact(activator);
                    if (!retainCapturedBonuses)
                        originatingImpact.CompleteRepeatedDamageBonusImpact(summary.ImpactedTargetCount > 0);
                    completed = true;
                    if (_combatRecorder.IsRecording)
                        _combatRecorder.RecordRecurringAbilityImpact(activator, ability, summary);
                    ApplyAbilityImpactEffects(activator, summary);
                }
                finally
                {
                    if (!completed)
                        _lifecycle.AbortAbilityImpact(activator);
                    if (previousImpact != null)
                        _impactState.Track(activator, previousImpact);
                }
            };
        }

        public Func<int, Action<T>> CaptureRepeatedAbilityImpactBatch<T>(
            uint activator, Action<T> impactAction, int baseDamage = 0)
        {
            ArgumentNullException.ThrowIfNull(impactAction);
            _lifecycle.PrepareCombatImpactDamageBonuses(activator, baseDamage);
            var originatingImpact = _impactState.GetTrackedAbilityImpact(activator);

            return count =>
            {
                AbilityImpactTracker batchImpact = null;
                var batch = new AbilityImpactBatch<T>(count, (payload, isFinalImpact) =>
                {
                    if (originatingImpact == null)
                    {
                        impactAction(payload);
                        return;
                    }

                    if (!GetIsObjectValid(activator) || GetCurrentHitPoints(activator) <= 0)
                        return;

                    using var recorderAttribution = _combatRecorder.BeginAbilityAttribution(activator, originatingImpact.Ability);
                    var previousImpact = _impactState.GetTrackedAbilityImpact(activator);
                    try
                    {
                        if (batchImpact == null)
                        {
                            _lifecycle.BeginAbilityImpact(activator, originatingImpact.Ability, 0, 0,
                                countsAsAttackAttempt: false, sequence: originatingImpact.Sequence,
                                triggeringWeaponDamage: originatingImpact.TriggeringWeaponDamage,
                                triggeringWeaponDamageType: originatingImpact.TriggeringWeaponDamageType);
                            batchImpact = _impactState.GetTrackedAbilityImpact(activator);
                            batchImpact.CopyRepeatedDamageBonusesFrom(originatingImpact);
                        }
                        else
                        {
                            _impactState.Track(activator, batchImpact);
                        }

                        impactAction(payload);
                        _impactState.Remove(activator);
                        _damageDelivery.FlushDamageEffects(batchImpact, activator);
                        originatingImpact.CompleteRepeatedDamageBonusImpact(batchImpact.Summary.ImpactedTargetCount > 0);
                        if (isFinalImpact)
                        {
                            _impactState.Track(activator, batchImpact);
                            var summary = _lifecycle.EndAbilityImpact(activator);
                            if (_combatRecorder.IsRecording)
                                _combatRecorder.RecordRecurringAbilityImpact(activator, originatingImpact.Ability, summary);
                            ApplyAbilityImpactEffects(activator, summary);
                        }
                    }
                    finally
                    {
                        _impactState.Remove(activator);
                        if (previousImpact != null)
                            _impactState.Track(activator, previousImpact);
                    }
                });
                return batch.Apply;
            };
        }

        protected virtual void ApplyAbilityImpactEffects(uint activator, AbilityImpactSummary summary) => _hitRiders.ApplyAbilityImpactEffects(activator, summary);
    }
}
