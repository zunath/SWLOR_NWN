using System;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Restores the former pistol attack animation while retaining the native sling base item
    /// behavior required for one-handed pistols and bullet ammunition. The former animation is
    /// only safe with an empty offhand because it uses both hands.
    /// The logic that used to be static in <c>PistolAnimationRemap</c> is folded here unchanged; its event handlers run on the
    /// container's instance, and static callers reach it through <c>GameServices.PistolAnimationRemap</c>. It answers
    /// <see cref="IExplicitThrowAnimation"/> for <see cref="INamedAnimationService"/>, which receives it at boot
    /// (<see cref="RegisterExplicitThrowAnimation"/>), because this service plays through the named animation service.
    /// </summary>
    public class PistolAnimationService : IPistolAnimationService
    {
        private const string PistolAnimationRemapActiveVariable = "PISTOL_ANIM_REMAP_ACTIVE";
        private const string PairedPistolAnimationRemapActiveVariable = "PAIRED_PISTOL_ANIM_REMAP_ACTIVE";
        private const string ExplicitThrowSuspendCountVariable = "PISTOL_ANIM_THROW_SUSPEND_COUNT";
        private const string AnimationCallbackGenerationVariable = "PISTOL_ANIM_CALLBACK_GENERATION";
        private const float MinimumExplicitThrowRestoreDelaySeconds = 1.1f;
        public const string SlingAttackAnimation = "throwr";
        public const string FormerPistolAttackAnimation = "bowshot";
        public const string PistolShotSound = "cb_sh_blstrfire1";

        private readonly IItemService _item;
        private readonly INamedAnimationService _namedAnimation;
        private readonly ITwinPistolEquipmentService _twinPistolEquipment;
        private readonly ICombatPairedRangedPresentationService _combatPairedRangedPresentation;

        public PistolAnimationService(
            IItemService item,
            INamedAnimationService namedAnimation,
            ITwinPistolEquipmentService twinPistolEquipment,
            ICombatPairedRangedPresentationService combatPairedRangedPresentation)
        {
            _item = item;
            _namedAnimation = namedAnimation;
            _twinPistolEquipment = twinPistolEquipment;
            _combatPairedRangedPresentation = combatPairedRangedPresentation;
        }

        /// <summary>
        /// Gives the named animation service this service as its explicit throw play. A reload reruns it, so the rebuilt named
        /// animation service plays native previews through the rebuilt remap before any player acts.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterExplicitThrowAnimation()
        {
            _namedAnimation.RegisterExplicitThrowAnimation(this);
        }

        /// <summary>
        /// Synchronizes a player creature's pistol animation when it enters the module, run by
        /// <c>SavedAnimationMappings</c> after it clears the mappings the character brought back.
        /// </summary>
        public void SynchronizeOnLogin(uint player)
        {
            ResetTransientSuspensionAndSyncAnimationState(player);
        }

        /// <summary>
        /// Synchronizes a spawned creature's pistol animation.
        /// </summary>
        [NWNEventHandler(ScriptName.OnCreatureSpawnAfter)]
        public void OnCreatureSpawn()
        {
            ResetTransientSuspensionAndSyncAnimationState(OBJECT_SELF);
        }

        /// <summary>
        /// Reapplies the correct pistol animation after a player respawns.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleRespawn)]
        public void OnPlayerRespawn()
        {
            ResetTransientSuspensionAndSyncAnimationState(GetLastRespawnButtonPresser());
        }

        /// <summary>
        /// Synchronizes the pistol animation after an item is equipped.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        public void OnItemEquip()
        {
            SyncAnimationState(OBJECT_SELF, false);
        }

        /// <summary>
        /// Synchronizes the pistol animation after an item is unequipped.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public void OnItemUnequip()
        {
            SyncAnimationState(OBJECT_SELF, false);
        }

        /// <summary>
        /// Restores the ammunition shot sound skipped by the replacement bow animation.
        /// Native sling attacks continue to play their configured sound and must not be doubled.
        /// </summary>
        [NWNEventHandler(ScriptName.OnBroadcastSafeProjectileBefore)]
        public void OnWeaponProjectileCreated()
        {
            var attacker = OBJECT_SELF;
            if (GetIsObjectValid(attacker) &&
                GetLocalBool(attacker, PairedPistolAnimationRemapActiveVariable) &&
                _twinPistolEquipment.IsActivePair(attacker))
            {
                AssignCommand(attacker, () => PlaySound(PistolShotSound));
                return;
            }
            if (!GetIsObjectValid(attacker) ||
                !ShouldPlayRemappedPistolShotSound(
                    GetLocalBool(attacker, PistolAnimationRemapActiveVariable),
                    GetLocalInt(attacker, ExplicitThrowSuspendCountVariable),
                    GetEquippedBaseItem(attacker, InventorySlot.RightHand),
                    GetEquippedBaseItem(attacker, InventorySlot.LeftHand)))
            {
                return;
            }

            AssignCommand(attacker, () => PlaySound(PistolShotSound));
        }

        /// <summary>
        /// Determines whether the equipped loadout can safely use the former two-handed pistol attack.
        /// </summary>
        public bool ShouldUseFormerPistolAttackAnimation(
            BaseItem? rightHandBaseItem,
            BaseItem? leftHandBaseItem)
        {
            return rightHandBaseItem.HasValue &&
                   _item.PistolBaseItemTypes.Contains(rightHandBaseItem.Value) &&
                   !leftHandBaseItem.HasValue;
        }

        /// <summary>
        /// Determines whether an attack needs the shot sound normally emitted by the sling animation.
        /// </summary>
        public bool ShouldPlayRemappedPistolShotSound(
            bool isRemapActive,
            int explicitThrowSuspendCount,
            BaseItem? rightHandBaseItem,
            BaseItem? leftHandBaseItem)
        {
            return isRemapActive &&
                   explicitThrowSuspendCount == 0 &&
                   ShouldUseFormerPistolAttackAnimation(rightHandBaseItem, leftHandBaseItem);
        }

        /// <summary>
        /// Determines whether an explicit animation needs the persistent pistol remap suspended.
        /// </summary>
        public static bool ShouldSuspendForExplicitThrow(
            Animation animation,
            bool isPistolRemapActive)
        {
            return animation == Animation.ThrowGrenade && isPistolRemapActive;
        }

        /// <summary>
        /// Determines whether a delayed animation callback belongs to the current lifecycle.
        /// </summary>
        public static bool ShouldApplyDelayedAnimationCallback(
            int callbackGeneration,
            int currentGeneration)
        {
            return callbackGeneration == currentGeneration;
        }

        /// <summary>
        /// Plays an animation while preserving explicit throws from the persistent pistol remap.
        /// </summary>
        public void PlayAnimationPreservingExplicitThrow(
            uint creature,
            Animation animation)
        {
            var suspendedRemap = SuspendForExplicitThrow(creature, animation);
            ActionPlayAnimation(animation);

            if (suspendedRemap)
                ScheduleRemapAfterExplicitThrow(creature, MinimumExplicitThrowRestoreDelaySeconds);
        }

        /// <summary>
        /// Plays a timed animation while preserving explicit throws from the persistent pistol remap.
        /// </summary>
        public void PlayAnimationPreservingExplicitThrow(
            uint creature,
            Animation animation,
            float speed,
            float durationSeconds,
            bool immediate = false,
            bool releaseAuthoredPose = true)
        {
            // Native previews have already claimed playback ownership and released old mappings.
            if (immediate && releaseAuthoredPose) _namedAnimation.ReleaseForNativePlayback(creature);
            var suspendedRemap = SuspendForExplicitThrow(creature, animation);
            if (immediate) PlayAnimation(animation, speed, durationSeconds);
            else ActionPlayAnimation(animation, speed, durationSeconds);

            if (suspendedRemap)
            {
                ScheduleRemapAfterExplicitThrow(
                    creature,
                    Math.Max(durationSeconds, MinimumExplicitThrowRestoreDelaySeconds));
            }
        }

        /// <summary>
        /// Plays an animation with its configured temporary replacement while preserving explicit
        /// throws from the persistent pistol remap.
        /// </summary>
        public void PlayAnimationWithTemporaryReplacementPreservingExplicitThrow(
            uint creature,
            Animation animation,
            float speed,
            float durationSeconds,
            string sourceAnimationName,
            string replacementAnimationName,
            float replacementRestoreDelaySeconds)
        {
            var suspendedRemap = SuspendForExplicitThrow(creature, animation);
            ReplaceObjectAnimation(creature, sourceAnimationName, replacementAnimationName);
            ActionPlayAnimation(animation, speed, durationSeconds);
            var callbackGeneration = GetLocalInt(creature, AnimationCallbackGenerationVariable);
            DelayCommand(replacementRestoreDelaySeconds, () =>
            {
                if (!ShouldApplyDelayedAnimationCallback(creature, callbackGeneration))
                    return;

                ReplaceObjectAnimation(creature, sourceAnimationName);
            });

            if (suspendedRemap)
            {
                ScheduleRemapAfterExplicitThrow(
                    creature,
                    Math.Max(
                        Math.Max(durationSeconds, replacementRestoreDelaySeconds),
                        MinimumExplicitThrowRestoreDelaySeconds));
            }
        }

        /// <summary>
        /// Clears throw state that cannot survive an export or lifecycle transition, then reapplies
        /// the persistent remap for the creature's current loadout.
        /// </summary>
        private void ResetTransientSuspensionAndSyncAnimationState(uint creature)
        {
            if (!GetIsObjectValid(creature))
                return;

            SetLocalInt(
                creature,
                AnimationCallbackGenerationVariable,
                unchecked(GetLocalInt(creature, AnimationCallbackGenerationVariable) + 1));
            DeleteLocalInt(creature, ExplicitThrowSuspendCountVariable);
            SyncAnimationState(creature, true);
        }

        /// <summary>
        /// Applies or removes the persistent pistol remap to match the creature's current loadout.
        /// </summary>
        private void SyncAnimationState(uint creature, bool forceApply)
        {
            if (!GetIsObjectValid(creature))
                return;

            var shouldUseFormerAnimation = ShouldUseFormerPistolAttackAnimation(creature);
            var isRemapActive = GetLocalBool(creature, PistolAnimationRemapActiveVariable);
            var isPairedRemapActive = GetLocalBool(creature, PairedPistolAnimationRemapActiveVariable);
            if (_twinPistolEquipment.IsActivePair(creature))
            {
                _combatPairedRangedPresentation.Prepare(creature);
                if (forceApply || !isPairedRemapActive)
                    ReplaceObjectAnimation(creature, SlingAttackAnimation, AuthoredAnimation.TwinPistolCycle.Name);
                DeleteLocalBool(creature, PistolAnimationRemapActiveVariable);
                SetLocalBool(creature, PairedPistolAnimationRemapActiveVariable, true);
                return;
            }
            _combatPairedRangedPresentation.Release(creature);
            if (isPairedRemapActive)
            {
                ReplaceObjectAnimation(creature, SlingAttackAnimation);
                DeleteLocalBool(creature, PairedPistolAnimationRemapActiveVariable);
            }

            if (shouldUseFormerAnimation && (forceApply || !isRemapActive))
            {
                ReplaceObjectAnimation(
                    creature,
                    SlingAttackAnimation,
                    FormerPistolAttackAnimation);
                SetLocalBool(creature, PistolAnimationRemapActiveVariable, true);
                Log.WriteStructured(
                    LogGroup.Server,
                    "Pistol animation remap changed: Creature={Creature} Action={Action} Animation={Animation}",
                    creature,
                    "Apply",
                    FormerPistolAttackAnimation);
            }
            else if (!shouldUseFormerAnimation && isRemapActive)
            {
                ReplaceObjectAnimation(creature, SlingAttackAnimation);
                DeleteLocalBool(creature, PistolAnimationRemapActiveVariable);
                Log.WriteStructured(
                    LogGroup.Server,
                    "Pistol animation remap changed: Creature={Creature} Action={Action} Animation={Animation}",
                    creature,
                    "Restore",
                    SlingAttackAnimation);
            }
        }

        /// <summary>
        /// Determines whether a creature's current equipped loadout qualifies for the remap.
        /// </summary>
        private bool ShouldUseFormerPistolAttackAnimation(uint creature)
        {
            return ShouldUseFormerPistolAttackAnimation(
                GetEquippedBaseItem(creature, InventorySlot.RightHand),
                GetEquippedBaseItem(creature, InventorySlot.LeftHand));
        }

        /// <summary>
        /// Returns the equipped base item in a slot, or null when the slot is empty.
        /// </summary>
        private static BaseItem? GetEquippedBaseItem(uint creature, InventorySlot slot)
        {
            var item = GetItemInSlot(slot, creature);
            return GetIsObjectValid(item)
                ? GetBaseItemType(item)
                : (BaseItem?)null;
        }

        /// <summary>
        /// Temporarily removes the persistent remap when the requested animation uses its carrier.
        /// </summary>
        private static bool SuspendForExplicitThrow(uint creature, Animation animation)
        {
            var isRemapActive = GetIsObjectValid(creature) &&
                                (GetLocalBool(creature, PistolAnimationRemapActiveVariable) ||
                                 GetLocalBool(creature, PairedPistolAnimationRemapActiveVariable));
            if (!ShouldSuspendForExplicitThrow(animation, isRemapActive))
                return false;

            var suspendCount = GetLocalInt(creature, ExplicitThrowSuspendCountVariable);
            if (suspendCount == 0)
                ReplaceObjectAnimation(creature, SlingAttackAnimation);

            SetLocalInt(creature, ExplicitThrowSuspendCountVariable, suspendCount + 1);
            return true;
        }

        /// <summary>
        /// Restores a suspended remap after all overlapping explicit throws have completed.
        /// </summary>
        private void ScheduleRemapAfterExplicitThrow(uint creature, float delaySeconds)
        {
            var callbackGeneration = GetLocalInt(creature, AnimationCallbackGenerationVariable);
            DelayCommand(delaySeconds, () =>
            {
                if (!ShouldApplyDelayedAnimationCallback(creature, callbackGeneration))
                    return;

                var suspendCount = GetLocalInt(creature, ExplicitThrowSuspendCountVariable);
                if (suspendCount > 1)
                {
                    SetLocalInt(creature, ExplicitThrowSuspendCountVariable, suspendCount - 1);
                    return;
                }

                DeleteLocalInt(creature, ExplicitThrowSuspendCountVariable);
                if (GetLocalBool(creature, PairedPistolAnimationRemapActiveVariable) &&
                    _twinPistolEquipment.IsActivePair(creature))
                {
                    ReplaceObjectAnimation(creature, SlingAttackAnimation, AuthoredAnimation.TwinPistolCycle.Name);
                    return;
                }
                if (GetLocalBool(creature, PistolAnimationRemapActiveVariable) &&
                    ShouldUseFormerPistolAttackAnimation(creature))
                {
                    ReplaceObjectAnimation(
                        creature,
                        SlingAttackAnimation,
                        FormerPistolAttackAnimation);
                }
            });
        }

        /// <summary>
        /// Determines whether a delayed callback still belongs to the creature's current lifecycle.
        /// </summary>
        private static bool ShouldApplyDelayedAnimationCallback(
            uint creature,
            int callbackGeneration)
        {
            return GetIsObjectValid(creature) &&
                   ShouldApplyDelayedAnimationCallback(
                       callbackGeneration,
                       GetLocalInt(creature, AnimationCallbackGenerationVariable));
        }
    }
}
