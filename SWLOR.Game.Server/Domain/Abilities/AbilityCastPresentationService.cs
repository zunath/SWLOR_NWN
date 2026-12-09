using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The presentation of a cast (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat</c> unchanged: the stealth break, the facing, the sound, the casting effect, the cast animation and the targeting telegraphs.
    /// </summary>
    public class AbilityCastPresentationService : IAbilityCastPresentationService
    {
        private readonly INamedAnimationService _namedAnimation;
        private readonly IStealthService _stealth;
        private readonly IAbilityActivationStepsService _activationSteps;
        private readonly IAbilityImpactRunService _impactRun;
        private readonly IPistolAnimationService _pistolAnimation;

        public AbilityCastPresentationService(
            INamedAnimationService namedAnimation,
            IStealthService stealth,
            IAbilityActivationStepsService activationSteps,
            IAbilityImpactRunService impactRun,
            IPistolAnimationService pistolAnimation)
        {
            _namedAnimation = namedAnimation;
            _stealth = stealth;
            _activationSteps = activationSteps;
            _impactRun = impactRun;
            _pistolAnimation = pistolAnimation;
        }

        // Handles displaying animation and visual effects.
        public List<string> ProcessAnimationAndVisualEffects(uint activator, uint target, AbilityDetail ability, Location targetLocation, float delay)
        {
            /// <summary>
            /// Plays the configured activation animation without corrupting explicit throws.
            /// </summary>
            void PlayActivationAnimation(float animationLength)
            {
                // Queued generated clips must fit inside the existing cast window.
                // Explicit immediate gestures play once without delaying resumed combat.
                var authoredClip = AbilityAnimationBinding.ActivationClip(ability, activator, animationLength);
                if (authoredClip != null)
                {
                    if (ability.UsesImmediateAuthoredAnimation)
                    {
                        var duration = AbilityAnimationBinding.ImmediateDuration(ability, delay);
                        if (duration == 0f)
                            _namedAnimation.ReleaseForNativePlayback(activator);
                        else
                            _namedAnimation.Play(activator, authoredClip, duration,
                                equipmentRequirement: ability.AnimationEquipmentRequirement,
                                fitToDuration: ability.FitsAuthoredAnimationToCastWindow);
                    }
                    else
                        _namedAnimation.Queue(activator, authoredClip, Math.Max(authoredClip.Duration, animationLength), ability.AnimationEquipmentRequirement);
                    return;
                }

                // Native fallback (or an omitted incompatible gesture) must release any previous authored pose.
                _namedAnimation.ReleaseForNativePlayback(activator);
                if (AbilityAnimationBinding.ActivationType(ability, activator, animationLength) == Animation.Invalid)
                    return;

                // Like the skipped gesture it replaces, the fallback must not occupy the action queue.
                if (AbilityAnimationBinding.UsesGestureFallback(ability))
                {
                    var fallbackLength = Math.Max(animationLength, ability.AuthoredAnimation?.Duration ?? 0f);
                    AssignCommand(activator, () => _pistolAnimation.PlayAnimationPreservingExplicitThrow(
                        activator,
                        AbilityAnimationBinding.ActivationType(ability, activator, animationLength),
                        1.0f,
                        fallbackLength,
                        immediate: true,
                        releaseAuthoredPose: false));
                    return;
                }

                var sourceAnimationName = ability.AnimationSourceAnimationName;
                var replacementAnimationName = ability.AnimationReplacementAnimationName;

                if (!string.IsNullOrWhiteSpace(sourceAnimationName) &&
                    !string.IsNullOrWhiteSpace(replacementAnimationName))
                {
                    AssignCommand(activator, () =>
                    {
                        _pistolAnimation.PlayAnimationWithTemporaryReplacementPreservingExplicitThrow(
                            activator,
                            AbilityAnimationBinding.ActivationType(ability, activator, animationLength),
                            1.0f,
                            animationLength,
                            sourceAnimationName,
                            replacementAnimationName,
                            ability.AnimationRestoreDelaySeconds);
                    });
                    return;
                }

                AssignCommand(
                    activator,
                    () => _pistolAnimation.PlayAnimationPreservingExplicitThrow(
                        activator,
                        AbilityAnimationBinding.ActivationType(ability, activator, animationLength),
                        1.0f,
                        animationLength));
            }

            // Force out of stealth unless the activation must inspect or toggle the current
            // stealth mode when its impact runs.
            if (!ability.PreservesStealthDuringActivation &&
                GetActionMode(activator, ActionMode.Stealth))
                SetActionMode(activator, ActionMode.Stealth, false);

            AssignCommand(activator, () =>
            {
                if (GetIsPC(activator))
                    ClearAllActions();
                else
                    ClearAllActions(true);
            });

            if (GetIsObjectValid(target) && target != activator)
            {
                BiowarePosition.TurnToFaceObject(target, activator);
            }
            else if (GetIsObjectValid(GetAreaFromLocation(targetLocation)))
            {
                BiowarePosition.TurnToFaceLocation(targetLocation, activator);
            }

            _impactRun.PlayAbilitySound(activator, ability.ActivationSound);

            // Display a casting visual effect if one has been specified. A hidden activator's
            // casting effect would mark its position, so it is skipped while hidden.
            if (ability.ActivationVisualEffect != VisualEffect.None && !_stealth.IsConcealed(activator))
            {
                var vfx = TagEffect(EffectVisualEffect(ability.ActivationVisualEffect), "ACTIVATION_VFX");
                ApplyEffectToObject(DurationType.Temporary, vfx, activator, delay + 0.2f);
            }

            // Casted types play an animation of casting.
            if (ability.ActivationType == AbilityActivationType.Casted &&
                AbilityAnimationBinding.ActivationType(ability, activator) != Animation.Invalid)
            {
                var animationLength = delay - 0.2f;
                if (animationLength < 0f)
                    animationLength = 0f;

                PlayActivationAnimation(animationLength);
            }

            return _activationSteps.DisplayActivationTargetingTelegraphs(activator, target, targetLocation, ability, delay);
        }
    }
}
