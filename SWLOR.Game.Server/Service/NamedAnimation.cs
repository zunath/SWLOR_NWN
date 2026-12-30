using System;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.AstromechService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service;

/// <summary>Plays installed named animations through temporary, creature-local native animation mappings.</summary>
public static class NamedAnimation
{
    private const string PlaybackTokenVariable = "_NAMED_ANIMATION_PLAYBACK";
    // The client drops the hold when it sees this animation start. The server tells clients which animation a creature
    // plays every 0.2 seconds, and a slow frame shortens this one, so a shorter one can be over before any client hears of it.
    private const float HoldRemovalSpeed = 20f;
    private const float HoldRemovalSeconds = .3f;
    private static readonly NamedAnimationPlayback Playback = new(new NativeRuntime(), ReleaseIdlePose);

    /// <summary>
    /// Queues a clip without clearing existing actions. Native mappings are restored at
    /// completion or by a module-owned timeout if the queue is interrupted.
    /// </summary>
    /// <param name="onStarted">Receives the playback token when the queued clip begins, for <see cref="StopIfCurrent"/>.</param>
    public static void Queue(uint creature, AnimationClip clip, float? durationSeconds = null,
        AnimationEquipmentRequirement equipmentRequirement = AnimationEquipmentRequirement.Unrestricted,
        Action<string> onStarted = null)
    {
        var duration = Validate(clip, durationSeconds);
        if (!GetIsObjectValid(creature) || GetObjectType(creature) != ObjectType.Creature)
            throw new ArgumentException("Animation target must be a valid creature.", nameof(creature));
        if (Astromech.IsAstromech(creature))
        {
            // The authored clips are humanoid motions. An astromech works with its tool arm out for the same time,
            // or with its rod when the clip is a fishing one.
            AstromechWorkAnimation.Queue(creature, clip, duration, onStarted);
            return;
        }
        var request = equipmentRequirement == AnimationEquipmentRequirement.Unrestricted ? null : Playback.ReserveEquipmentPlayback(creature);
        string token = null;
        AssignCommand(creature, () =>
        {
            if (!Playback.CanStartEquipmentPlayback(creature, request)) return;
            ActionDoCommand(() =>
            {
                // A queued request may begin well after selection, possibly with other equipment:
                // choose the carrier and its hold mappings together when playback starts.
                // Invalidated requests leave the carrier native.
                var hold = AbilityAnimationEquipment.ReadHold(creature);
                var held = hold != AnimationWeaponHold.None;
                if (Playback.CanStartEquipmentPlayback(creature, request) && AbilityAnimationEquipment.IsCompatible(equipmentRequirement, creature))
                {
                    token = Playback.Begin(creature, clip, duration, weaponHold: hold, equipmentRequest: request);
                    onStarted?.Invoke(token);
                }
                PlayAnimation(held ? Animation.FireForgetDodgeSide : Animation.PointForward,
                    held ? clip.PlaybackSpeed(duration) : 1f, duration);
            });
            // Holds the queue for the clip, as the queued carrier action did.
            ActionWait(duration);
            ActionDoCommand(() => Playback.Complete(creature, token));
        });
    }

    /// <summary>
    /// Plays immediately using NWN's PlayAnimation semantics. Prefer Queue when existing actions must finish.
    /// holdMode chooses how native item holding layers are treated (see <see cref="NamedAnimationHold"/>).
    /// endOnEquipmentChange releases a clip that suits any weapon when one is swapped, as a restricted clip always is.
    /// </summary>
    public static string Play(uint creature, AnimationClip clip, float? durationSeconds = null,
        AnimationEquipmentRequirement equipmentRequirement = AnimationEquipmentRequirement.Unrestricted,
        bool fitToDuration = false, NamedAnimationHold holdMode = NamedAnimationHold.Auto, bool endOnEquipmentChange = false)
    {
        var duration = Validate(clip, durationSeconds);
        if (Astromech.IsAstromech(creature))
        {
            // The authored clips are humanoid motions. An astromech works with its tool arm out for the same time,
            // or with its rod when the clip is a fishing one. StopIfCurrent ends the motion by its token.
            return AstromechWorkAnimation.Play(creature, clip, duration);
        }
        if (!AbilityAnimationEquipment.IsCompatible(equipmentRequirement, creature)) return null;
        var nativeHold = holdMode is NamedAnimationHold.Auto or NamedAnimationHold.LiftInPlace
            ? AbilityAnimationEquipment.ReadHold(creature) : AnimationWeaponHold.None;
        var liftInPlace = holdMode == NamedAnimationHold.LiftInPlace && nativeHold == AnimationWeaponHold.Shoulder;
        var hold = holdMode == NamedAnimationHold.ClearTorch ? AnimationWeaponHold.Torch :
            holdMode == NamedAnimationHold.Auto ? nativeHold : AnimationWeaponHold.None;
        var held = hold != AnimationWeaponHold.None;
        var speed = held || fitToDuration ? clip.PlaybackSpeed(duration) : 1f;
        // AssignCommand is a deferred closure in SWLOR. Reserve ownership now so
        // the caller can stop it even before that closure runs (for example on close).
        var request = equipmentRequirement == AnimationEquipmentRequirement.Unrestricted && !endOnEquipmentChange
            ? null : Playback.ReserveEquipmentPlayback(creature);
        var token = Playback.Begin(creature, clip, duration, completeAtDuration: true, weaponHold: hold, equipmentRequest: request,
            liftShoulderHoldInPlace: liftInPlace, liftTorchHoldInPlace: holdMode == NamedAnimationHold.LiftTorchInPlace);
        return PlayMapped(creature, token, duration,
            held ? Animation.FireForgetDodgeSide : Animation.PointForward, speed);
    }

    private static string PlayMapped(uint creature, string token, float duration,
        Animation carrier = Animation.PointForward, float speed = 1f)
    {
        try
        {
            AssignCommand(creature, () =>
            {
                if (!Playback.IsCurrent(creature, token)) return;
                try
                {
                    PlayAnimation(carrier, speed, duration);
                    Playback.TrackCarrier(creature, token);
                }
                catch { Playback.Complete(creature, token); throw; }
            });
        }
        catch { Playback.Complete(creature, token); throw; }
        return token;
    }

    /// <summary>
    /// True when a clip can loop for longer than its own length on this creature. A held weapon (rifle, cannon, two-handed or polearm)
    /// is played through a one-shot carrier that scales the clip to fit the duration, so an open-ended loop is not possible there and
    /// callers keep the native pose.
    /// </summary>
    public static bool CanLoop(uint creature) => AbilityAnimationEquipment.ReadHold(creature) == AnimationWeaponHold.None;

    /// <summary>
    /// Stops only this caller's playback. The token belongs either to an astromech's work motion
    /// or to a named clip or native animation, which may also have a queued action to cancel.
    /// </summary>
    public static bool StopIfCurrent(uint creature, string token, bool cancelQueuedAnimation = false) =>
        AstromechWorkAnimation.StopIfCurrent(creature, token) || Playback.StopIfCurrent(creature, token, cancelQueuedAnimation);

    /// <summary>Previews a native one-shot with the same stop and supersession ownership as named clips.</summary>
    public static string PlayNativePreview(uint creature, Animation animation, float speed = 1f)
    {
        if (!float.IsFinite(speed) || speed <= 0f) throw new ArgumentOutOfRangeException(nameof(speed));
        AstromechWorkAnimation.ReleaseForNativePlayback(creature);
        return PlayOwnedNative(creature, Playback.BeginNative(creature), animation, speed, 0f);
    }

    /// <summary>Holds a native animation at once for the duration; its token stops only this playback.</summary>
    public static string PlayNative(uint creature, Animation animation, float durationSeconds)
    {
        if (!float.IsFinite(durationSeconds) || durationSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        AstromechWorkAnimation.ReleaseForNativePlayback(creature);
        return PlayOwnedNative(creature, Playback.BeginNative(creature, durationSeconds), animation, 1f, durationSeconds);
    }

    private static string PlayOwnedNative(uint creature, string token, Animation animation, float speed, float durationSeconds)
    {
        try
        {
            AssignCommand(creature, () =>
            {
                if (!Playback.IsCurrent(creature, token)) return;
                try
                {
                    PistolAnimationRemap.PlayAnimationPreservingExplicitThrow(
                        creature, animation, speed, durationSeconds, immediate: true, releaseAuthoredPose: false);
                }
                catch
                {
                    if (Playback.IsCurrent(creature, token)) Playback.ReleaseForNativePlayback(creature);
                    throw;
                }
            });
        }
        catch
        {
            if (Playback.IsCurrent(creature, token)) Playback.ReleaseForNativePlayback(creature);
            throw;
        }
        return token;
    }

    public static void ClearOnDeath(uint creature) => Playback.ClearOnDeath(creature);

    [NWNEventHandler(ScriptName.OnSWLORItemEquipValidBefore)]
    public static void OnEquipping() =>
        OnEquipmentChanging(OBJECT_SELF, (InventorySlot)Convert.ToInt32(EventsPlugin.GetEventData("SLOT")));

    [NWNEventHandler(ScriptName.OnItemUnequipBefore)]
    public static void OnUnequipping() =>
        OnEquipmentChanging(OBJECT_SELF, Item.GetItemSlot(OBJECT_SELF, StringToObject(EventsPlugin.GetEventData("ITEM"))));

    /// <summary>Stops restricted and weapon-held poses before equipment changes, preserving the ability's cast/channel and queued actions.</summary>
    private static void OnEquipmentChanging(uint creature, InventorySlot slot)
    {
        if (!AbilityAnimationEquipment.IsHand(slot) && Playback.IsWindupPlaying(creature)) return;
        if (Playback.InvalidateEquipmentPlayback(creature))
            PlayNativePreview(creature, Animation.LoopingPause);
    }

    public static void ReleaseForNativePlayback(uint creature) => Playback.ReleaseForNativePlayback(creature);

    /// <summary>Remembers a cast's windup so <see cref="ReplaceWindup"/> ends that playback and no other.</summary>
    public static void TrackWindup(uint creature, string token) => Playback.TrackWindup(creature, token);

    /// <summary>
    /// Queues the animation a cast's windup leads into, in the windup's place. Call it in the creature's own context, with
    /// <paramref name="queueAnimation"/> calling ActionPlayAnimation.
    /// </summary>
    /// <param name="liftHoldSeconds">
    /// Outside combat a two-handed weapon, polearm or rifle rests in a carrying hold, which bends the arm of any native
    /// animation. This drops the hold first, which starts the animation 0.3 seconds later, and keeps it off for that
    /// long. The client drops the hold itself once the engine puts the creature in combat, as dealing damage does, so leave
    /// this at zero when that is about to happen. For players only: other creatures get a new attack order a moment after
    /// every cast, which would erase the animation before it starts.
    /// </param>
    public static void ReplaceWindup(uint creature, Action queueAnimation, float liftHoldSeconds = 0f)
    {
        var hold = liftHoldSeconds > 0f && GetIsPC(creature) && !GetIsInCombat(creature)
            ? AbilityAnimationEquipment.ReadHold(creature) : AnimationWeaponHold.None;
        Playback.ReplaceWindup(creature, queueAnimation, hold, HoldRemovalSeconds + liftHoldSeconds);
    }

    /// <summary>Ends a cast's windup that nothing follows, keeping everything the creature has queued.</summary>
    public static void EndWindup(uint creature) => StopKeepingQueue(creature, Playback.GetWindup(creature));

    /// <summary>Stops only this playback and returns an idle creature to its ready pose, keeping everything it has queued.</summary>
    public static void StopKeepingQueue(uint creature, string token)
    {
        if (AstromechWorkAnimation.StopIfCurrent(creature, token)) return;
        if (!Playback.StopKeepingQueue(creature, token)) return;
        // The playback's own release skips creatures in combat.
        AssignCommand(creature, () =>
        {
            if (GetCurrentHitPoints(creature) > 0 && !CreatureActionQueue.HasActions(creature))
                PlayAnimation(Animation.LoopingPause, 1f, .1f);
        });
    }

    /// <summary>
    /// Releases a started authored pose; optionally cancels its current scripted animation action.
    /// Clips still waiting for their queued begin have not claimed playback ownership.
    /// </summary>
    public static void Stop(uint creature, bool cancelQueuedAnimation = false) =>
        Playback.Stop(creature, cancelQueuedAnimation);

    private static void ReleaseIdlePose(uint creature, Func<bool> stillOwnsExit)
    {
        // Leave the emote while its authored exit remains mapped. Re-check ownership and
        // activity inside AssignCommand: another ability or movement may start before it runs.
        AssignCommand(creature, () =>
        {
            if (!stillOwnsExit() || GetCurrentHitPoints(creature) <= 0 || GetIsInCombat(creature) ||
                GetCurrentAction(creature) != ActionType.Invalid) return;
            PlayAnimation(Animation.LoopingPause, 1f, .1f);
        });
    }

    private static float Validate(AnimationClip clip, float? duration)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var value = duration ?? clip.Duration;
        if (!float.IsFinite(value) || value <= 0 || value > 600) throw new ArgumentOutOfRangeException(nameof(duration));
        return value;
    }

    private sealed class NativeRuntime : INamedAnimationRuntime
    {
        public bool IsValid(uint creature) => GetIsObjectValid(creature) && GetObjectType(creature) == ObjectType.Creature;
        public string GetToken(uint creature) => GetLocalString(creature, PlaybackTokenVariable);
        public void SetToken(uint creature, string token)
        {
            if (string.IsNullOrEmpty(token)) DeleteLocalString(creature, PlaybackTokenVariable);
            else SetLocalString(creature, PlaybackTokenVariable, token);
        }
        public void Replace(uint creature, string source, string replacement) => ReplaceObjectAnimation(creature, source, replacement);
        public ActionType CurrentAction(uint creature) => GetCurrentAction(creature);
        public void ClearActions(uint creature) => ClearAllActions(oObject: creature);
        public bool EndLeadingAnimation(uint creature) => CreatureActionQueue.EndLeadingAnimation(creature);
        public void MoveQueuedAnimationToFront(uint creature) => CreatureActionQueue.MoveQueuedAnimationToFront(creature);
        public void ShowReadyPose(uint creature) => CreatureActionQueue.ShowReadyPose(creature);
        public int? GetLeadingAnimationId(uint creature) => CreatureActionQueue.GetLeadingAnimationId(creature);
        public void QueueHoldRemoval(uint creature) =>
            ActionPlayAnimation(Animation.FireForgetDodgeSide, HoldRemovalSpeed, HoldRemovalSeconds);
        public bool HasActions(uint creature) => CreatureActionQueue.HasActions(creature);
        public bool HasOtherActions(uint creature) => CreatureActionQueue.HasActionsBesidesLeadingAnimation(creature);
        public void Schedule(float seconds, Action callback) => AssignCommand(GetModule(), () => DelayCommand(seconds, callback));
    }
}
