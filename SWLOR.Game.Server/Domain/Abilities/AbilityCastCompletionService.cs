using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The completion of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat.ActivateAbility</c> unchanged: the checks that cancel a finished activation, the requirement effects and the stealth break. It hands the impact to the cast impact part.
    /// </summary>
    public class AbilityCastCompletionService : IAbilityCastCompletionService
    {
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly IActivityService _activity;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly INamedAnimationService _namedAnimation;
        private readonly ICompanionTargetQuery _companionTargetAuthority;
        private readonly IPerkService _perk;
        private readonly IAbilityActivationService _abilityActivation;
        private readonly IAbilityCastImpactService _castImpact;

        public AbilityCastCompletionService(
            IAbilityActivationStepsService activationSteps,
            IActivityService activity,
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            INamedAnimationService namedAnimation,
            ICompanionTargetQuery companionTargetAuthority,
            IPerkService perk,
            IAbilityActivationService abilityActivation,
            IAbilityCastImpactService castImpact)
        {
            _activationSteps = activationSteps;
            _activity = activity;
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _namedAnimation = namedAnimation;
            _companionTargetAuthority = companionTargetAuthority;
            _perk = perk;
            _abilityActivation = abilityActivation;
            _castImpact = castImpact;
        }

        /// <summary>
        /// Completes or cancels a finished activation, retaining its marker snapshots
        /// for the impact footprint, including impacts with a separate delay.
        /// </summary>
        public void CompleteActivation(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            WeaponAbilityTraitActivation weaponTraits,
            string activationId,
            float abilityRecastDelay,
            uint resumeAttackTarget,
            List<string> activationTelegraphIds,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs)
        {
            // Interrupted activations were already fully released (busy cleared, channel effects
            // ended, attack resumed) the moment the interruption was detected, and the activator
            // may have started a new activation since - don't clear that one's busy state.
            if (GetLocalInt(activator, activationId) == (int)ActivationStatus.Interrupted)
            {
                _activationSteps.ClearActiveAbilityActivation(activator, activationId);
                DeleteLocalInt(activator, activationId);
                return;
            }

            _activity.ClearBusy(activator);

            // Activator died during casting. Cancel the activation.
            var activatorIsAlive = GetCurrentHitPoints(activator) > 0;
            if (!activatorIsAlive)
            {
                if (_combatRecorder.IsRecording)
                    _combatRecordAbility.RecordAbilityInterrupted(activator, ability, CombatRecordInterruptCause.Died);
                if (AbilityAnimationBinding.ActivationClip(ability, GetIsPC(activator)) != null)
                    _namedAnimation.Stop(activator);
                _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                _castImpact.CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, false);
                return;
            }

            // Channeled abilities applied their impact, costs, and recast when the channel
            // started; completing the channel only releases the activator.
            if (ability.IsChanneled)
            {
                _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                _castImpact.CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, true);
                return;
            }

            if (ability.IsHostileAbility &&
                _companionTargetAuthority.IsRegisteredCompanion(activator) &&
                !_companionTargetAuthority.IsHostileAbilityTargetAuthorized(activator, ability, target))
            {
                if (_combatRecorder.IsRecording)
                    _combatRecordAbility.RecordAbilityInterrupted(activator, ability, CombatRecordInterruptCause.Other);
                _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                _castImpact.CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, true);
                return;
            }

            var effectivePerkLevel =
                ability.EffectiveLevelPerkType == PerkType.Invalid
                    ? 1
                    : _perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);

            if (!_abilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
            {
                if (_combatRecorder.IsRecording)
                    _combatRecordAbility.RecordAbilityDenied(activator, target, ability, feat, _abilityActivation.GetLastActivationDenialReason(), true);
                _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                _castImpact.CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, true);
                return;
            }

            _activationSteps.ApplyRequirementEffects(activator, target, ability, feat);
            _activationSteps.HandleStealthBreaking(activator, ability);

            _castImpact.ResolveActivationImpact(
                activator, target, feat, ability, targetLocation, weaponTraits,
                activationId, abilityRecastDelay, resumeAttackTarget, activationTelegraphIds, activationAreaTelegraphs);
        }
    }
}
