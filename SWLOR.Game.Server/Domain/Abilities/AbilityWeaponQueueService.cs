using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// Queues a weapon ability for the activator's next attack (part of the UsePerkFeat split,
    /// Readmes/MaintainabilityRefactorUsePerkFeatSplit.md), moved from <c>UsePerkFeat.QueueWeaponAbility</c> unchanged.
    /// </summary>
    public class AbilityWeaponQueueService : IAbilityWeaponQueueService
    {
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IAbilityImpactState _impactState;
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly ICombatQueuedWeaponAbilityService _queuedWeaponAbility;
        private readonly ICombatWeaponAbilityDequeueService _weaponAbilityDequeue;
        private readonly IQueuedAttackAnimationService _queuedAttackAnimation;
        private readonly IPairedRangedTraitsService _pairedRangedTraits;
        private readonly ICombatAbilityBonusService _combatAbilityBonus;
        private readonly IRecastService _recast;

        public AbilityWeaponQueueService(
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            IAbilityImpactState impactState,
            IAbilityActivationStepsService activationSteps,
            ICombatQueuedWeaponAbilityService queuedWeaponAbility,
            ICombatWeaponAbilityDequeueService weaponAbilityDequeue,
            IQueuedAttackAnimationService queuedAttackAnimation,
            IPairedRangedTraitsService pairedRangedTraits,
            ICombatAbilityBonusService combatAbilityBonus,
            IRecastService recast)
        {
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _impactState = impactState;
            _activationSteps = activationSteps;
            _queuedWeaponAbility = queuedWeaponAbility;
            _weaponAbilityDequeue = weaponAbilityDequeue;
            _queuedAttackAnimation = queuedAttackAnimation;
            _pairedRangedTraits = pairedRangedTraits;
            _combatAbilityBonus = combatAbilityBonus;
            _recast = recast;
        }

        /// <summary>
        /// Handles queuing a weapon ability for the activator's next attack.
        /// Local variables are set on the activator which are picked up the next time the activator's weapon hits a target.
        /// If the activator does not hit a target within 30 seconds, the queued ability wears off automatically.
        /// Requirement reductions (FP, STM, etc) are applied as soon as the ability is queued.
        /// </summary>
        /// <param name="activator">The creature activating the ability.</param>
        /// <param name="ability">The ability details</param>
        /// <param name="feat">The feat being activated</param>
        public void QueueWeaponAbility(uint activator, uint target, AbilityDetail ability, FeatType feat)
        {
            if (_combatRecorder.IsRecording)
                _combatRecordAbility.RecordAbilityQueued(activator, target, ability, feat);

            _impactState.RemoveQueuedWeaponAttack(activator);
            _impactState.RemoveQueuedWeaponTraits(activator);
            var abilityId = Guid.NewGuid().ToString();
            var resumeAttackTarget = _activationSteps.GetResumeAttackTarget(activator, target, ability);

            _queuedWeaponAbility.RestoreQueuedAbilityFeedback(activator);

            // Assign local variables which will be picked up on the next weapon OnHit event by this player.
            SetLocalString(activator, ActiveAbilityIdName, abilityId);
            SetLocalInt(activator, ActiveAbilityFeatIdName, (int)feat);
            SetLocalInt(activator, ActiveAbilityEffectivePerkLevelName, ability.AbilityLevel);
            _queuedWeaponAbility.SuppressQueuedAbilityFeedback(activator);

            _queuedAttackAnimation.Begin(activator, AbilityAnimationBinding.QueuedClip(ability, activator));

            var weaponTraits = _pairedRangedTraits.CaptureWeaponAbility(activator, ability);
            if (weaponTraits != null) _impactState.SetQueuedWeaponTraits(activator, weaponTraits);

            _activationSteps.ApplyRequirementEffects(activator, target, ability, feat);
            _pairedRangedTraits.CommitWeaponAbility(activator, ability, weaponTraits);

            var abilityRecastDelay = _combatAbilityBonus.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0.0f);
            _recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);

            // Activator must attack within 30 seconds after queueing or else it wears off.
            DelayCommand(30.0f, () =>
            {
                _weaponAbilityDequeue.DequeueWeaponAbility(activator, ability.DisplaysActivationMessage, abilityId);
            });

            // Weapon abilities are queued for the next hit, so AI users need to resume attacking.
            _activationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
        }
    }
}
