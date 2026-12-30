using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.ActivityService;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.CombatRecorderService;
using SWLOR.Game.Server.Service.CompanionControlService;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.Game.Server.Service.TelegraphService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature
{
    public static class UsePerkFeat
    {
        private enum ActivationStatus
        {
            Invalid = 0,
            Started = 1,
            Interrupted = 2,
            Completed = 3
        }

        private sealed class ActiveAbilityActivation
        {
            public string ActivationId { get; init; }
            public AbilityDetail Ability { get; init; }
            public List<string> TelegraphIds { get; init; }
            public uint ResumeAttackTarget { get; init; }
            public bool IsAwaitingImpact { get; set; }
            public WeaponAbilityTraitActivation WeaponTraits { get; init; }
            public ActivationGesture Gesture { get; init; }
        }

        /// <summary>The animation playback one activation started, so ending that activation stops nothing else.</summary>
        private sealed class ActivationGesture
        {
            // Null until a queued clip starts, or when the activation plays nothing it owns.
            public string PlaybackToken { get; set; }
        }

        // Variable names for queued abilities.
        private const string ActiveAbilityIdName = "ACTIVE_ABILITY_ID";
        private const string ActiveAbilityFeatIdName = "ACTIVE_ABILITY_FEAT_ID";
        private const string ActiveAbilityEffectivePerkLevelName = "ACTIVE_ABILITY_EFFECTIVE_PERK_LEVEL";
        private const string ActiveAbilityWeaponIneffectiveFeedbackSuppressedName = "ACTIVE_ABILITY_WEAPON_INEFFECTIVE_FEEDBACK_SUPPRESSED";
        private const string ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName = "ACTIVE_ABILITY_WEAPON_INEFFECTIVE_FEEDBACK_WAS_HIDDEN";
        private const string HeldHostileAbilityPressName = "HELD_HOSTILE_ABILITY_PRESS";
        private static readonly Dictionary<uint, ActiveAbilityActivation> _activeAbilityActivations = new();
        private static readonly Dictionary<uint, WeaponAbilityTraitActivation> _queuedWeaponTraits = new();

        public static WeaponAbilityTraitActivation GetActiveWeaponTraits(uint actor) =>
            _activeAbilityActivations.TryGetValue(actor, out var active) ? active.WeaponTraits : null;

        public static int GetQueuedWeaponTraitAccuracy(uint actor) =>
            _queuedWeaponTraits.TryGetValue(actor, out var traits) && traits.IsCommitted ? traits.Snapshot.AccuracyAdjustment : 0;
        private sealed class QueuedWeaponAttackReservation
        {
            public int AttackIndex { get; init; }
            public uint Weapon { get; init; }
            public uint Target { get; init; } = OBJECT_INVALID;
            // Captured paired shots report their own arrival or discard.
            public bool IsCaptured { get; set; }
            // Set once a native hit can no longer arrive; see ReservedHitArrivalMarginSeconds.
            public bool CanNoLongerArrive { get; set; }
            public uint Projectile { get; init; } = OBJECT_INVALID;
            public int? TriggeringWeaponDamage { get; init; }
            public CombatDamageType? TriggeringWeaponDamageType { get; init; }
            public bool IsCurrentAttack { get; set; } = true;
        }
        private static readonly Dictionary<uint, QueuedWeaponAttackReservation> _queuedWeaponAttacks = new();
        // Queues cancelled (by a control or by expiring) while their reserved attack was already made;
        // cleared when that attack resolves or is discarded.
        private static readonly Dictionary<uint, string> _cancelledQueuedWeaponAbilities = new();
        // Creatures whose queued weapon ability hit is being applied right now.
        private static readonly HashSet<uint> _resolvingQueuedWeaponAbilities = new();

        private static uint GetResumeAttackTarget(uint activator, uint target, AbilityDetail ability)
        {
            if (CompanionControl.IsRegisteredCompanion(activator))
                return CompanionControl.PeekAuthorizedTarget(activator);

            // Check the queue before activation clears it; a canceled attack can retain its target.
            var attackTarget = ActionInterruption.GetQueuedAttackTarget(activator);
            if (GetIsObjectValid(attackTarget))
                return attackTarget;

            if (!GetIsPC(activator))
            {
                var enmityTarget = Enmity.GetHighestEnmityAttackTarget(activator);
                if (GetIsObjectValid(enmityTarget))
                    return enmityTarget;

                if (ability.IsHostileAbility &&
                    GetIsObjectValid(target) &&
                    target != activator &&
                    GetIsEnemy(target, activator))
                {
                    return target;
                }
            }

            return OBJECT_INVALID;
        }

        private static (uint Target, Location TargetLocation) ResolveAbilityTarget(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            // A ship's target is the one it has selected in space, not a ground attack target.
            if (ability.CanBeUsedInSpace && Space.IsShipInSpace(activator))
            {
                var usesSelectedTarget = ability.UsesActiveAttackTarget ||
                                         ability.IsHostileAbility && ability.RequiresTarget &&
                                         (!GetIsObjectValid(target) || target == activator && ability.UsesSelectedShipTarget);
                if (!usesSelectedTarget)
                    return (target, targetLocation);

                var selected = SpaceAbilities.GetSelectedTarget(activator);
                return GetIsObjectValid(selected)
                    ? (selected, GetLocation(selected))
                    : (OBJECT_INVALID, targetLocation);
            }

            if (!ability.UsesActiveAttackTarget)
                return (target, targetLocation);

            var attackTarget = GetAttackTarget(activator);
            if (!GetIsObjectValid(attackTarget))
                return (OBJECT_INVALID, targetLocation);

            return (attackTarget, GetLocation(attackTarget));
        }

        private static void ResumeAttack(uint activator, uint target, bool clearActions = true)
        {
            if (!GetIsObjectValid(activator) ||
                GetCurrentHitPoints(activator) <= 0)
            {
                return;
            }

            // A ship fires through its modules; its pilot never swings.
            if (GetIsPC(activator) && Space.IsShipInSpace(activator))
                return;

            if (CompanionControl.TryProcessPendingDefensiveReaction(activator))
                return;

            if (CompanionControl.IsRegisteredCompanion(activator) &&
                (!GetIsObjectValid(target) ||
                 CompanionControl.PeekAuthorizedTarget(activator) != target))
            {
                CompanionControl.ResumeModePosition(activator);
                return;
            }

            if (!GetIsPC(activator) && !GetIsPC(GetMaster(activator)))
                target = Enmity.GetHighestEnmityAttackTarget(activator);

            if (!GetIsObjectValid(target) ||
                GetCurrentHitPoints(target) <= 0 ||
                GetArea(activator) != GetArea(target))
                return;

            // Attacking ends invisibility and stealth. An activator that is hidden once its ability
            // resolves, such as from Ghost Protocol, keeps it instead of swinging again.
            if (Stealth.IsInvisible(activator) || GetActionMode(activator, ActionMode.Stealth))
                return;

            if (!GetIsPC(activator))
            {
                Enmity.IssueAttackCommand(activator, target, clearActions);
                return;
            }

            AssignCommand(activator, () =>
            {
                ActionAttack(target);
            });
        }

        /// <summary>
        /// Interrupts the creature's cast when taking damage breaks that ability; other casts continue.
        /// </summary>
        public static bool InterruptActivationOnDamage(uint creature, uint damagedBy)
        {
            return _activeAbilityActivations.TryGetValue(creature, out var activation) &&
                   activation.Ability.IsInterruptedByDamage &&
                   InterruptAbilityActivation(creature, activation.ActivationId, CombatRecordInterruptCause.Damage, damagedBy);
        }

        /// <summary>
        /// Interrupts the creature's current cast or channel, if one is active.
        /// </summary>
        public static bool InterruptAbilityActivation(uint activator)
        {
            return InterruptAbilityActivation(activator, null, CombatRecordInterruptCause.Other, OBJECT_INVALID);
        }

        public static string GetActiveAbilityActivationId(uint activator) =>
            _activeAbilityActivations.TryGetValue(activator, out var activation) &&
            GetLocalInt(activator, activation.ActivationId) == (int)ActivationStatus.Started
                ? activation.ActivationId : string.Empty;

        public static bool SuppressesAutoAttacks(uint activator) =>
            _activeAbilityActivations.TryGetValue(activator, out var activation) &&
            activation.Ability.SuppressesAutoAttacks &&
            GetLocalInt(activator, activation.ActivationId) == (int)ActivationStatus.Started;

        public static bool InterruptAbilityActivation(uint activator, string expectedActivationId) =>
            InterruptAbilityActivation(activator, expectedActivationId, CombatRecordInterruptCause.Other);

        /// <summary>Cancels only the captured activation, preserving its interruption cause.</summary>
        public static bool InterruptAbilityActivation(
            uint activator, string expectedActivationId, CombatRecordInterruptCause cause) =>
            InterruptAbilityActivation(activator, expectedActivationId, cause, OBJECT_INVALID);

        private static bool InterruptAbilityActivation(
            uint activator, string expectedActivationId, CombatRecordInterruptCause cause, uint damagedBy)
        {
            if (!_activeAbilityActivations.TryGetValue(activator, out var activation) ||
                !string.IsNullOrWhiteSpace(expectedActivationId) &&
                activation.ActivationId != expectedActivationId ||
                GetLocalInt(activator, activation.ActivationId) != (int)ActivationStatus.Started)
            {
                return false;
            }

            if (CombatRecorder.IsRecording)
                CombatRecorder.RecordAbilityInterrupted(activator, activation.Ability, cause, damagedBy);

            Log.WriteStructured(
                LogGroup.Server,
                "Ability activation interrupted: Activator={Activator} ActivationId={ActivationId} Ability={Ability} IsChanneled={IsChanneled}",
                activator,
                activation.ActivationId,
                activation.Ability.Name,
                activation.Ability.IsChanneled);

            RemoveEffectByTag(activator, "ACTIVATION_VFX");
            CancelActivationTargetingTelegraphs(activation.TelegraphIds);
            if (GetIsPC(activator))
                PlayerPlugin.StopGuiTimingBar(activator, string.Empty);

            Messaging.SendMessageNearbyToPlayers(
                activator,
                receiver => $"{PlayerName.GetDisplayName(receiver, activator)}'s ability has been interrupted.");
            SetLocalInt(activator, activation.ActivationId, (int)ActivationStatus.Interrupted);
            Activity.ClearBusy(activator);
            ClearAbilityActivationIdleSnapshots(activator);

            if (activation.Ability.IsChanneled)
                activation.Ability.ChannelInterruptAction?.Invoke(activator);

            if (activation.IsAwaitingImpact)
                Combat.CompleteAbilityStaminaCostContext(activator, activation.Ability);

            StopActivationGesture(activator, activation.Ability, activation.Gesture);

            _activeAbilityActivations.Remove(activator);
            ResumeAttack(activator, activation.ResumeAttackTarget);
            return true;
        }

        /// <summary>
        /// Ends the cast gesture of an activation that will not land. A preview or another animation that has replaced
        /// the gesture since belongs to someone else, so it keeps playing.
        /// </summary>
        private static void StopActivationGesture(
            uint activator, AbilityDetail ability, ActivationGesture gesture, bool cancelQueuedAnimation = true)
        {
            if (AbilityAnimationBinding.IsReleasePaced(ability))
                StopReleasePacedGesture(activator, ability, gesture);
            else
                NamedAnimation.StopIfCurrent(activator, gesture.PlaybackToken, cancelQueuedAnimation);
        }

        /// <summary>
        /// Ends a gesture that is timed to outlast its cast. Other gestures fit the cast, so a cast refused as it ends
        /// has nothing to stop.
        /// </summary>
        private static void StopReleasePacedGesture(uint activator, AbilityDetail ability, ActivationGesture gesture)
        {
            if (AbilityAnimationBinding.IsReleasePaced(ability))
                NamedAnimation.StopKeepingQueue(activator, gesture.PlaybackToken);
        }

        /// <summary>
        /// Interrupts a cast or channel because an interrupting attack hit its creature, and shows nearby players it worked.
        /// </summary>
        public static bool InterruptAbilityActivationFromHit(uint target)
        {
            if (!InterruptAbilityActivation(target))
                return false;

            Messaging.FloatTextNearbyToPlayers(target, ColorToken.Combat("Interrupted!"));
            return true;
        }

        /// <summary>
        /// Interrupts a cast or channel as soon as its creature is dazed, stunned, knocked down, put to
        /// sleep, paralyzed or petrified, so it cannot finish an ability it can no longer use. A weapon
        /// ability queued for the next hit is cancelled the same way; its basic attacks still land.
        /// </summary>
        [NWNEventHandler(ScriptName.OnEffectAppliedAfter)]
        public static void InterruptActivationWhenIncapacitated()
        {
            var creature = OBJECT_SELF;
            var activationId = GetActiveAbilityActivationId(creature);
            var queuedAbilityId = GetLocalString(creature, ActiveAbilityIdName);
            var hasActivation = !string.IsNullOrEmpty(activationId);
            var hasQueuedAbility = !string.IsNullOrWhiteSpace(queuedAbilityId);
            if (!hasActivation && !hasQueuedAbility)
                return;

            var activationHandled = !hasActivation || TryInterruptIncapacitated(creature, activationId);
            var queueHandled = !hasQueuedAbility || TryCancelQueuedWeaponAbilityIncapacitated(creature, queuedAbilityId);
            if (activationHandled && queueHandled)
                return;

            // A status effect's native control effect can land after the event for its tracking
            // effect; check the same activation and queued ability once more after the current
            // script finishes. The ids keep a cast or ability started later from being removed.
            DelayCommand(0f, () =>
            {
                if (!activationHandled)
                    TryInterruptIncapacitated(creature, activationId);
                if (!queueHandled)
                    TryCancelQueuedWeaponAbilityIncapacitated(creature, queuedAbilityId);
            });
        }

        private static bool TryInterruptIncapacitated(uint creature, string activationId)
        {
            if (!GetIsObjectValid(creature) ||
                !Ability.IsIncapacitated(creature) ||
                !InterruptAbilityActivation(creature, activationId))
            {
                return false;
            }

            Messaging.FloatTextNearbyToPlayers(creature, ColorToken.Combat("Interrupted!"));
            return true;
        }

        /// <summary>
        /// Cancels a queued weapon ability once its creature is incapacitated. Returns false only when the
        /// creature is not incapacitated yet, so the caller can check again after the current script.
        /// </summary>
        private static bool TryCancelQueuedWeaponAbilityIncapacitated(uint creature, string abilityId)
        {
            if (!GetIsObjectValid(creature) || GetLocalString(creature, ActiveAbilityIdName) != abilityId)
                return true;
            if (!Ability.IsIncapacitated(creature))
                return false;

            // An attack already made with the ability (a landed roll or a launched shot) has had its weapon
            // damage replaced by it, so cancelling would lose the shot entirely: that exact reserved attack
            // still delivers it, and so does the ability's own hit if it is resolving right now. Nothing
            // else can: while the reservation stands no other attack can reserve the queue, and the queue
            // is cleared as soon as that attack resolves or is discarded (ReleaseReservedQueuedWeaponAbility).
            if (!TryDeferCancelToReservedAttack(creature, abilityId))
                CancelQueuedWeaponAbility(creature, abilityId);
            return true;
        }

        /// <summary>
        /// When the queued ability's attack was already made, marks the queue to be cleared once that
        /// attack resolves instead of now, and returns true. Returns false when nothing waits on it.
        /// </summary>
        private static bool TryDeferCancelToReservedAttack(uint creature, string abilityId)
        {
            if (!_queuedWeaponAttacks.TryGetValue(creature, out var reservation) && !_resolvingQueuedWeaponAbilities.Contains(creature))
                return false;

            _cancelledQueuedWeaponAbilities[creature] = abilityId;
            if (reservation is { CanNoLongerArrive: true })
            {
                // A hit dropped long ago, such as one whose target died first: nothing waits on it.
                _queuedWeaponAttacks.Remove(creature);
                ReleaseReservedQueuedWeaponAbility(creature);
            }
            return true;
        }

        // The engine drops the on-hit of a native attack whose target dies or leaves before the hit lands, and
        // nothing reports it. Each native reservation is therefore marked as unable to arrive once its flight
        // time at launch plus this margin has passed on the game timer, and a queue cancelled while it waited
        // is cleared then. Captured paired shots report their own arrival or discard instead.
        private const float ReservedHitArrivalMarginSeconds = 3f;

        private static void ScheduleReservedHitDeadline(uint creature, QueuedWeaponAttackReservation reservation)
        {
            var distance = GetIsObjectValid(reservation.Target) ? GetDistanceBetween(creature, reservation.Target) : 0f;
            var deadline = PairedRangedPresentation.FlightSeconds(distance) + ReservedHitArrivalMarginSeconds;
            AssignCommand(creature, () => DelayCommand(deadline, () =>
            {
                if (!_queuedWeaponAttacks.TryGetValue(creature, out var current) || !ReferenceEquals(current, reservation) ||
                    reservation.IsCaptured)
                    return;

                reservation.CanNoLongerArrive = true;
                if (!_cancelledQueuedWeaponAbilities.ContainsKey(creature))
                    return;

                _queuedWeaponAttacks.Remove(creature);
                ReleaseReservedQueuedWeaponAbility(creature);
            }));
        }

        /// <summary>
        /// Called when a reserved queued attack ends without delivering its ability. A queue that a control
        /// cancelled while that attack was under way is cleared now, so no later hit can deliver it.
        /// </summary>
        private static void ReleaseReservedQueuedWeaponAbility(uint creature)
        {
            if (!_cancelledQueuedWeaponAbilities.Remove(creature, out var abilityId))
                return;

            CancelQueuedWeaponAbility(creature, abilityId);
        }

        private static void CancelQueuedWeaponAbility(uint creature, string abilityId)
        {
            if (!GetIsObjectValid(creature) || GetLocalString(creature, ActiveAbilityIdName) != abilityId)
                return;

            // Cost and recast stay spent, the same as when a queued ability expires unused.
            var feat = (FeatType)GetLocalInt(creature, ActiveAbilityFeatIdName);
            var sendMessage = !Ability.IsFeatRegistered(feat) || Ability.GetAbilityDetail(feat).DisplaysActivationMessage;
            DequeueWeaponAbility(creature, sendMessage, abilityId);
        }

        private static void ClearAbilityActivationIdleSnapshots(uint activator)
        {
            Combat.ClearAbilityActivationIdleBonuses(activator);
            Combat.ClearWeaponAbilityActivationIdleBonuses(activator);
        }

        private static void ClearActiveAbilityActivation(uint activator, string activationId)
        {
            if (_activeAbilityActivations.TryGetValue(activator, out var activation) &&
                activation.ActivationId == activationId)
            {
                _activeAbilityActivations.Remove(activator);
            }
        }

        private static bool IsDelayedImpactTargetValid(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            if (!GetIsObjectValid(activator) || GetCurrentHitPoints(activator) <= 0)
                return false;

            // MaxRange was enforced when the ability activated and its cost and recast are
            // already spent. A target that moves away during the impact delay (a leap's
            // animation) must not cancel the committed impact.
            if (ability.RequiresTarget)
            {
                if (!GetIsObjectValid(target) ||
                    GetCurrentHitPoints(target) <= 0 ||
                    GetArea(activator) != GetArea(target) ||
                    !Space.IsShipInSpace(activator) &&
                    (!LineOfSightObject(activator, target) ||
                     !LineOfSightVector(GetPosition(activator), GetPosition(target))))
                {
                    return false;
                }

                if (ability.IsHostileAbility &&
                    !GetIsReactionTypeHostile(target, activator))
                {
                    return false;
                }
            }

            if (ability.RequiresLocationTarget &&
                GetAreaFromLocation(targetLocation) != GetArea(activator))
            {
                return false;
            }

            if (ability.IsHostileAbility &&
                CompanionControl.IsRegisteredCompanion(activator) &&
                !CompanionControl.IsHostileAbilityTargetAuthorized(activator, ability, target))
            {
                return false;
            }

            return true;
        }

        private static void ResumeAttackAfterDelay(uint activator, uint target, float delay, bool clearActions = true)
        {
            // Autonomous NPCs reacquire their highest-enmity target inside ResumeAttack. Schedule
            // the callback even when the target saved before the cast has since become invalid.
            var isPlayerControlled = GetIsPC(activator) || GetIsPC(GetMaster(activator));
            if (!GetIsObjectValid(target) &&
                isPlayerControlled &&
                !CompanionControl.IsRegisteredCompanion(activator))
            {
                return;
            }

            DelayCommand(delay, () =>
            {
                ResumeAttack(activator, target, clearActions);
            });
        }

        /// <summary>
        /// Breaks stealth and invisibility effects if the ability is configured to do so.
        /// </summary>
        /// <param name="activator">The creature using the ability</param>
        /// <param name="ability">The ability details</param>
        private static void HandleStealthBreaking(uint activator, AbilityDetail ability)
        {
            if (!ability.BreaksStealth) return;

            Combat.TrackStealthOpeningWindow(activator);

            // If activator is in stealth mode, force them out of stealth mode.
            if (GetActionMode(activator, ActionMode.Stealth))
                SetActionMode(activator, ActionMode.Stealth, false);

            // Remove invisibility effects (stealth generator)
            RemoveEffect(activator, EffectTypeScript.Invisibility, EffectTypeScript.ImprovedInvisibility);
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
            if (Performance.IsModeFeat(activator, feat))
            {
                EventsPlugin.SkipEvent();
                Performance.HandleInput(activator, feat);
                return;
            }
            TryUseAbility(activator, target, feat, targetLocation, true);
        }

        /// <summary>
        /// Returns true if the given weapon-activated ability is currently queued on the
        /// creature, waiting for its next landed hit.
        /// </summary>
        public static bool IsWeaponAbilityQueued(uint creature, FeatType feat)
        {
            return GetLocalInt(creature, ActiveAbilityFeatIdName) == (int)feat;
        }

        public static bool TryUseAbility(
            uint activator,
            uint target,
            FeatType feat,
            Location targetLocation,
            bool skipNativeEvent = false)
        {
            if (!Ability.IsFeatRegistered(feat))
                return false;

            var ability = Ability.GetAbilityDetail(feat);
            if (skipNativeEvent)
                EventsPlugin.SkipEvent();

            // A crew member at a station uses their own Piloting abilities through the ship (plan section 10).
            if (Space.IsAtCrewStation(activator))
                return TryUseCrewStationAbility(activator, target, feat, targetLocation, ability);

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
                if (Ability.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (HoldForHostileAbilityDelay(activator, target, feat, targetLocation, ability))
                        return true;

                    Combat.ClearQueuedWeaponAbilityActivationBonuses(activator);
                    var executeQueue = ability.ActivationAction == null ||
                                       ability.ActivationAction.Invoke(
                                           activator,
                                           target,
                                           ability.AbilityLevel,
                                           targetLocation);
                    if (!executeQueue)
                    {
                        Combat.ClearQueuedWeaponAbilityActivationBonuses(activator);
                        Combat.ClearQueuedWeaponAbilityAttemptBonuses(activator);
                        ClearAbilityActivationIdleSnapshots(activator);
                        return true;
                    }

                    if(ability.DisplaysActivationMessage)
                        Messaging.SendMessageNearbyToPlayers(
                            activator,
                            receiver => $"{PlayerName.GetDisplayName(receiver, activator)} queues {ability.Name} for the next attack.");
                    QueueWeaponAbility(activator, target, ability, feat);
                    Combat.TrackQueuedWeaponAbilityUse(activator, ability);
                    return true;
                }
            }
            // All other abilities are funneled through the same process.
            else
            {
                if (Ability.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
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
                CombatRecorder.RecordAbilityDenied(activator, target, ability, feat, Ability.GetLastActivationDenialReason(), false);
            return false;
        }

        /// <summary>
        /// A crew member at a station uses one of their own Piloting abilities through the ship (plan section 10).
        /// The ship activates it: validation, range, the weapons it fires (the crew member's seat's), self statuses
        /// and the orders' reach are the ship's. The crew member is its stat source and user (their perk level,
        /// attributes, Social and Leadership), pays its STM and takes its recast and hostile ability delay. A space
        /// ability has no activation delay, so it resolves at once. Viewport watchers and other abilities are refused.
        /// </summary>
        private static bool TryUseCrewStationAbility(
            uint crewMember,
            uint target,
            FeatType feat,
            Location targetLocation,
            AbilityDetail ability)
        {
            var context = Space.GetCrewStationAbilityContext(crewMember, ability, out var error);
            if (context == null)
            {
                SendMessageToPC(crewMember, error);
                return false;
            }

            var ship = context.Ship;
            (target, targetLocation) = ResolveCrewStationAbilityTarget(crewMember, ship, target, targetLocation, ability);
            var effectivePerkLevel = ability.EffectiveLevelPerkType == PerkType.Invalid
                ? 1
                : Perk.GetPerkLevel(crewMember, ability.EffectiveLevelPerkType);

            using var crewAbility = SpaceCrew.BeginStationFire(context);
            if (!Ability.CanUseAbility(ship, target, feat, effectivePerkLevel, targetLocation))
            {
                if (CombatRecorder.IsRecording)
                    CombatRecorder.RecordAbilityDenied(ship, target, ability, feat, Ability.GetLastActivationDenialReason(), false);
                return false;
            }

            if (HoldForHostileAbilityDelay(crewMember, target, feat, targetLocation, ability))
                return true;

            if (ability.DisplaysActivationMessage)
            {
                Messaging.SendMessageNearbyToPlayers(
                    ship,
                    receiver => GetIsObjectValid(target) && target != ship
                        ? $"{PlayerName.GetDisplayName(receiver, crewMember)} readies {ability.Name} on {PlayerName.GetDisplayName(receiver, target)}."
                        : $"{PlayerName.GetDisplayName(receiver, crewMember)} readies {ability.Name}.");
            }

            // Turning a stance off ends the use without a recast, as it does for the pilot.
            var executeImpact = ability.ActivationAction?.Invoke(ship, target, ability.AbilityLevel, targetLocation) ?? true;
            if (!executeImpact)
                return true;

            ApplyRequirementEffects(ship, target, ability, feat);
            HandleStealthBreaking(ship, ability);
            ExecuteAbilityImpact(ship, target, feat, ability, targetLocation);
            Combat.CompleteAbilityStaminaCostContext(crewMember, ability);

            var recastDelay = Combat.ApplyAbilityRecastDelayModifiers(
                crewMember,
                ability,
                ability.RecastDelay?.Invoke(crewMember) ?? 0f);
            Recast.ApplyRecastDelay(crewMember, ability.RecastGroup, recastDelay);
            return true;
        }

        /// <summary>
        /// A crew member's ability target seen from their ship: their own selected target for a hostile ability
        /// cast without one or one that fires at the selected target, and the ship for an ability they aim at themselves.
        /// </summary>
        private static (uint Target, Location TargetLocation) ResolveCrewStationAbilityTarget(
            uint crewMember,
            uint ship,
            uint target,
            Location targetLocation,
            AbilityDetail ability)
        {
            // A feat that presents no cursor arrives aimed at its user.
            var firesAtSelection = ability.UsesSelectedShipTarget && target == crewMember;
            if (target == crewMember && !firesAtSelection)
                return (ship, GetLocation(ship));

            var usesSelectedTarget = ability.UsesActiveAttackTarget || firesAtSelection ||
                                     ability.IsHostileAbility && ability.RequiresTarget && !GetIsObjectValid(target);
            if (!usesSelectedTarget)
                return (target, targetLocation);

            var selected = SpaceAbilities.GetSelectedTarget(ship, crewMember);
            return GetIsObjectValid(selected)
                ? (selected, GetLocation(selected))
                : (OBJECT_INVALID, targetLocation);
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

        /// <summary>
        /// Applies effects to the activator for each requirement.
        /// Depending on the ability type, this may be called before or after the ability has finished.
        /// </summary>
        /// <param name="activator">The activator of the ability.</param>
        /// <param name="target">The selected target for the paid activation.</param>
        /// <param name="ability">The ability details</param>
        /// <param name="feat">The feat being activated</param>
        private static void ApplyRequirementEffects(uint activator, uint target, AbilityDetail ability, FeatType feat)
        {
            using var recordedCost = CombatRecorder.BeginAbilityCost(activator, ability, feat);

            // A crew member's own Piloting ability runs on their perks and discounts (plan section 10); its capacitor
            // cost comes out of the ship they work (AbilityRequirementShipCapacitor).
            var payer = SpaceCrew.GetAbilityUser(activator);
            foreach (var req in ability.Requirements)
            {
                req.AfterActivationAction(payer, ability);
            }
            MeleeTechnique.BeginPaidActivation(activator, target, ability);
            if (_activeAbilityActivations.TryGetValue(activator, out var activation) && activation.Ability == ability)
                PairedRangedTraits.CommitWeaponAbility(activator, ability, activation.WeaponTraits);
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
                Ability.BeginAbilityImpact(
                    activator,
                    ability,
                    activationAreaTelegraphs: activationAreaTelegraphs, weaponTraits: weaponTraits);
                ability.ImpactAction?.Invoke(activator, target, ability.AbilityLevel, targetLocation);
                var summary = Ability.EndAbilityImpact(activator);
                impactEnded = true;
                if (CombatRecorder.IsRecording)
                    CombatRecorder.RecordAbilityImpact(activator, target, targetLocation, ability, feat, summary);

                Combat.ApplyAbilityActivatedEffects(activator, target, feat, ability, summary);
                Combat.ApplyAbilityImpactEffects(activator, summary);

                if (ability.CanBeUsedInSpace && ability.IsHostileAbility)
                {
                    SpaceCombatEvents.RaiseHostileAbilityUsed(new SpaceAbilityEvent
                    {
                        Activator = activator,
                        Target = target,
                        Ability = ability,
                        Impact = summary
                    });
                }

                if (!GetIsPC(activator))
                {
                    Mimicry.OnCreatureAbilityUsed(activator, feat);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    Ability.AbortAbilityImpact(activator);
                }

                Combat.CompleteAbilityStaminaCostContext(activator, ability);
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
            // A space ability has no activation delay: movement cancels a cast, and a ship is always moving.
            var isSpaceAbility = ability.CanBeUsedInSpace && Space.IsShipInSpace(activator);
            var gesture = new ActivationGesture();
            float CalculateActivationDelay()
            {
                if (isSpaceAbility)
                    return 0f;

                if (ability.HasFixedActivationDelay)
                    return ability.ActivationDelay(activator, target, ability.AbilityLevel);
                var delayReductionPercent = Combat.ConsumeNextAbilityDelayReductionPercent(activator, ability);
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
                                gesture.PlaybackToken = NamedAnimation.Play(activator, authoredClip, duration,
                                    equipmentRequirement: ability.AnimationEquipmentRequirement,
                                    fitToDuration: ability.FitsAuthoredAnimationToCastWindow,
                                    endOnEquipmentChange: AbilityAnimationBinding.IsReleasePaced(ability));
                        }
                        else
                            NamedAnimation.Queue(activator, authoredClip, Math.Max(authoredClip.Duration, animationLength), ability.AnimationEquipmentRequirement,
                                token => gesture.PlaybackToken = token);
                        return;
                    }

                    // Native fallback (or an omitted incompatible gesture) must release any previous authored pose.
                    NamedAnimation.ReleaseForNativePlayback(activator);
                    if (AbilityAnimationBinding.ActivationType(ability, activator, animationLength) == Animation.Invalid)
                        return;

                    // A creature or grip without the release-paced clip gestures natively for the same cast.
                    if (AbilityAnimationBinding.NativeGestureDuration(ability, delay) is { } nativeGesture)
                    {
                        if (nativeGesture > 0f)
                            gesture.PlaybackToken = AbilityAnimationBinding.OtherGripWindup(ability, activator) is { } windup
                                ? NamedAnimation.Play(activator, windup, nativeGesture, AnimationEquipmentRequirement.Unrestricted,
                                    holdMode: NamedAnimationHold.LiftInPlace, endOnEquipmentChange: true)
                                : NamedAnimation.PlayNative(activator,
                                    AbilityAnimationBinding.ActivationType(ability, activator, animationLength), nativeGesture);
                        return;
                    }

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

                // A ship keeps its course and its queued moves when it uses an ability.
                if (!isSpaceAbility)
                {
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

                return DisplayActivationTargetingTelegraphs(activator, target, targetLocation, ability, delay);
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
                    InterruptAbilityActivation(activator, activationId, CombatRecordInterruptCause.Moved, OBJECT_INVALID);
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
                    ClearActiveAbilityActivation(activator, activationId);
                    DeleteLocalInt(activator, activationId);
                    CancelActivationTargetingTelegraphs(activationTelegraphIds);

                    if (resumeAttack)
                        ResumeAttack(activator, resumeAttackTarget);
                }

                // Interrupted activations were already fully released (busy cleared, channel effects
                // ended, attack resumed) the moment the interruption was detected, and the activator
                // may have started a new activation since - don't clear that one's busy state.
                if (GetLocalInt(activator, activationId) == (int)ActivationStatus.Interrupted)
                {
                    ClearActiveAbilityActivation(activator, activationId);
                    DeleteLocalInt(activator, activationId);
                    return;
                }

                Activity.ClearBusy(activator);

                // Activator died during casting. Cancel the activation.
                var activatorIsAlive = GetCurrentHitPoints(activator) > 0;
                if (!activatorIsAlive)
                {
                    if (CombatRecorder.IsRecording)
                        CombatRecorder.RecordAbilityInterrupted(activator, ability, CombatRecordInterruptCause.Died);
                    StopActivationGesture(activator, ability, gesture, cancelQueuedAnimation: false);
                    ClearAbilityActivationIdleSnapshots(activator);
                    CancelActivation(false);
                    return;
                }

                // Channeled abilities applied their impact, costs, and recast when the channel
                // started; completing the channel only releases the activator.
                if (ability.IsChanneled)
                {
                    ClearAbilityActivationIdleSnapshots(activator);
                    CancelActivation(true);
                    return;
                }

                if (ability.IsHostileAbility &&
                    CompanionControl.IsRegisteredCompanion(activator) &&
                    !CompanionControl.IsHostileAbilityTargetAuthorized(activator, ability, target))
                {
                    if (CombatRecorder.IsRecording)
                        CombatRecorder.RecordAbilityInterrupted(activator, ability, CombatRecordInterruptCause.Other);
                    ClearAbilityActivationIdleSnapshots(activator);
                    StopReleasePacedGesture(activator, ability, gesture);
                    CancelActivation(true);
                    return;
                }

                var effectivePerkLevel =
                    ability.EffectiveLevelPerkType == PerkType.Invalid
                        ? 1
                        : Perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);

                if (!Ability.CanUseAbility(activator, target, feat, effectivePerkLevel, targetLocation))
                {
                    if (CombatRecorder.IsRecording)
                        CombatRecorder.RecordAbilityDenied(activator, target, ability, feat, Ability.GetLastActivationDenialReason(), true);
                    ClearAbilityActivationIdleSnapshots(activator);
                    StopReleasePacedGesture(activator, ability, gesture);
                    CancelActivation(true);
                    return;
                }

                ApplyRequirementEffects(activator, target, ability, feat);
                HandleStealthBreaking(activator, ability);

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
                    // after the authored clip, so it cannot erase the animation at impact. A release-paced
                    // clip never enters that queue.
                    if (!AbilityAnimationBinding.IsReleasePaced(ability) &&
                        AbilityAnimationBinding.ActivationClip(ability, activator) != null && !GetIsPC(activator))
                        AssignCommand(activator, () => ActionDoCommand(() =>
                            ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f)));
                    else
                        ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);

                    // If this is an attack make the NPC react.
                    if (GetIsObjectValid(target) && target != activator)
                    {
                        Enmity.AttackHighestEnmityTarget(target);
                    }
                }

                if (ability.ImpactDelay > 0f)
                {
                    if (!_activeAbilityActivations.TryGetValue(activator, out var delayedActivation) ||
                        delayedActivation.ActivationId != activationId)
                    {
                        ClearAbilityActivationIdleSnapshots(activator);
                        DeleteLocalInt(activator, activationId);
                        CancelActivationTargetingTelegraphs(activationTelegraphIds);
                        Combat.CompleteAbilityStaminaCostContext(activator, ability);
                        ResumeAttack(activator, resumeAttackTarget);
                        return;
                    }

                    delayedActivation.IsAwaitingImpact = true;
                    Recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);
                    Activity.SetBusy(activator, ActivityStatusType.AbilityActivation);
                    DelayCommand(ability.ImpactDelay, () =>
                    {
                        if (!_activeAbilityActivations.TryGetValue(activator, out var pendingActivation) ||
                            pendingActivation.ActivationId != activationId ||
                            GetLocalInt(activator, activationId) != (int)ActivationStatus.Started)
                        {
                            DeleteLocalInt(activator, activationId);
                            return;
                        }

                        try
                        {
                            if (!IsDelayedImpactTargetValid(activator, target, targetLocation, ability))
                            {
                                if (CombatRecorder.IsRecording)
                                    CombatRecorder.RecordAbilityInterrupted(activator, ability, GetCurrentHitPoints(activator) <= 0
                                        ? CombatRecordInterruptCause.Died
                                        : CombatRecordInterruptCause.Other);
                                ClearAbilityActivationIdleSnapshots(activator);
                                CancelActivation(false);
                                Combat.CompleteAbilityStaminaCostContext(activator, ability);
                                ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
                                return;
                            }

                            CancelActivation(false);
                            ResolveImpact();
                            // The cooldown started before this delayed impact, so a miss can shorten it now.
                            MeleeTechnique.ApplyMissRecast(activator, ability);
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
                    // An instant impact resolves before its cooldown starts, so a miss shortens it here.
                    MeleeTechnique.ApplyMissRecast(activator, ability);
                }
            }

            // Begin the main process
            var activationId = Guid.NewGuid().ToString();
            var activationDelay = CalculateActivationDelay();
            var recastDelay = Combat.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0f);
            var position = GetPosition(activator);
            var resumeAttackTarget = GetResumeAttackTarget(activator, target, ability);
            var activationTelegraphIds = ProcessAnimationAndVisualEffects(activationDelay);
            if (AbilityAnimationBinding.IsReleasePaced(ability))
                NamedAnimation.TrackWindup(activator, gesture.PlaybackToken);
            var activationAreaTelegraphs = Telegraph.CaptureGeometry(activationTelegraphIds);
            weaponTraits = PairedRangedTraits.CaptureWeaponAbility(activator, ability);
            SetLocalInt(activator, activationId, (int)ActivationStatus.Started);
            _activeAbilityActivations[activator] = new ActiveAbilityActivation
            {
                ActivationId = activationId,
                Ability = ability,
                TelegraphIds = activationTelegraphIds,
                ResumeAttackTarget = resumeAttackTarget,
                WeaponTraits = weaponTraits,
                Gesture = gesture
            };
            if (activationDelay > 0f)
                CheckForActivationInterruption(activationId, position);

            var executeImpact = ability.ActivationAction == null
                ? true
                : ability.ActivationAction?.Invoke(activator, target, ability.AbilityLevel, targetLocation);

            if (executeImpact != true)
            {
                // Turning a toggled stance off ends the activation but is still a use.
                if (CombatRecorder.IsRecording && CombatRecorder.TakeToggleDeactivation(activator))
                    CombatRecorder.RecordAbilityCast(activator, target, targetLocation, ability, feat, 0f, isToggleOff: true);
                ClearAbilityActivationIdleSnapshots(activator);
                ClearActiveAbilityActivation(activator, activationId);
                DeleteLocalInt(activator, activationId);
                CancelActivationTargetingTelegraphs(activationTelegraphIds);
                ResumeAttack(activator, resumeAttackTarget);
                return;
            }

            MeleeTechnique.HoldSetupForCast(activator, target, ability, activationId);

            if (CombatRecorder.IsRecording)
                CombatRecorder.RecordAbilityCast(activator, target, targetLocation, ability, feat, activationDelay);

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
                ApplyRequirementEffects(activator, target, ability, feat);
                HandleStealthBreaking(activator, ability);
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
                ClearActiveAbilityActivation(activator, activationId);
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
                CombatRecorder.RecordAbilityQueued(activator, target, ability, feat);

            // A replaced queue never resolves, so its paid stamina context is completed here.
            var replacedFeat = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!string.IsNullOrWhiteSpace(GetLocalString(activator, ActiveAbilityIdName)) && Ability.IsFeatRegistered(replacedFeat))
                Combat.CompleteAbilityStaminaCostContext(activator, Ability.GetAbilityDetail(replacedFeat));

            _queuedWeaponAttacks.Remove(activator);
            _queuedWeaponTraits.Remove(activator);
            _cancelledQueuedWeaponAbilities.Remove(activator);
            var abilityId = Guid.NewGuid().ToString();
            var resumeAttackTarget = GetResumeAttackTarget(activator, target, ability);

            RestoreQueuedAbilityFeedback(activator);

            // Assign local variables which will be picked up on the next weapon OnHit event by this player.
            SetLocalString(activator, ActiveAbilityIdName, abilityId);
            SetLocalInt(activator, ActiveAbilityFeatIdName, (int)feat);
            SetLocalInt(activator, ActiveAbilityEffectivePerkLevelName, ability.AbilityLevel);
            SuppressQueuedAbilityFeedback(activator);

            QueuedAttackAnimation.Begin(activator, AbilityAnimationBinding.QueuedClip(ability, activator));

            var weaponTraits = PairedRangedTraits.CaptureWeaponAbility(activator, ability);
            if (weaponTraits != null) _queuedWeaponTraits[activator] = weaponTraits;

            ApplyRequirementEffects(activator, target, ability, feat);
            PairedRangedTraits.CommitWeaponAbility(activator, ability, weaponTraits);

            var abilityRecastDelay = Combat.ApplyAbilityRecastDelayModifiers(
                activator,
                ability,
                ability.RecastDelay?.Invoke(activator) ?? 0.0f);
            Recast.ApplyRecastDelay(activator, ability.RecastGroup, abilityRecastDelay);

            // Activator must attack within 30 seconds after queueing or else it wears off. An attack
            // already made with it (a shot still in flight) keeps it until that attack resolves.
            DelayCommand(30.0f, () =>
            {
                if (GetIsObjectValid(activator) && GetLocalString(activator, ActiveAbilityIdName) == abilityId &&
                    TryDeferCancelToReservedAttack(activator, abilityId))
                    return;
                DequeueWeaponAbility(activator, ability.DisplaysActivationMessage, abilityId);
            });

            // Weapon abilities are queued for the next hit, so AI users need to resume attacking.
            ResumeAttackAfterDelay(activator, resumeAttackTarget, 0.1f);
        }

        public static void DequeueWeaponAbility(uint target, bool sendMessage = true, string expectedAbilityId = null)
        {
            var abilityId = GetLocalString(target, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId))
                return;

            if (!string.IsNullOrWhiteSpace(expectedAbilityId) && abilityId != expectedAbilityId)
                return;

            var featId = GetLocalInt(target, ActiveAbilityFeatIdName);
            if (featId == 0)
            {
                ClearQueuedAbility(target);
                return;
            }

            var featType = (FeatType)featId;
            if (!Ability.IsFeatRegistered(featType))
            {
                ClearQueuedAbility(target);
                return;
            }

            var abilityDetail = Ability.GetAbilityDetail(featType);
            ClearQueuedAbility(target);

            // Readiness changes inform the actor and nearby players. The nearby helper includes the actor once.
            if (sendMessage)
                Messaging.SendMessageNearbyToPlayers(
                    target,
                    receiver => $"{PlayerName.GetDisplayName(receiver, target)} no longer has weapon ability {abilityDetail.Name} readied.");
            else
                PlayerFeedback.SendDiagnosticToPlayer(target, $"Your weapon ability {abilityDetail.Name} is no longer queued.");
        }

        public static bool HasQueuedWeaponAbility(uint activator)
        {
            return TryGetQueuedWeaponAbility(activator, out _);
        }

        public static bool HasQueuedWeaponAbility(uint activator, SkillType weaponSkillType, int? attackIndex = null)
        {
            return TryGetQueuedWeaponAbility(activator, weaponSkillType, out _, attackIndex);
        }

        public static bool TryGetQueuedWeaponAbility(
            uint activator,
            SkillType weaponSkillType,
            out AbilityDetail ability,
            int? attackIndex = null)
        {
            if (!TryGetQueuedWeaponAbility(activator, out ability) ||
                !Combat.CanWeaponSkillTriggerAbility(weaponSkillType, ability.SkillType) ||
                (attackIndex.HasValue && _queuedWeaponAttacks.TryGetValue(activator, out var reservation) &&
                 (!reservation.IsCurrentAttack || reservation.AttackIndex != attackIndex.Value)))
            {
                ability = null;
                return false;
            }

            return true;
        }

        // Native damage for the whole batch resolves before the first item_on_hit script.
        // Only the first landed roll may replace its auto-attack with the queued ability.
        public static void ReserveQueuedWeaponAbilityAttack(uint activator, int attackIndex, uint weapon, uint target)
        {
            // Cross-trained abilities retain the real main-hand launcher even when
            // the companion supplies the first landed roll. Freeze it before flight.
            var paired = TwinPistolEquipment.IsActivePair(activator);
            var damageWeapon = paired ? GetItemInSlot(InventorySlot.RightHand, activator) : weapon;
            var reservation = new QueuedWeaponAttackReservation
            {
                AttackIndex = attackIndex,
                Weapon = weapon,
                Target = target,
                Projectile = GetAttackProjectile(activator, weapon),
                TriggeringWeaponDamage = paired ? WeaponDamage.GetEffectiveDMG(activator, damageWeapon) : null,
                TriggeringWeaponDamageType = paired ? WeaponDamage.GetDamageType(damageWeapon) : null,
            };
            if (_queuedWeaponAttacks.TryAdd(activator, reservation))
                ScheduleReservedHitDeadline(activator, reservation);
        }

        private static uint GetAttackProjectile(uint activator, uint weapon)
        {
            if (!GetIsObjectValid(weapon))
                return OBJECT_INVALID;

            // The engine delivers ranged item_on_hit through ammunition. Capture the equipped
            // stack now so the callback still matches when firing consumes its final round.
            var ammoType = Get2DAString("baseitems", "AmmunitionType", (int)GetBaseItemType(weapon));
            var slot = ammoType switch
            {
                "1" => InventorySlot.Arrows,
                "2" => InventorySlot.Bolts,
                "3" => InventorySlot.Bullets,
                _ => InventorySlot.Invalid
            };
            return slot == InventorySlot.Invalid ? OBJECT_INVALID : GetItemInSlot(slot, activator);
        }

        public static void BeginWeaponAttackRoll(uint activator)
        {
            // NWN can request damage twice for one roll (including a zero-damage ability
            // replacement). Keep that roll reserved until the next attack actually starts.
            // This also prevents reusing the reservation when a new round resets its index.
            if (_queuedWeaponAttacks.TryGetValue(activator, out var reservation))
                reservation.IsCurrentAttack = false;
        }

        public static bool TryGetQueuedWeaponAbility(uint activator, out AbilityDetail ability)
        {
            if (!GetIsObjectValid(activator))
            {
                ability = null;
                return false;
            }

            var abilityId = GetLocalString(activator, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId))
            {
                ability = null;
                return false;
            }

            var activeWeaponAbility = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!Ability.IsFeatRegistered(activeWeaponAbility))
            {
                ClearQueuedAbility(activator);
                ability = null;
                return false;
            }

            ability = Ability.GetAbilityDetail(activeWeaponAbility);
            if (ability.ActivationType == AbilityActivationType.Weapon &&
                IsQueuedWeaponAbilityStillAvailable(activator, activeWeaponAbility, ability))
            {
                return true;
            }

            ClearQueuedAbility(activator);
            ability = null;
            return false;
        }

        private static bool IsQueuedWeaponAbilityStillAvailable(
            uint activator,
            FeatType feat,
            AbilityDetail ability)
        {
            if (!GetHasFeat(feat, activator))
                return false;

            var effectivePerkLevel =
                ability.EffectiveLevelPerkType == PerkType.Invalid
                    ? 1
                    : Perk.GetPerkLevel(activator, ability.EffectiveLevelPerkType);
            if (effectivePerkLevel <= 0 || ability.AbilityLevel > effectivePerkLevel)
                return false;

            return !Perk.ShouldEnforceActiveAbilityFeatReplacement(
                       activator,
                       ability.EffectiveLevelPerkType) ||
                   Perk.IsCurrentActiveAbilityFeat(
                       feat,
                       ability.EffectiveLevelPerkType,
                       effectivePerkLevel);
        }

        private static List<string> DisplayActivationTargetingTelegraphs(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability,
            float activationDelay)
        {
            var telegraphIds = new List<string>();

            if (activationDelay <= 0f)
                return telegraphIds;

            AddActivationTargetingTelegraph(
                telegraphIds,
                activator,
                target,
                targetLocation,
                ability,
                ability.Targeting,
                activationDelay);

            foreach (var targeting in ability.AdditionalActivationTargeting)
            {
                AddActivationTargetingTelegraph(
                    telegraphIds,
                    activator,
                    target,
                    targetLocation,
                    ability,
                    targeting,
                    activationDelay);
            }

            return telegraphIds;
        }

        private static void AddActivationTargetingTelegraph(
            List<string> telegraphIds,
            uint activator,
            uint target,
            Location targetLocation,
            AbilityDetail ability,
            AbilityTargetingDetail targeting,
            float activationDelay)
        {
            if (targeting == null)
                return;

            var sizeX = targeting.ResolveSizeX(activator, true);
            var sizeY = targeting.ResolveSizeY();

            if (sizeX <= 0f || sizeY < 0f)
                return;

            var position = ResolveActivationTargetingPosition(activator, target, targetLocation, targeting);
            var rotation = ResolveActivationTargetingRotation(activator, target, targetLocation);
            var isHostile = ability.IsHostileAbility || targeting.Flags.HasFlag(AbilityTargetingFlags.HarmsEnemies);
            var telegraphId = string.Empty;

            switch (targeting.Shape)
            {
                case AbilityTargetingShapeType.Sphere:
                case AbilityTargetingShapeType.HSphere:
                    telegraphId = Telegraph.CreateSphereTelegraph(
                        activator,
                        position,
                        sizeX,
                        activationDelay,
                        isHostile,
                        null);
                    break;
                case AbilityTargetingShapeType.Rect:
                {
                    var originOnSelf = targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf);
                    var backOffsetOrigin = originOnSelf &&
                                           targeting.Flags.HasFlag(AbilityTargetingFlags.BackOffsetOrigin);
                    var origin = CombatImpactShapeGeometry.ResolveOrigin(
                        position,
                        rotation,
                        CombatImpactAreaShape.Line,
                        backOffsetOrigin);
                    var length = CombatImpactShapeGeometry.ResolveLength(
                        CombatImpactAreaShape.Line,
                        sizeX,
                        backOffsetOrigin);
                    telegraphId = Telegraph.CreateLineTelegraph(
                        activator,
                        origin,
                        rotation,
                        length,
                        sizeY,
                        activationDelay,
                        isHostile,
                        null);
                    break;
                }
                case AbilityTargetingShapeType.Cone:
                {
                    var originOnSelf = targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf);
                    var backOffsetOrigin = originOnSelf &&
                                           targeting.Flags.HasFlag(AbilityTargetingFlags.BackOffsetOrigin);
                    var origin = CombatImpactShapeGeometry.ResolveOrigin(
                        position,
                        rotation,
                        CombatImpactAreaShape.Cone,
                        backOffsetOrigin);
                    var length = CombatImpactShapeGeometry.ResolveLength(
                        CombatImpactAreaShape.Cone,
                        sizeX,
                        backOffsetOrigin);
                    telegraphId = Telegraph.CreateConeTelegraph(
                        activator,
                        origin,
                        rotation,
                        length,
                        sizeY,
                        activationDelay,
                        isHostile,
                        null);
                    break;
                }
                case AbilityTargetingShapeType.None:
                default:
                    return;
            }

            if (!string.IsNullOrWhiteSpace(telegraphId))
                telegraphIds.Add(telegraphId);
        }

        private static void CancelActivationTargetingTelegraphs(List<string> telegraphIds)
        {
            foreach (var telegraphId in telegraphIds)
            {
                if (string.IsNullOrWhiteSpace(telegraphId))
                    continue;

                Telegraph.CancelTelegraph(telegraphId);
            }
        }

        private static Vector3 ResolveActivationTargetingPosition(
            uint activator,
            uint target,
            Location targetLocation,
            AbilityTargetingDetail targeting)
        {
            if (targeting.Flags.HasFlag(AbilityTargetingFlags.OriginOnSelf))
                return GetPosition(activator);

            if (GetIsObjectValid(target))
                return GetPosition(target);

            return GetIsObjectValid(GetAreaFromLocation(targetLocation))
                ? GetPositionFromLocation(targetLocation)
                : GetPosition(activator);
        }

        private static Vector3 ResolveActivationTargetingDestination(
            uint activator,
            uint target,
            Location targetLocation)
        {
            if (GetIsObjectValid(target))
                return GetPosition(target);

            return GetIsObjectValid(GetAreaFromLocation(targetLocation))
                ? GetPositionFromLocation(targetLocation)
                : GetPosition(activator);
        }

        private static float ResolveActivationTargetingRotation(
            uint activator,
            uint target,
            Location targetLocation)
        {
            var origin = GetPosition(activator);
            var destination = ResolveActivationTargetingDestination(activator, target, targetLocation);
            var deltaX = destination.X - origin.X;
            var deltaY = destination.Y - origin.Y;

            if (Math.Abs(deltaX) <= 0.01f && Math.Abs(deltaY) <= 0.01f)
                return GetFacing(activator) * ((float)Math.PI / 180f);

            return (float)Math.Atan2(deltaY, deltaX);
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
                !_queuedWeaponAttacks.TryGetValue(activator, out var reservation)) return null;
            var abilityId = GetLocalString(activator, ActiveAbilityIdName);
            if (string.IsNullOrWhiteSpace(abilityId)) return null;
            reservation.IsCaptured = true;
            var launchArea = GetArea(activator);
            return () =>
            {
                if (!_queuedWeaponAttacks.TryGetValue(activator, out var currentReservation) ||
                    !ReferenceEquals(currentReservation, reservation)) return;
                if (!GetIsObjectValid(activator))
                {
                    _queuedWeaponAttacks.Remove(activator);
                    _cancelledQueuedWeaponAbilities.Remove(activator);
                    return;
                }
                if (GetLocalString(activator, ActiveAbilityIdName) != abilityId) return;
                if (GetIsDead(activator) || GetCurrentHitPoints(activator) <= 0 || GetArea(activator) != launchArea ||
                    !GetIsObjectValid(target) || GetIsDead(target) || GetArea(target) != launchArea)
                {
                    // The readied ability remains available after a discarded projectile,
                    // but its old launcher must not reserve every later attack. A queue a
                    // control cancelled during the flight is cleared instead.
                    _queuedWeaponAttacks.Remove(activator);
                    ReleaseReservedQueuedWeaponAbility(activator);
                    return;
                }
                ResolveQueuedWeaponAbilityHitCore(activator, target, item, abilityId, reservation, beforeImpact);
            };
        }

        private static void ResolveQueuedWeaponAbilityHitCore(uint activator, uint target, uint item,
            string expectedAbilityId, QueuedWeaponAttackReservation expectedReservation, Action beforeImpact)
        {
            if (!GetIsObjectValid(activator)) return;
            if (expectedAbilityId != null && GetLocalString(activator, ActiveAbilityIdName) != expectedAbilityId) return;

            var targetLocation = GetLocation(target);

            if (expectedReservation != null &&
                (!_queuedWeaponAttacks.TryGetValue(activator, out var currentReservation) ||
                 !ReferenceEquals(currentReservation, expectedReservation))) return;
            if (_queuedWeaponAttacks.TryGetValue(activator, out var reservation))
            {
                if (reservation.Weapon != item &&
                    (reservation.Projectile == OBJECT_INVALID || reservation.Projectile != item))
                    return;

                // After a control cancelled the queue, only the reserved attack may still deliver it: a hit
                // on any other target is an ordinary hit and leaves the reservation for its own hit. The
                // item_on_hit callback carries no attack identity, so on the reserved target the reserved
                // hit is told apart by order: the reservation is the first roll that landed while the ability
                // was queued, and the engine runs on-hits in the order its rolls landed (projectiles in
                // launch order), so no later roll's callback can arrive before it.
                if (_cancelledQueuedWeaponAbilities.ContainsKey(activator) && reservation.Target != target)
                    return;

                // Ability damage and scaling come from the launcher, even when its projectile
                // delivered the callback. Another hand's item cannot consume this reservation.
                item = reservation.Weapon;
            }

            // If this method was triggered by our own armor (from getting hit), return.
            if (GetBaseItemType(item) == BaseItem.Armor) return;

            var activeAbilityEffectivePerkLevel = GetLocalInt(activator, ActiveAbilityEffectivePerkLevelName);

            if (!TryGetQueuedWeaponAbility(activator, out var abilityDetail))
                return;

            var activeWeaponAbility = (FeatType)GetLocalInt(activator, ActiveAbilityFeatIdName);
            if (!Combat.CanItemTriggerWeaponAbility(item, abilityDetail.SkillType))
                return;

            beforeImpact?.Invoke();
            HandleStealthBreaking(activator, abilityDetail);
            var impactEnded = false;
            _resolvingQueuedWeaponAbilities.Add(activator);
            using var recorderAttribution = CombatRecorder.BeginAbilityAttribution(activator, abilityDetail, activeWeaponAbility);
            try
            {
                var weaponTraits = _queuedWeaponTraits.GetValueOrDefault(activator);
                // Ranged item_on_hit arrives through ammunition. The reserved attack
                // weapon, rather than that projectile, owns this activation's budget.
                if (weaponTraits != null && reservation != null)
                    weaponTraits.PrimaryWeapon = reservation.Weapon;
                Ability.BeginAbilityImpact(activator, abilityDetail, triggeringWeapon: item,
                    triggeringWeaponDamage: reservation?.TriggeringWeaponDamage,
                    triggeringWeaponDamageType: reservation?.TriggeringWeaponDamageType,
                    weaponTraits: weaponTraits);
                abilityDetail.ImpactAction?.Invoke(activator, target, activeAbilityEffectivePerkLevel, targetLocation);
                var summary = Ability.EndAbilityImpact(activator);
                impactEnded = true;
                if (CombatRecorder.IsRecording)
                    CombatRecorder.RecordAbilityImpact(activator, target, targetLocation, abilityDetail, activeWeaponAbility, summary);
                Combat.ApplyAbilityActivatedEffects(activator, target, activeWeaponAbility, abilityDetail, summary);
                Combat.ApplyAbilityImpactEffects(activator, summary);

                if (!GetIsPC(activator))
                {
                    Mimicry.OnCreatureAbilityUsed(activator, activeWeaponAbility);
                }
            }
            finally
            {
                if (!impactEnded)
                {
                    Ability.AbortAbilityImpact(activator);
                }

                Combat.CompleteAbilityStaminaCostContext(activator, abilityDetail);
                _resolvingQueuedWeaponAbilities.Remove(activator);
                _cancelledQueuedWeaponAbilities.Remove(activator);
                _queuedWeaponAttacks.Remove(activator);
                _queuedWeaponTraits.Remove(activator);
                QueuedAttackAnimation.Stop(activator);
                DeleteLocalString(activator, ActiveAbilityIdName);
                DeleteLocalInt(activator, ActiveAbilityFeatIdName);
                DeleteLocalInt(activator, ActiveAbilityEffectivePerkLevelName);
                DelayCommand(0.2f, () => RestoreQueuedAbilityFeedbackIfNoQueuedAbility(activator));
            }
        }

        /// <summary>
        /// Whenever a player enters the server, any temporary variables related to ability execution
        /// will be removed from their PC.
        /// </summary>
        /// <summary>
        /// A creature destroyed before its queued weapon ability lands never reaches ClearQueuedAbility, and its
        /// object ID may be reused; drop its queued trait snapshot and reservation without touching the object.
        /// </summary>
        [NWNEventHandler(ScriptName.OnObjectDestroyed)]
        public static void ForgetDestroyedQueuedWeaponAbility()
        {
            var creature = OBJECT_SELF;
            _queuedWeaponTraits.Remove(creature);
            _queuedWeaponAttacks.Remove(creature);
            _cancelledQueuedWeaponAbilities.Remove(creature);
            _resolvingQueuedWeaponAbilities.Remove(creature);
        }

        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void ClearTemporaryQueuedVariables()
        {
            var player = GetEnteringObject();

            ClearQueuedAbility(player);
        }

        /// <summary>
        /// Whenever a player starts resting, clear any queued abilities.
        /// </summary>
        [NWNEventHandler(ScriptName.OnRestStarted)]
        public static void ClearTemporaryQueuedVariablesOnRest()
        {
            ClearQueuedAbility(OBJECT_SELF);
        }

        /// <summary>
        /// Whenever a player equips an item, clear any queued abilities.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSWLORItemEquipValidBefore)]
        [NWNEventHandler(ScriptName.OnItemUnequipBefore)]
        public static void ClearTemporaryQueuedVariablesOnEquip()
        {
            ClearQueuedAbility(OBJECT_SELF);
        }

        /// <summary>
        /// Clears queued ability state and animation replacements, including after death.
        /// </summary>
        /// <param name="player">The player to clear</param>
        public static void ClearQueuedAbility(uint player)
        {
            _queuedWeaponAttacks.Remove(player);
            _cancelledQueuedWeaponAbilities.Remove(player);
            _queuedWeaponTraits.Remove(player);
            QueuedAttackAnimation.Stop(player);
            Combat.ClearQueuedWeaponAbilityActivationBonuses(player);
            Combat.ClearQueuedWeaponAbilityAttemptBonuses(player);
            var featType = (FeatType)GetLocalInt(player, ActiveAbilityFeatIdName);
            if (Ability.IsFeatRegistered(featType))
            {
                Combat.CompleteAbilityStaminaCostContext(player, Ability.GetAbilityDetail(featType));
            }

            RestoreQueuedAbilityFeedback(player);
            DeleteLocalString(player, ActiveAbilityIdName);
            DeleteLocalInt(player, ActiveAbilityFeatIdName);
            DeleteLocalInt(player, ActiveAbilityEffectivePerkLevelName);
        }

        private static void SuppressQueuedAbilityFeedback(uint player)
        {
            if (!GetIsPC(player))
                return;

            var wasHidden = FeedbackPlugin.GetFeedbackMessageHidden(FeedbackMessageTypes.CombatWeaponNotEffective, player);
            SetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackSuppressedName, 1);
            SetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName, wasHidden ? 1 : 0);
            FeedbackPlugin.SetFeedbackMessageHidden(FeedbackMessageTypes.CombatWeaponNotEffective, true, player);
        }

        private static void RestoreQueuedAbilityFeedback(uint player)
        {
            if (!GetIsPC(player))
                return;

            if (GetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackSuppressedName) == 0)
                return;

            var wasHidden = GetLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName) != 0;
            FeedbackPlugin.SetFeedbackMessageHidden(FeedbackMessageTypes.CombatWeaponNotEffective, wasHidden, player);
            DeleteLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackSuppressedName);
            DeleteLocalInt(player, ActiveAbilityWeaponIneffectiveFeedbackWasHiddenName);
        }

        private static void RestoreQueuedAbilityFeedbackIfNoQueuedAbility(uint player)
        {
            if (!string.IsNullOrWhiteSpace(GetLocalString(player, ActiveAbilityIdName)))
                return;

            RestoreQueuedAbilityFeedback(player);
        }
    }
}
