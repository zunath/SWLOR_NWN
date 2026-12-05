using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The commit of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat.ActivateAbility</c> unchanged: the activation action, the stance toggle-off, the technique hold, the record, the timing bar, the channel, the synchronous interruption check, the busy state and the schedule of the completion.
    /// </summary>
    public class AbilityCastCommitService : IAbilityCastCommitService
    {
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly IMeleeTechniqueService _meleeTechnique;
        private readonly IAbilityImpactRunService _impactRun;
        private readonly IRecastService _recast;
        private readonly IActivityService _activity;
        private readonly IAbilityInterruptionService _interruption;
        private readonly IAbilityCastCompletionService _castCompletion;

        public AbilityCastCommitService(
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            IAbilityActivationStepsService activationSteps,
            IMeleeTechniqueService meleeTechnique,
            IAbilityImpactRunService impactRun,
            IRecastService recast,
            IActivityService activity,
            IAbilityInterruptionService interruption,
            IAbilityCastCompletionService castCompletion)
        {
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _activationSteps = activationSteps;
            _meleeTechnique = meleeTechnique;
            _impactRun = impactRun;
            _recast = recast;
            _activity = activity;
            _interruption = interruption;
            _castCompletion = castCompletion;
        }

        public void CommitActivation(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            WeaponAbilityTraitActivation weaponTraits,
            string activationId,
            float activationDelay,
            float recastDelay,
            Vector3 position,
            uint resumeAttackTarget,
            List<string> activationTelegraphIds,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs)
        {
            var executeImpact = ability.ActivationAction == null
                ? true
                : ability.ActivationAction?.Invoke(activator, target, ability.AbilityLevel, targetLocation);

            if (executeImpact != true)
            {
                // Turning a toggled stance off ends the activation but is still a use.
                if (_combatRecorder.IsRecording && _combatRecordAbility.TakeToggleDeactivation(activator))
                    _combatRecordAbility.RecordAbilityCast(activator, target, targetLocation, ability, feat, 0f, isToggleOff: true);
                _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                _activationSteps.ClearActiveAbilityActivation(activator, activationId);
                DeleteLocalInt(activator, activationId);
                _activationSteps.CancelActivationTargetingTelegraphs(activationTelegraphIds);
                _activationSteps.ResumeAttack(activator, resumeAttackTarget);
                return;
            }

            _meleeTechnique.HoldSetupForCast(activator, target, ability, activationId);

            if (_combatRecorder.IsRecording)
                _combatRecordAbility.RecordAbilityCast(activator, target, targetLocation, ability, feat, activationDelay);

            if (GetIsPC(activator))
            {
                if (activationDelay > 0.0f)
                {
                    PlayerPlugin.StartGuiTimingBar(activator, activationDelay, string.Empty);
                }
            }

            // Channeled abilities grant their effects for the length of the channel, so the impact,
            // costs, and recast delay apply up front. Interruption ends the effects early via the
            // channel interrupt action but does not refund the recast delay.
            if (ability.IsChanneled)
            {
                _activationSteps.ApplyRequirementEffects(activator, target, ability, feat);
                _activationSteps.HandleStealthBreaking(activator, ability);
                _impactRun.ExecuteAbilityImpact(
                    activator,
                    target,
                    feat,
                    ability,
                    targetLocation,
                    activationAreaTelegraphs, weaponTraits);
                _recast.ApplyRecastDelay(activator, ability.RecastGroup, recastDelay);
            }

            // A synchronous interruption already released the activation; only its marker remains.
            if (GetLocalInt(activator, activationId) != (int)ActivationStatus.Started)
            {
                _activationSteps.ClearActiveAbilityActivation(activator, activationId);
                DeleteLocalInt(activator, activationId);
                return;
            }
            _activity.SetBusy(activator, ActivityStatusType.AbilityActivation);
            DelayCommand(activationDelay, () =>
            {
                // A short cast can finish before the periodic movement check. Recheck at
                // completion before spending resources or applying impact; instant abilities
                // have no stationary casting period.
                if (activationDelay > 0f)
                    _interruption.CheckForActivationInterruption(activator, activationId, position, repeat: false);

                _castCompletion.CompleteActivation(
                    activator, target, feat, ability, targetLocation, weaponTraits,
                    activationId, recastDelay, resumeAttackTarget, activationTelegraphIds, activationAreaTelegraphs);
            });
        }
    }
}
