using System;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The start of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat.ActivateAbility</c> unchanged: the activation id, the delay, the recast, the presentation, the geometry, the traits, the state and the first movement check. It hands the rest of the cast to the commit part.
    /// </summary>
    public class AbilityCastStartService : IAbilityCastStartService
    {
        private readonly ICombatAttackTimingService _combatAttackTiming;
        private readonly IStatService _stat;
        private readonly ICombatAbilityBonusService _combatAbilityBonus;
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly IAbilityCastPresentationService _castPresentation;
        private readonly ITelegraphService _telegraph;
        private readonly IPairedRangedTraitsService _pairedRangedTraits;
        private readonly IAbilityImpactState _impactState;
        private readonly IAbilityInterruptionService _interruption;
        private readonly IAbilityCastCommitService _castCommit;

        public AbilityCastStartService(
            ICombatAttackTimingService combatAttackTiming,
            IStatService stat,
            ICombatAbilityBonusService combatAbilityBonus,
            IAbilityActivationStepsService activationSteps,
            IAbilityCastPresentationService castPresentation,
            ITelegraphService telegraph,
            IPairedRangedTraitsService pairedRangedTraits,
            IAbilityImpactState impactState,
            IAbilityInterruptionService interruption,
            IAbilityCastCommitService castCommit)
        {
            _combatAttackTiming = combatAttackTiming;
            _stat = stat;
            _combatAbilityBonus = combatAbilityBonus;
            _activationSteps = activationSteps;
            _castPresentation = castPresentation;
            _telegraph = telegraph;
            _pairedRangedTraits = pairedRangedTraits;
            _impactState = impactState;
            _interruption = interruption;
            _castCommit = castCommit;
        }

        /// <summary>
        /// Handles casting abilities. These can be combat-related or casting-related and may or may not have a casting delay.
        /// Requirement reductions (FP, STM, etc) are applied after the casting has completed.
        /// In the event there is no casting delay, the reductions are applied immediately.
        /// </summary>
        /// <param name="activator">The creature activating the ability.</param>
        /// <param name="target">The target of the ability</param>
        /// <param name="feat">The type of feat associated with this ability.</param>
        /// <param name="ability">The ability details</param>
        /// <param name="targetLocation">The targeted location</param>
        public void ActivateAbility(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation)
        {
            WeaponAbilityTraitActivation weaponTraits = null;
            // Begin the main process
            var activationId = Guid.NewGuid().ToString();
            var activationDelay = CalculateActivationDelay(activator, target, ability);
            var recastDelay = _combatAbilityBonus.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0f);
            var position = GetPosition(activator);
            var resumeAttackTarget = _activationSteps.GetResumeAttackTarget(activator, target, ability);
            var activationTelegraphIds = _castPresentation.ProcessAnimationAndVisualEffects(activator, target, ability, targetLocation, activationDelay);
            var activationAreaTelegraphs = _telegraph.CaptureGeometry(activationTelegraphIds);
            weaponTraits = _pairedRangedTraits.CaptureWeaponAbility(activator, ability);
            SetLocalInt(activator, activationId, (int)ActivationStatus.Started);
            _impactState.SetActiveAbilityActivation(activator, new AbilityActiveActivation
            {
                ActivationId = activationId,
                Ability = ability,
                TelegraphIds = activationTelegraphIds,
                ResumeAttackTarget = resumeAttackTarget,
                WeaponTraits = weaponTraits
            });
            if (activationDelay > 0f)
                _interruption.CheckForActivationInterruption(activator, activationId, position);

            _castCommit.CommitActivation(
                activator, target, feat, ability, targetLocation, weaponTraits, activationId, activationDelay, recastDelay, position,
                resumeAttackTarget, activationTelegraphIds, activationAreaTelegraphs);
        }

        private float CalculateActivationDelay(uint activator, uint target, AbilityDetail ability)
        {
            if (ability.HasFixedActivationDelay)
                return ability.ActivationDelay(activator, target, ability.AbilityLevel);
            var delayReductionPercent = _combatAttackTiming.ConsumeNextAbilityDelayReductionPercent(activator, ability);
            if (delayReductionPercent >= 100)
                return 0f;

            var abilityDelay = ability.ActivationDelay?.Invoke(activator, target, ability.AbilityLevel) ?? 0.0f;
            var delayAdjustment = _stat.GetStatAdjustment(activator, StatType.ActivationDelayFlatAdjustment);
            var delay = Math.Max(0f, abilityDelay + delayAdjustment);

            if (delayReductionPercent > 0)
                delay *= (100 - delayReductionPercent) / 100f;

            return delay;
        }
    }
}
