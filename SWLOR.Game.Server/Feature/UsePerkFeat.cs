using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using SWLOR.Game.Server.Composition;
using static SWLOR.Game.Server.Composition.GameServices;
using static SWLOR.Game.Server.Domain.Combat.CombatQueuedWeaponAbilityService;

namespace SWLOR.Game.Server.Feature
{
    public static class UsePerkFeat
    {
        private const string HeldHostileAbilityPressName = "HELD_HOSTILE_ABILITY_PRESS";

        private static (uint Target, Location TargetLocation) ResolveAbilityTarget(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!ability.UsesActiveAttackTarget)
                return (target, targetLocation);

            var attackTarget = GetAttackTarget(activator);
            if (!GetIsObjectValid(attackTarget))
                return (OBJECT_INVALID, targetLocation);

            return (attackTarget, GetLocation(attackTarget));
        }

        public static bool SuppressesAutoAttacks(uint activator) =>
            AbilityImpactState.TryGetActiveAbilityActivation(activator, out var activation) &&
            activation.Ability.SuppressesAutoAttacks &&
            GetLocalInt(activator, activation.ActivationId) == (int)ActivationStatus.Started;

        /// <summary>
        /// Interrupts a cast or channel because an interrupting attack hit its creature, and shows nearby players it worked.
        /// </summary>
        public static bool InterruptAbilityActivationFromHit(uint target)
        {
            if (!AbilityInterruption.InterruptAbilityActivation(target))
                return false;

            Messaging.FloatTextNearbyToPlayers(target, ColorToken.Combat("Interrupted!"));
            return true;
        }

        /// <summary>
        /// When a creature uses any feat, this will check and see if the feat is registered with the perk system.
        /// If it is, requirements to use the feat will be checked and then the ability will activate.
        /// If there are errors at any point in this process, the creature will be notified and the execution will end.
        /// </summary>
        [NWNEventHandler(ScriptName.OnFeatUseBefore)]
        public static void UseFeat()
        {
            var activator = OBJECT_SELF;
            var target = StringToObject(EventsPlugin.GetEventData("TARGET_OBJECT_ID"));
            var targetArea = StringToObject(EventsPlugin.GetEventData("AREA_OBJECT_ID"));
            var targetPosition = Vector3(
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_X")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Y")),
                (float)Convert.ToDouble(EventsPlugin.GetEventData("TARGET_POSITION_Z"))
            );

            // If we have a valid target, use its position
            if (GetIsObjectValid(target))
            {
                targetPosition = GetPosition(target);
            }

            var targetLocation = Location(targetArea, targetPosition, 0.0f);

            var feat = (FeatType)Convert.ToInt32(EventsPlugin.GetEventData("FEAT_ID"));
            if (QuickCastFeatMap.IsAlias(feat))
            {
                EventsPlugin.SkipEvent();
                if (!QuickCast.TryCast(activator, feat, out var error) && !string.IsNullOrWhiteSpace(error))
                    SendMessageToPC(activator, error);
                return;
            }
            if (GameServices.Performance.IsModeFeat(activator, feat))
            {
                EventsPlugin.SkipEvent();
                GameServices.Performance.HandleInput(activator, feat);
                return;
            }
            TryUseAbility(activator, target, feat, targetLocation, true);
        }

        public static bool TryUseAbility(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            bool skipNativeEvent = false)
        {
            if (!AbilityCatalog.IsFeatRegistered(feat))
                return false;

            var ability = AbilityCatalog.GetAbilityDetail(feat);
            if (skipNativeEvent)
                EventsPlugin.SkipEvent();

            (target, targetLocation) = ResolveAbilityTarget(
                activator,
                target,
                targetLocation,
                ability);

            // Creature cannot use the feat.
            var effectivePerkLevel =
                ability.EffectiveLevelPerkType == PerkType.Invalid
                    ? 1 // If there's not an associated perk, default level to 1.
                    : Perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);

            // Weapon abilities are queued for the next time the activator's attack lands on an enemy.
            if (ability.ActivationType == AbilityActivationType.Weapon)
            {
                if (AbilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(activator);
                    var executeQueue = ability.ActivationAction == null ||
                                       ability.ActivationAction.Invoke(
                                           activator,
                                           target,
                                           ability.AbilityLevel,
                                           targetLocation);
                    if (!executeQueue)
                    {
                        GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityActivationBonuses(activator);
                        GameServices.CombatQueuedAbilityBonus.ClearQueuedWeaponAbilityAttemptBonuses(activator);
                        AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                        return true;
                    }

                    if(ability.DisplaysActivationMessage)
                        Messaging.SendMessageNearbyToPlayers(
                            activator,
                            receiver => $"{PlayerName.GetDisplayName(receiver, activator)} queues {ability.Name} for the next attack.");
                    QueueWeaponAbility(activator, target, ability, feat);
                    GameServices.CombatAbilityActivation.TrackQueuedWeaponAbilityUse(activator, ability);
                    return true;
                }
            }
            // All other abilities are funneled through the same process.
            else
            {
                if (AbilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    if (GetIsObjectValid(target) && target != activator)
                    {
                        if (ability.DisplaysActivationMessage)
                            Messaging.SendMessageNearbyToPlayers(
                                activator,
                                receiver => $"{PlayerName.GetDisplayName(receiver, activator)} readies {ability.Name} on {PlayerName.GetDisplayName(receiver, target)}.");
                    }
                    else
                    {
                        if (ability.DisplaysActivationMessage)
                            Messaging.SendMessageNearbyToPlayers(
                                activator,
                                receiver => $"{PlayerName.GetDisplayName(receiver, activator)} readies {ability.Name}.");
                    }

                    ActivateAbility(activator, target, feat, ability, targetLocation);
                    return true;
                }
            }

            if (CombatRecorder.IsRecording)
                CombatRecordAbility.RecordAbilityDenied(activator, target, ability, feat, AbilityActivation.GetLastActivationDenialReason(), false);
            return false;
        }

        /// <summary>
        /// Holds a hostile ability used during the shared hostile ability delay and uses it when the
        /// delay ends, so a quick second press isn't refused. A later press replaces the held one, which
        /// is checked again when it is used. A hostile ability used outside the delay starts it.
        /// </summary>
        /// <returns>true if the ability is held, false if it can be used now.</returns>
        private static bool HoldForHostileAbilityDelay(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!ability.IsHostileAbility)
                return false;

            // Every hostile press replaces a held one, including one whose delay ended a moment
            // before its timer ran.
            var press = GetLocalInt(activator, HeldHostileAbilityPressName) + 1;
            SetLocalInt(activator, HeldHostileAbilityPressName, press);

            var remaining = HostileAbilityDelay.GetRemainingSeconds(activator);
            if (remaining <= 0f)
            {
                HostileAbilityDelay.Start(activator);
                return false;
            }

            AssignCommand(activator, () => DelayCommand(remaining, () =>
            {
                if (GetLocalInt(activator, HeldHostileAbilityPressName) == press)
                    TryUseAbility(activator, target, feat, targetLocation);
            }));
            return true;
        }

        private static void PlayAbilitySound(uint activator, string soundResref)
        {
            if (!GetIsObjectValid(activator) ||
                string.IsNullOrWhiteSpace(soundResref))
            {
                return;
            }

            // PlaySound is queued as an action on the activator, so it is dropped by the
            // ClearAllActions/animation/attack-resume actions around an ability. Send the
            // sound straight to each nearby player instead.
            const float HearingRange = 30f;

            if (GetIsPC(activator))
                PlayerPlugin.PlaySound(activator, soundResref, activator);

            // A hidden activator hears its own ability; nobody nearby does.
            if (Stealth.IsConcealed(activator))
                return;

            var nth = 1;
            var nearby = GetNearestCreature(CreatureType.PlayerCharacter, 1, activator, nth);
            while (GetIsObjectValid(nearby) && GetDistanceBetween(activator, nearby) <= HearingRange)
            {
                if (nearby != activator)
                    PlayerPlugin.PlaySound(nearby, soundResref, activator);

                nth++;
                nearby = GetNearestCreature(CreatureType.PlayerCharacter, 1, activator, nth);
            }
        }

        /// <summary>
        /// Runs an ability's impact with its activation-marker snapshots, applies completion
        /// effects, and releases impact tracking and stamina context even if execution fails.
        /// </summary>
        private static void ExecuteAbilityImpact(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation,
            IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs = null,
            WeaponAbilityTraitActivation weaponTraits = null)
        {
            var impactEnded = false;
            using var recorderAttribution = CombatRecorder.BeginAbilityAttribution(activator, ability, feat);
            try
            {
                PlayAbilitySound(activator, ability.ImpactSound);
                AbilityImpactLifecycle.BeginAbilityImpact(
                    activator,
                    ability,
                    activationAreaTelegraphs: activationAreaTelegraphs, weaponTraits: weaponTraits);
                ability.ImpactAction?.Invoke(activator, target, ability.AbilityLevel, targetLocation);
                var summary = AbilityImpactLifecycle.EndAbilityImpact(activator);
                impactEnded = true;
                if (CombatRecorder.IsRecording)
                    CombatRecordAbility.RecordAbilityImpact(activator, target, targetLocation, ability, feat, summary);

                GameServices.CombatAbilityActivation.ApplyAbilityActivatedEffects(activator, target, feat, ability, summary);
                GameServices.CombatAbilityHitRiders.ApplyAbilityImpactEffects(activator, summary);

                if (!GetIsPC(activator))
                {
                    GameServices.MimicryWitness.OnCreatureAbilityUsed(activator, feat);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    AbilityImpactLifecycle.AbortAbilityImpact(activator);
                }

                GameServices.CombatResources.CompleteAbilityStaminaCostContext(activator, ability);
                MeleeTechnique.AbortActivation(activator);
            }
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
        private static void ActivateAbility(
            uint activator,
            uint target,
            FeatType feat,
            AbilityDetail ability,
            Location targetLocation)
        {
            WeaponAbilityTraitActivation weaponTraits = null;
            float CalculateActivationDelay()
            {
                if (ability.HasFixedActivationDelay)
                    return ability.ActivationDelay(activator, target, ability.AbilityLevel);
                var delayReductionPercent = GameServices.CombatAttackTiming.ConsumeNextAbilityDelayReductionPercent(activator, ability);
                if (delayReductionPercent >= 100)
                    return 0f;

                var abilityDelay = ability.ActivationDelay?.Invoke(activator, target, ability.AbilityLevel) ?? 0.0f;
                var delayAdjustment = Stat.GetStatAdjustment(activator, StatType.ActivationDelayFlatAdjustment);
                var delay = Math.Max(0f, abilityDelay + delayAdjustment);

                if (delayReductionPercent > 0)
                    delay *= (100 - delayReductionPercent) / 100f;

                return delay;
            }

            // Handles displaying animation and visual effects.
            List<string> ProcessAnimationAndVisualEffects(float delay)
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
                                NamedAnimation.ReleaseForNativePlayback(activator);
                            else
                                NamedAnimation.Play(activator, authoredClip, duration,
                                    equipmentRequirement: ability.AnimationEquipmentRequirement,
                                    fitToDuration: ability.FitsAuthoredAnimationToCastWindow);
                        }
                        else
                            NamedAnimation.Queue(activator, authoredClip, Math.Max(authoredClip.Duration, animationLength), ability.AnimationEquipmentRequirement);
                        return;
                    }

                    // Native fallback (or an omitted incompatible gesture) must release any previous authored pose.
                    NamedAnimation.ReleaseForNativePlayback(activator);
                    if (AbilityAnimationBinding.ActivationType(ability, activator, animationLength) == Animation.Invalid)
                        return;

                    // Like the skipped gesture it replaces, the fallback must not occupy the action queue.
                    if (AbilityAnimationBinding.UsesGestureFallback(ability))
                    {
                        var fallbackLength = Math.Max(animationLength, ability.AuthoredAnimation?.Duration ?? 0f);
                        AssignCommand(activator, () => PistolAnimationRemap.PlayAnimationPreservingExplicitThrow(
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
                            PistolAnimationRemap.PlayAnimationWithTemporaryReplacementPreservingExplicitThrow(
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
                        () => PistolAnimationRemap.PlayAnimationPreservingExplicitThrow(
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

                PlayAbilitySound(activator, ability.ActivationSound);

                // Display a casting visual effect if one has been specified. A hidden activator's
                // casting effect would mark its position, so it is skipped while hidden.
                if (ability.ActivationVisualEffect != VisualEffect.None && !Stealth.IsConcealed(activator))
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

                return AbilityActivationSteps.DisplayActivationTargetingTelegraphs(activator, target, targetLocation, ability, delay);
            }

            // Recursive function which checks if player has moved since starting the casting.
            void CheckForActivationInterruption(string activationId, Vector3 originalPosition, bool repeat = true)
            {
                if (!GetIsPC(activator)) return;

                // Completed and externally interrupted abilities should no longer run.
                var status = GetLocalInt(activator, activationId);
                if (status != (int)ActivationStatus.Started) return;

                var currentPosition = GetPosition(activator);

                if (currentPosition.X != originalPosition.X ||
                    currentPosition.Y != originalPosition.Y ||
                    currentPosition.Z != originalPosition.Z)
                {
                    AbilityInterruption.InterruptAbilityActivation(activator, activationId, CombatRecordInterruptCause.Moved, OBJECT_INVALID);
                    return;
                }

                if (repeat)
                    DelayCommand(0.5f, () => CheckForActivationInterruption(activationId, originalPosition));
            }

            /// <summary>
            /// Completes or cancels a finished activation, retaining its marker snapshots
            /// for the impact footprint, including impacts with a separate delay.
            /// </summary>
            void CompleteActivation(
                string activationId,
                float abilityRecastDelay,
                uint resumeAttackTarget,
                List<string> activationTelegraphIds,
                IReadOnlyList<TelegraphGeometry> activationAreaTelegraphs)
            {
                void CancelActivation(bool resumeAttack)
                {
                    AbilityActivationSteps.ClearActiveAbilityActivation(activator, activationId);
                    DeleteLocalInt(activator, activationId);
                    AbilityActivationSteps.CancelActivationTargetingTelegraphs(activationTelegraphIds);

                    if (resumeAttack)
                        AbilityActivationSteps.ResumeAttack(activator, resumeAttackTarget);
                }

                // Interrupted activations were already fully released (busy cleared, channel effects
                // ended, attack resumed) the moment the interruption was detected, and the activator
                // may have started a new activation since - don't clear that one's busy state.
                if (GetLocalInt(activator, activationId) == (int)ActivationStatus.Interrupted)
                {
                    AbilityActivationSteps.ClearActiveAbilityActivation(activator, activationId);
                    DeleteLocalInt(activator, activationId);
                    return;
                }

                Activity.ClearBusy(activator);

                // Activator died during casting. Cancel the activation.
                var activatorIsAlive = GetCurrentHitPoints(activator) > 0;
                if (!activatorIsAlive)
                {
                    if (CombatRecorder.IsRecording)
                        CombatRecordAbility.RecordAbilityInterrupted(activator, ability, CombatRecordInterruptCause.Died);
                    if (AbilityAnimationBinding.ActivationClip(ability, GetIsPC(activator)) != null)
                        NamedAnimation.Stop(activator);
                    AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                    CancelActivation(false);
                    return;
                }

                // Channeled abilities applied their impact, costs, and recast when the channel
                // started; completing the channel only releases the activator.
                if (ability.IsChanneled)
                {
                    AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                    CancelActivation(true);
                    return;
                }

                if (ability.IsHostileAbility &&
                    CompanionTargetAuthority.IsRegisteredCompanion(activator) &&
                    !CompanionTargetAuthority.IsHostileAbilityTargetAuthorized(activator, ability, target))
                {
                    if (CombatRecorder.IsRecording)
                        CombatRecordAbility.RecordAbilityInterrupted(activator, ability, CombatRecordInterruptCause.Other);
                    AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                    CancelActivation(true);
                    return;
                }

                var effectivePerkLevel =
                    ability.EffectiveLevelPerkType == PerkType.Invalid
                        ? 1
                        : Perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);

                if (!AbilityActivation.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (CombatRecorder.IsRecording)
                        CombatRecordAbility.RecordAbilityDenied(activator, target, ability, feat, AbilityActivation.GetLastActivationDenialReason(), true);
                    AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                    CancelActivation(true);
                    return;
                }

                AbilityActivationSteps.ApplyRequirementEffects(activator, target, ability, feat);
                AbilityActivationSteps.HandleStealthBreaking(activator, ability);

                /// <summary>
                /// Executes the validated impact and resumes combat, reusing activation
                /// geometry so the impact cannot follow a target that dodged the warning.
                /// </summary>
                void ResolveImpact()
                {
                    ExecuteAbilityImpact(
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
                            AbilityActivationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f)));
                    else
                        AbilityActivationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);

                    // If this is an attack make the NPC react.
                    if (GetIsObjectValid(target) && target != activator)
                    {
                        EnmityAttack.AttackHighestEnmityTarget(target);
                    }
                }

                if (ability.ImpactDelay > 0f)
                {
                    if (!AbilityImpactState.TryGetActiveAbilityActivation(activator, out var delayedActivation) ||
                        delayedActivation.ActivationId != activationId)
                    {
                        AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                        DeleteLocalInt(activator, activationId);
                        AbilityActivationSteps.CancelActivationTargetingTelegraphs(activationTelegraphIds);
                        GameServices.CombatResources.CompleteAbilityStaminaCostContext(activator, ability);
                        AbilityActivationSteps.ResumeAttack(activator, resumeAttackTarget);
                        return;
                    }

                    delayedActivation.IsAwaitingImpact = true;
                    Recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);
                    Activity.SetBusy(activator, ActivityStatusType.AbilityActivation);
                    DelayCommand(ability.ImpactDelay, () =>
                    {
                        if (!AbilityImpactState.TryGetActiveAbilityActivation(activator, out var pendingActivation) ||
                            pendingActivation.ActivationId != activationId ||
                            GetLocalInt(activator, activationId) != (int)ActivationStatus.Started)
                        {
                            DeleteLocalInt(activator, activationId);
                            return;
                        }

                        try
                        {
                            if (!AbilityActivationSteps.IsDelayedImpactTargetValid(activator, target, targetLocation, ability))
                            {
                                if (CombatRecorder.IsRecording)
                                    CombatRecordAbility.RecordAbilityInterrupted(activator, ability, GetCurrentHitPoints(activator) <= 0
                                        ? CombatRecordInterruptCause.Died
                                        : CombatRecordInterruptCause.Other);
                                AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                                CancelActivation(false);
                                GameServices.CombatResources.CompleteAbilityStaminaCostContext(activator, ability);
                                AbilityActivationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
                                return;
                            }

                            CancelActivation(false);
                            ResolveImpact();
                        }
                        finally
                        {
                            Activity.ClearBusy(activator);
                        }
                    });
                }
                else
                {
                    CancelActivation(false);
                    ResolveImpact();
                    Recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);
                }
            }

            // Begin the main process
            var activationId = Guid.NewGuid().ToString();
            var activationDelay = CalculateActivationDelay();
            var recastDelay = GameServices.CombatAbilityBonus.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0f);
            var position = GetPosition(activator);
            var resumeAttackTarget = AbilityActivationSteps.GetResumeAttackTarget(activator, target, ability);
            var activationTelegraphIds = ProcessAnimationAndVisualEffects(activationDelay);
            var activationAreaTelegraphs = Telegraph.CaptureGeometry(activationTelegraphIds);
            weaponTraits = PairedRangedTraits.CaptureWeaponAbility(activator, ability);
            SetLocalInt(activator, activationId, (int)ActivationStatus.Started);
            AbilityImpactState.SetActiveAbilityActivation(activator, new AbilityActiveActivation
            {
                ActivationId = activationId,
                Ability = ability,
                TelegraphIds = activationTelegraphIds,
                ResumeAttackTarget = resumeAttackTarget,
                WeaponTraits = weaponTraits
            });
            if (activationDelay > 0f)
                CheckForActivationInterruption(activationId, position);

            var executeImpact = ability.ActivationAction == null
                ? true
                : ability.ActivationAction?.Invoke(activator, target, ability.AbilityLevel, targetLocation);

            if (executeImpact != true)
            {
                // Turning a toggled stance off ends the activation but is still a use.
                if (CombatRecorder.IsRecording && CombatRecordAbility.TakeToggleDeactivation(activator))
                    CombatRecordAbility.RecordAbilityCast(activator, target, targetLocation, ability, feat, 0f, isToggleOff: true);
                AbilityActivationSteps.ClearAbilityActivationIdleSnapshots(activator);
                AbilityActivationSteps.ClearActiveAbilityActivation(activator, activationId);
                DeleteLocalInt(activator, activationId);
                AbilityActivationSteps.CancelActivationTargetingTelegraphs(activationTelegraphIds);
                AbilityActivationSteps.ResumeAttack(activator, resumeAttackTarget);
                return;
            }

            MeleeTechnique.HoldSetupForCast(activator, target, ability, activationId);

            if (CombatRecorder.IsRecording)
                CombatRecordAbility.RecordAbilityCast(activator, target, targetLocation, ability, feat, activationDelay);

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
                AbilityActivationSteps.ApplyRequirementEffects(activator, target, ability, feat);
                AbilityActivationSteps.HandleStealthBreaking(activator, ability);
                ExecuteAbilityImpact(
                    activator,
                    target,
                    feat,
                    ability,
                    targetLocation,
                    activationAreaTelegraphs, weaponTraits);
                Recast.ApplyRecastDelay(activator, ability.RecastGroup, recastDelay);
            }

            // A synchronous interruption already released the activation; only its marker remains.
            if (GetLocalInt(activator, activationId) != (int)ActivationStatus.Started)
            {
                AbilityActivationSteps.ClearActiveAbilityActivation(activator, activationId);
                DeleteLocalInt(activator, activationId);
                return;
            }
            Activity.SetBusy(activator, ActivityStatusType.AbilityActivation);
            DelayCommand(activationDelay, () =>
            {
                // A short cast can finish before the periodic movement check. Recheck at
                // completion before spending resources or applying impact; instant abilities
                // have no stationary casting period.
                if (activationDelay > 0f)
                    CheckForActivationInterruption(activationId, position, repeat: false);

                CompleteActivation(
                    activationId, recastDelay, resumeAttackTarget, activationTelegraphIds, activationAreaTelegraphs);
            });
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
        private static void QueueWeaponAbility(uint activator, uint target, AbilityDetail ability, FeatType feat)
        {
            if (CombatRecorder.IsRecording)
                CombatRecordAbility.RecordAbilityQueued(activator, target, ability, feat);

            AbilityImpactState.RemoveQueuedWeaponAttack(activator);
            AbilityImpactState.RemoveQueuedWeaponTraits(activator);
            var abilityId = Guid.NewGuid().ToString();
            var resumeAttackTarget = AbilityActivationSteps.GetResumeAttackTarget(activator, target, ability);

            CombatQueuedWeaponAbility.RestoreQueuedAbilityFeedback(activator);

            // Assign local variables which will be picked up on the next weapon OnHit event by this player.
            SetLocalString(activator, ActiveAbilityIdName, abilityId);
            SetLocalInt(activator, ActiveAbilityFeatIdName, (int)feat);
            SetLocalInt(activator, ActiveAbilityEffectivePerkLevelName, ability.AbilityLevel);
            CombatQueuedWeaponAbility.SuppressQueuedAbilityFeedback(activator);

            QueuedAttackAnimation.Begin(activator, AbilityAnimationBinding.QueuedClip(ability, activator));

            var weaponTraits = PairedRangedTraits.CaptureWeaponAbility(activator, ability);
            if (weaponTraits != null) AbilityImpactState.SetQueuedWeaponTraits(activator, weaponTraits);

            AbilityActivationSteps.ApplyRequirementEffects(activator, target, ability, feat);
            PairedRangedTraits.CommitWeaponAbility(activator, ability, weaponTraits);

            var abilityRecastDelay = GameServices.CombatAbilityBonus.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0.0f);
            Recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);

            // Activator must attack within 30 seconds after queueing or else it wears off.
            DelayCommand(30.0f, () =>
            {
                CombatWeaponAbilityDequeue.DequeueWeaponAbility(activator, ability.DisplaysActivationMessage, abilityId);
            });

            // Weapon abilities are queued for the next hit, so AI users need to resume attacking.
            AbilityActivationSteps.ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
        }

        /// <summary>
        /// When a player's weapon hits a target, if an ability is queued, that ability will be executed.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemHit)]
        public static void ProcessQueuedWeaponAbility()
        {
            ResolveQueuedWeaponAbilityHit(OBJECT_SELF, GetSpellTargetObject(), GetSpellCastItem());
        }

        /// <summary>Shared native/scripted weapon-hit entry point; the reserved launcher owns the ability.</summary>
        public static void ResolveQueuedWeaponAbilityHit(uint activator, uint target, uint item)
            => ResolveQueuedWeaponAbilityHitCore(activator, target, item, null, null, null);

        /// <summary>Captures one launched replacement without allowing its arrival to consume a later queue.</summary>
        public static Action CaptureQueuedWeaponAbilityHit(uint activator, uint target, uint item, Action beforeImpact = null)
        {
            if (!GetIsObjectValid(activator) ||
                !AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var reservation)) return null;
            var abilityId = GetLocalString(activator, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId)) return null;
            var launchArea = GetArea(activator);
            return () =>
            {
                if (!AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var currentReservation) ||
                    !ReferenceEquals(currentReservation, reservation)) return;
                if (!GetIsObjectValid(activator))
                {
                    AbilityImpactState.RemoveQueuedWeaponAttack(activator);
                    return;
                }
                if (GetLocalString(activator, ActiveAbilityIdName) != abilityId) return;
                if (GetIsDead(activator) || GetCurrentHitPoints(activator) <= 0 || GetArea(activator) != launchArea ||
                    !GetIsObjectValid(target) || GetIsDead(target) || GetArea(target) != launchArea)
                {
                    // The readied ability remains available after a discarded projectile,
                    // but its old launcher must not reserve every later attack.
                    AbilityImpactState.RemoveQueuedWeaponAttack(activator);
                    return;
                }
                ResolveQueuedWeaponAbilityHitCore(activator, target, item, abilityId, reservation, beforeImpact);
            };
        }

        private static void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item,
            string expectedAbilityId, AbilityQueuedWeaponAttack expectedReservation, Action beforeImpact)
        {
            if (!GetIsObjectValid(activator)) return;
            if (expectedAbilityId != null && GetLocalString(activator, ActiveAbilityIdName) != expectedAbilityId) return;

            var targetLocation = GetLocation(target);

            if (expectedReservation != null &&
                (!AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var currentReservation) ||
                 !ReferenceEquals(currentReservation, expectedReservation))) return;
            if (AbilityImpactState.TryGetQueuedWeaponAttack(activator, out var reservation))
            {
                if (reservation.Weapon != item &&
                    (reservation.Projectile == OBJECT_INVALID || reservation.Projectile != item))
                    return;

                // Ability damage and scaling come from the launcher, even when its projectile
                // delivered the callback. Another hand's item cannot consume this reservation.
                item = reservation.Weapon;
            }

            // If this method was triggered by our own armor (from getting hit), return.
            if (GetBaseItemType(item) == BaseItem.Armor) return;

            var activeAbilityEffectivePerkLevel = GetLocalInt(activator, ActiveAbilityEffectivePerkLevelName);

            if (!CombatQueuedWeaponAbility.TryGetQueuedWeaponAbility(activator, out var abilityDetail))
                return;

            var activeWeaponAbility = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!GameServices.CombatQueries.CanItemTriggerWeaponAbility(item, abilityDetail.SkillType))
                return;

            beforeImpact?.Invoke();
            AbilityActivationSteps.HandleStealthBreaking(activator, abilityDetail);
            var impactEnded = false;
            using var recorderAttribution = CombatRecorder.BeginAbilityAttribution(activator, abilityDetail, activeWeaponAbility);
            try
            {
                AbilityImpactState.TryGetQueuedWeaponTraits(activator, out var weaponTraits);
                // Ranged item_on_hit arrives through ammunition. The reserved attack
                // weapon, rather than that projectile, owns this activation's budget.
                if (weaponTraits != null && reservation != null)
                    weaponTraits.PrimaryWeapon = reservation.Weapon;
                AbilityImpactLifecycle.BeginAbilityImpact(activator, abilityDetail, triggeringWeapon: item,
                    triggeringWeaponDamage: reservation?.TriggeringWeaponDamage,
                    triggeringWeaponDamageType: reservation?.TriggeringWeaponDamageType,
                    weaponTraits: weaponTraits);
                abilityDetail.ImpactAction?.Invoke(activator, target, activeAbilityEffectivePerkLevel, targetLocation);
                var summary = AbilityImpactLifecycle.EndAbilityImpact(activator);
                impactEnded = true;
                if (CombatRecorder.IsRecording)
                    CombatRecordAbility.RecordAbilityImpact(activator, target, targetLocation, abilityDetail, activeWeaponAbility, summary);
                GameServices.CombatAbilityActivation.ApplyAbilityActivatedEffects(activator, target, activeWeaponAbility, abilityDetail, summary);
                GameServices.CombatAbilityHitRiders.ApplyAbilityImpactEffects(activator, summary);

                if (!GetIsPC(activator))
                {
                    GameServices.MimicryWitness.OnCreatureAbilityUsed(activator, activeWeaponAbility);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    AbilityImpactLifecycle.AbortAbilityImpact(activator);
                }

                GameServices.CombatResources.CompleteAbilityStaminaCostContext(activator, abilityDetail);
                AbilityImpactState.RemoveQueuedWeaponAttack(activator);
                AbilityImpactState.RemoveQueuedWeaponTraits(activator);
                QueuedAttackAnimation.Stop(activator);
                DeleteLocalString(activator, ActiveAbilityIdName);
                DeleteLocalInt(activator, ActiveAbilityFeatIdName);
                DeleteLocalInt(activator, ActiveAbilityEffectivePerkLevelName);
                DelayCommand(0.2f, () => CombatQueuedWeaponAbility.RestoreQueuedAbilityFeedbackIfNoQueuedAbility(activator));
            }
        }
    }
}
