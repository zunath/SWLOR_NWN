using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The impact of a completed cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat.ActivateAbility</c> unchanged: the activation's cancellation and the impact, run now or after the ability's impact delay.
    /// </summary>
    public class AbilityCastImpactService : IAbilityCastImpactService
    {
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly IAbilityImpactRunService _impactRun;
        private readonly IEnmityAttackService _enmityAttack;
        private readonly IAbilityImpactState _impactState;
        private readonly ICombatResourcesService _combatResources;
        private readonly IRecastService _recast;
        private readonly IActivityService _activity;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IMeleeTechniqueService _meleeTechnique;

        public AbilityCastImpactService(
            IAbilityActivationStepsService activationSteps,
            IAbilityImpactRunService impactRun,
            IEnmityAttackService enmityAttack,
            IAbilityImpactState impactState,
            ICombatResourcesService combatResources,
            IRecastService recast,
            IActivityService activity,
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            IMeleeTechniqueService meleeTechnique)
        {
            _activationSteps = activationSteps;
            _impactRun = impactRun;
            _enmityAttack = enmityAttack;
            _impactState = impactState;
            _combatResources = combatResources;
            _recast = recast;
            _activity = activity;
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _meleeTechnique = meleeTechnique;
        }

        public void CancelActivation(uint activator, string activationId, List<string> activationTelegraphIds, uint resumeAttackTarget, bool resumeAttack)
        {
            _activationSteps.ClearActiveAbilityActivation(activator, activationId);
            DeleteLocalInt(activator, activationId);
            _activationSteps.CancelActivationTargetingTelegraphs(activationTelegraphIds);

            if (resumeAttack)
                _activationSteps.ResumeAttack(activator, resumeAttackTarget);
        }

        public void ResolveActivationImpact(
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
            /// <summary>
            /// Executes the validated impact and resumes combat, reusing activation
            /// geometry so the impact cannot follow a target that dodged the warning.
            /// </summary>
            void ResolveImpact()
            {
                _impactRun.ExecuteAbilityImpact(
                    activator,
                    target,
                    feat,
                    ability,
                    targetLocation,
                    activationAreaTelegraphs, weaponTraits);
                // NPCs must clear their combat state before reattacking. Queue that reset
                // after the authored clip, so it cannot erase the animation at impact.
                if (AbilityAnimationBinding.ActivationClip(ability, activator) != null && !GetIsPC(activator))
                    AssignCommand(activator, () => ActionDoCommand(() =>
                        _activationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f)));
                else
                    _activationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);

                // If this is an attack make the NPC react.
                if (GetIsObjectValid(target) && target != activator)
                {
                    _enmityAttack.AttackHighestEnmityTarget(target);
                }
            }

            if (ability.ImpactDelay > 0f)
            {
                if (!_impactState.TryGetActiveAbilityActivation(activator, out var delayedActivation) ||
                    delayedActivation.ActivationId != activationId)
                {
                    _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                    DeleteLocalInt(activator, activationId);
                    _activationSteps.CancelActivationTargetingTelegraphs(activationTelegraphIds);
                    _combatResources.CompleteAbilityStaminaCostContext(activator, ability);
                    _activationSteps.ResumeAttack(activator, resumeAttackTarget);
                    return;
                }

                delayedActivation.IsAwaitingImpact = true;
                _recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);
                _activity.SetBusy(activator, ActivityStatusType.AbilityActivation);
                DelayCommand(ability.ImpactDelay, () =>
                {
                    if (!_impactState.TryGetActiveAbilityActivation(activator, out var pendingActivation) ||
                        pendingActivation.ActivationId != activationId ||
                        GetLocalInt(activator, activationId) != (int)ActivationStatus.Started)
                    {
                        DeleteLocalInt(activator, activationId);
                        return;
                    }

                    try
                    {
                        if (!_activationSteps.IsDelayedImpactTargetValid(activator, target, targetLocation, ability))
                        {
                            if (_combatRecorder.IsRecording)
                                _combatRecordAbility.RecordAbilityInterrupted(activator, ability, GetCurrentHitPoints(activator) <= 0
                                    ? CombatRecordInterruptCause.Died
                                    : CombatRecordInterruptCause.Other);
                            _activationSteps.ClearAbilityActivationIdleSnapshots(activator);
                            CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, false);
                            _combatResources.CompleteAbilityStaminaCostContext(activator, ability);
                            _activationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
                            return;
                        }

                        CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, false);
                        ResolveImpact();
                        // The cooldown started before this delayed impact, so a miss can shorten it now.
                        _meleeTechnique.ApplyMissRecast(activator, ability);
                    }
                    finally
                    {
                        _activity.ClearBusy(activator);
                    }
                });
            }
            else
            {
                CancelActivation(activator, activationId, activationTelegraphIds, resumeAttackTarget, false);
                ResolveImpact();
                _recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);
                // An instant impact resolves before its cooldown starts, so a miss shortens it here.
                _meleeTechnique.ApplyMissRecast(activator, ability);
            }
        }
    }
}
