using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// How an ability's visuals reach a recipient (a part of the ability split, Readmes/MaintainabilityRefactorAbilitySplit.md),
    /// moved from <c>AbilityService</c> unchanged: <c>AbilityService</c> plays the success visual for content and the hostile
    /// impact plays it for each hit, and the hostile impact sits below <c>AbilityService</c>, so the playback is a part below
    /// both. The authored pistol shot bolts, the grip fallback of a pistol shot and the native impact animation (moved from
    /// <c>AbilityService.PlayCombatImpactAnimation</c> unchanged, so that service stays within its service limit) are visuals of
    /// the impact too.
    /// </summary>
    public class AbilityImpactVisualService : IAbilityImpactVisualService
    {
        private readonly IStealthService _stealth;
        private readonly INamedAnimationService _namedAnimation;
        private readonly IPistolAnimationService _pistolAnimation;

        public AbilityImpactVisualService(IStealthService stealth, INamedAnimationService namedAnimation, IPistolAnimationService pistolAnimation)
        {
            _stealth = stealth;
            _namedAnimation = namedAnimation;
            _pistolAnimation = pistolAnimation;
        }

        /// <summary>
        /// Shows an instant visual effect on <paramref name="target"/> to one player only, so feedback
        /// for a hidden creature never marks its position for anyone else.
        /// </summary>
        public void ShowVisualEffectToPlayer(uint player, uint target, VisualEffect visualEffect)
        {
            if (visualEffect == VisualEffect.None || !GetIsObjectValid(target) || !GetIsPC(player) || GetIsDM(player))
                return;

            PlayerPlugin.ApplyInstantVisualEffectToObject(player, target, visualEffect);
        }

        public void PlaySuccessfulImpactVisualEffect(AbilityImpactVisualEffects visuals, uint recipient)
        {
            if (visuals == null || !GetIsObjectValid(recipient) || !visuals.TryRecordRecipient(recipient))
                return;

            if (_stealth.IsConcealed(recipient))
            {
                ShowVisualEffectToPlayer(recipient, recipient, visuals.Effect);
                return;
            }

            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(visuals.Effect), recipient);
        }

        public void FireAuthoredShotBolts(uint activator, AbilityImpactTracker impact)
        {
            var beats = AuthoredShotBeats.For(impact?.Ability.AuthoredImpactAnimation);
            if (beats.Count == 0)
                return;

            var area = GetArea(activator);
            for (var beat = 0; beat < beats.Count; beat++)
            {
                var beatIndex = beat;
                // Every roll of the impact has resolved by the first beat, so each beat shows its own roll's result.
                AssignCommand(GetModule(), () => DelayCommand(beats[beatIndex], () =>
                {
                    if (!GetIsObjectValid(activator) || GetIsDead(activator) || GetArea(activator) != area)
                        return;

                    var shots = impact.ShotTargets.Where(shot => shot.Target != activator).ToList();
                    foreach (var (target, hit) in AuthoredShotBeats.ShotsOnBeat(beatIndex, beats.Count, shots))
                    {
                        if (!GetIsObjectValid(target) || GetArea(target) != area)
                            continue;

                        // A MIRV projectile leaves the effect's creator; a missed shot flies past the target.
                        AssignCommand(activator, () => ApplyEffectToObject(
                            DurationType.Instant, EffectVisualEffect(VisualEffect.Mirv_StarWars_Bolt2, nMissEffect: !hit), target));
                    }
                }));
            }
        }

        public bool TryPlayPistolShotFallback(uint activator, AbilityDetail ability)
        {
            var fallback = AbilityAnimationBinding.ShotFallback(ability, activator);
            if (fallback == PistolShotFallback.None)
                return false;

            if (fallback == PistolShotFallback.RifleShot &&
                _namedAnimation.Play(activator, AbilityAnimationBinding.RifleShot,
                    equipmentRequirement: AnimationEquipmentRequirement.Rifle) != null)
                return true;

            var gestureSeconds = ability.AuthoredImpactAnimation.Duration;
            AssignCommand(activator, () => _pistolAnimation.PlayAnimationPreservingExplicitThrow(
                activator, Animation.CastOutAnimation, 1f, gestureSeconds, immediate: true));
            return true;
        }

        public void PlayNativeImpactAnimation(uint activator, AbilityDetail trackedAbility, Animation impactAnimation, Animation animation)
        {
            // Native impact carriers must not reuse a preceding named clip's replacements.
            _namedAnimation.ReleaseForNativePlayback(activator);

            if (trackedAbility?.ImmediateNativeImpactAnimationDuration > 0f)
            {
                AssignCommand(activator, () => _pistolAnimation.PlayAnimationPreservingExplicitThrow(
                    activator, animation, 1f, trackedAbility.ImmediateNativeImpactAnimationDuration, immediate: true));
                return;
            }

            var sourceAnimationName = string.Empty;
            var replacementAnimationName = string.Empty;
            var restoreDelaySeconds = 0f;

            if (impactAnimation == Animation.Invalid && trackedAbility != null)
            {
                sourceAnimationName = trackedAbility.ImpactAnimationSourceAnimationName;
                replacementAnimationName = trackedAbility.ImpactAnimationReplacementAnimationName;
                restoreDelaySeconds = trackedAbility.ImpactAnimationRestoreDelaySeconds;
            }

            if (!string.IsNullOrWhiteSpace(sourceAnimationName) &&
                !string.IsNullOrWhiteSpace(replacementAnimationName))
            {
                AssignCommand(activator, () =>
                {
                    _pistolAnimation.PlayAnimationWithTemporaryReplacementPreservingExplicitThrow(
                        activator,
                        animation,
                        1.0f,
                        restoreDelaySeconds,
                        sourceAnimationName,
                        replacementAnimationName,
                        restoreDelaySeconds);
                });
                return;
            }

            AssignCommand(
                activator,
                () => _pistolAnimation.PlayAnimationPreservingExplicitThrow(
                    activator,
                    animation));
        }
    }
}
