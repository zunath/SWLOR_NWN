using System.Collections.Generic;
using System.Numerics;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The interruption of a cast or channel (part of the UsePerkFeat split, Readmes/MaintainabilityRefactorUsePerkFeatSplit.md),
    /// moved from <c>UsePerkFeat</c> unchanged, with the reload hook that interrupts every cast. It names Abilities code
    /// (<c>AbilityAnimationBinding</c>, the attack resume), so Combat, the AI and the twin pistol ability reach it through
    /// <see cref="IAbilityActivationInterruption"/>. The hook interrupts through a <c>protected virtual</c> method so a unit test
    /// can answer it.
    /// </summary>
    public class AbilityInterruptionService : IAbilityInterruptionService
    {
        private readonly IAbilityImpactState _impactState;
        private readonly ICombatRecorderService _combatRecorder;
        private readonly ICombatRecordAbilityService _combatRecordAbility;
        private readonly IMessagingService _messaging;
        private readonly IPlayerNameService _playerName;
        private readonly IActivityService _activity;
        private readonly ICombatResourcesService _combatResources;
        private readonly INamedAnimationService _namedAnimation;
        private readonly IAbilityActivationStepsService _activationSteps;

        public AbilityInterruptionService(
            IAbilityImpactState impactState,
            ICombatRecorderService combatRecorder,
            ICombatRecordAbilityService combatRecordAbility,
            IMessagingService messaging,
            IPlayerNameService playerName,
            IActivityService activity,
            ICombatResourcesService combatResources,
            INamedAnimationService namedAnimation,
            IAbilityActivationStepsService activationSteps)
        {
            _impactState = impactState;
            _combatRecorder = combatRecorder;
            _combatRecordAbility = combatRecordAbility;
            _messaging = messaging;
            _playerName = playerName;
            _activity = activity;
            _combatResources = combatResources;
            _namedAnimation = namedAnimation;
            _activationSteps = activationSteps;
        }

        /// <summary>
        /// Interrupts the creature's cast when taking damage breaks that ability; other casts continue.
        /// </summary>
        public bool InterruptActivationOnDamage(uint creature, uint damagedBy)
        {
            return _impactState.TryGetActiveAbilityActivation(creature, out var activation) &&
                   activation.Ability.IsInterruptedByDamage &&
                   InterruptAbilityActivation(creature, activation.ActivationId, CombatRecordInterruptCause.Damage, damagedBy);
        }

        /// <summary>
        /// Interrupts the creature's current cast or channel, if one is active.
        /// </summary>
        public bool InterruptAbilityActivation(uint activator)
        {
            return InterruptAbilityActivation(activator, null, CombatRecordInterruptCause.Other, OBJECT_INVALID);
        }

        public bool InterruptAbilityActivation(uint activator, string expectedActivationId) =>
            InterruptAbilityActivation(activator, expectedActivationId, CombatRecordInterruptCause.Other);

        /// <summary>Cancels only the captured activation, preserving its interruption cause.</summary>
        public bool InterruptAbilityActivation(
            uint activator, string expectedActivationId, CombatRecordInterruptCause cause) =>
            InterruptAbilityActivation(activator, expectedActivationId, cause, OBJECT_INVALID);

        public bool InterruptAbilityActivation(
            uint activator, string expectedActivationId, CombatRecordInterruptCause cause, uint damagedBy)
        {
            if (!_impactState.TryGetActiveAbilityActivation(activator, out var activation) ||
                !string.IsNullOrWhiteSpace(expectedActivationId) &&
                activation.ActivationId != expectedActivationId ||
                GetLocalInt(activator, activation.ActivationId) != (int)ActivationStatus.Started)
            {
                return false;
            }

            if (_combatRecorder.IsRecording)
                _combatRecordAbility.RecordAbilityInterrupted(activator, activation.Ability, cause, damagedBy);

            Log.WriteStructured(
                LogGroup.Server,
                "Ability activation interrupted: Activator={Activator} ActivationId={ActivationId} Ability={Ability} IsChanneled={IsChanneled}",
                activator,
                activation.ActivationId,
                activation.Ability.Name,
                activation.Ability.IsChanneled);

            RemoveEffectByTag(activator, "ACTIVATION_VFX");
            _activationSteps.CancelActivationTargetingTelegraphs(activation.TelegraphIds);
            if (GetIsPC(activator))
                PlayerPlugin.StopGuiTimingBar(activator, string.Empty);

            _messaging.SendMessageNearbyToPlayers(
                activator,
                receiver => $"{_playerName.GetDisplayName(receiver, activator)}'s ability has been interrupted.");
            SetLocalInt(activator, activation.ActivationId, (int)ActivationStatus.Interrupted);
            _activity.ClearBusy(activator);
            _activationSteps.ClearAbilityActivationIdleSnapshots(activator);

            if (activation.Ability.IsChanneled)
                activation.Ability.ChannelInterruptAction?.Invoke(activator);

            if (activation.IsAwaitingImpact)
                _combatResources.CompleteAbilityStaminaCostContext(activator, activation.Ability);

            if (AbilityAnimationBinding.ActivationClip(activation.Ability, GetIsPC(activator)) != null)
                _namedAnimation.Stop(activator, cancelQueuedAnimation: true);

            _impactState.RemoveActiveAbilityActivation(activator);
            _activationSteps.ResumeAttack(activator, activation.ResumeAttackTarget);
            return true;
        }

        // Recursive function which checks if player has moved since starting the casting.
        public void CheckForActivationInterruption(uint activator, string activationId, Vector3 originalPosition, bool repeat = true)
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
                DelayCommand(0.5f, () => CheckForActivationInterruption(activator, activationId, originalPosition));
        }

        /// <summary>
        /// While a hot reload quiesces this build (a <see cref="ReloadHookPhase.Quiesce"/> hook): every creature's cast or delayed impact is
        /// interrupted, as damage or movement interrupts it, which releases its busy flag, timing bar, channel and stamina context.
        /// The closures that would finish it are dropped by the reload and the activations are not carried, so the new build could
        /// neither finish nor interrupt it, and the caster would stay busy.
        /// </summary>
        [ReloadHook(ReloadHookPhase.Quiesce)]
        public void QuiesceForReload(IReadOnlyList<uint> players)
        {
            foreach (var activator in _impactState.GetActiveAbilityActivators())
                InterruptActivationForReload(activator);
        }

        /// <summary>The interruption of one activation, on its own so a unit test can answer it.</summary>
        protected virtual void InterruptActivationForReload(uint activator)
        {
            InterruptAbilityActivation(activator);
        }
    }
}
