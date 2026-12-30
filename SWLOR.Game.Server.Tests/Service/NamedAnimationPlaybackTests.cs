using System;
using System.Collections.Generic;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

public class NamedAnimationPlaybackTests
{
    [Test]
    public void MicrophoneOpeningClearsThePhysicalTorchAndLoopKeepsItSuppressed()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        var opening = playback.Begin(1, new AnimationClip("sw_voc_loop", 5.2f), 5.2f, weaponHold: AnimationWeaponHold.Torch);
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().Be("sw_voc_loop");
        runtime.Replacements[NamedAnimationPlayback.RifleHoldSource].Should().Be(NamedAnimationPlayback.TorchHoldSource);
        runtime.Replacements[NamedAnimationPlayback.TorchHoldSource].Should().Be(NamedAnimationPlayback.NoHoldName);
        playback.Complete(1, opening);
        var stale = runtime.Callbacks.ToArray();
        var loop = playback.Begin(1, new AnimationClip("sw_voc_loop", 5.2f), 600f, liftTorchHoldInPlace: true);
        foreach (var callback in stale) callback();
        playback.IsCurrent(1, loop).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().BeEmpty();
        runtime.Replacements[NamedAnimationPlayback.RifleHoldSource].Should().BeEmpty();
        runtime.Replacements[NamedAnimationPlayback.TorchHoldSource].Should().Be(NamedAnimationPlayback.NoHoldName);
        playback.InvalidateEquipmentPlayback(1).Should().BeTrue();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
    }

    [Test]
    public void RegularPlaybackOnlyClearsATorchMappingThatItPreviouslyOwned()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_wave", 2f), 2f);
        runtime.Replacements.Should().NotContainKey(NamedAnimationPlayback.TorchHoldSource);
        playback.Begin(1, new AnimationClip("sw_voc_loop", 5.2f), 600f, liftTorchHoldInPlace: true);
        var stale = runtime.Callbacks.ToArray();
        var next = playback.Begin(1, new AnimationClip("sw_wave", 2f), 2f);
        foreach (var callback in stale) callback();
        playback.IsCurrent(1, next).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.TorchHoldSource].Should().BeEmpty();
    }

    [Test]
    public void LiftingTheShoulderHoldInPlaceKeepsTheLoopingCarrierAndRestoresTheHoldAfterwards()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        var token = playback.Begin(1, new AnimationClip("sw_hrn_loop", 4f), 600f, liftShoulderHoldInPlace: true);

        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().Be("sw_hrn_loop");
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().BeEmpty("the loop must stay on the looping carrier");
        runtime.Replacements[NamedAnimationPlayback.RifleHoldSource].Should().BeEmpty();
        runtime.Replacements[NamedAnimationPlayback.ShoulderHoldSource].Should().Be(NamedAnimationPlayback.NoHoldName);

        playback.Complete(1, token);
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
    }

    [Test]
    public void RifleCarrierClearsTheExistingHoldAndSuppressesFutureHoldRefreshes()
    {
        ((int)Animation.FireForgetDodgeSide).Should().Be(global::NWN.Core.NWScript.ANIMATION_FIREFORGET_DODGE_SIDE);
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        var token = playback.Begin(1, new AnimationClip("sw_aimedshot", 1.8f), 1.8f, weaponHold: AnimationWeaponHold.Rifle);

        runtime.Replacements["dodges"].Should().Be("sw_aimedshot");
        runtime.Replacements["xbowr"].Should().Be(NamedAnimationPlayback.NoHoldName);
        runtime.Replacements["plpause1"].Should().Be("xbowr",
            "the second single-pass removal must target the existing physical hold, not the new no-op mapping");
        playback.Complete(1, token);
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
    }

    [Test]
    public void ShoulderCarrierClearsTheExistingHoldAndSuppressesFutureHoldRefreshes()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        var token = playback.Begin(1, new AnimationClip("sw_condstn", 2.7f), 2.7f, weaponHold: AnimationWeaponHold.Shoulder);

        runtime.Replacements["dodges"].Should().Be("sw_condstn");
        runtime.Replacements["plpause1"].Should().Be(NamedAnimationPlayback.NoHoldName);
        runtime.Replacements["xbowr"].Should().Be("plpause1",
            "the second single-pass removal must target the existing physical hold, not the new no-op mapping");
        playback.Complete(1, token);
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
    }

    [Test]
    public void SwitchingBetweenRifleAndShoulderPlaybackReplacesEveryHoldMapping()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_aimedshot", 1.8f), 1.8f, weaponHold: AnimationWeaponHold.Rifle);
        var oldCallbacks = runtime.Callbacks.ToArray();
        var shoulder = playback.Begin(1, new AnimationClip("sw_condstn", 2.7f), 2.7f, weaponHold: AnimationWeaponHold.Shoulder);

        foreach (var callback in oldCallbacks) callback();
        playback.IsCurrent(1, shoulder).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().Be("sw_condstn");
        runtime.Replacements[NamedAnimationPlayback.RifleHoldSource].Should().Be(NamedAnimationPlayback.ShoulderHoldSource);
        runtime.Replacements[NamedAnimationPlayback.ShoulderHoldSource].Should().Be(NamedAnimationPlayback.NoHoldName);
    }

    [Test]
    public void ANewRifleClipKeepsItsMappingsWhenAnOlderExitAndTimeoutRun()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        var first = playback.Begin(1, new AnimationClip("sw_aimedshot", 1.8f), 1.8f, weaponHold: AnimationWeaponHold.Rifle);
        playback.Complete(1, first);
        var oldCallbacks = runtime.Callbacks.ToArray();
        var second = playback.Begin(1, new AnimationClip("sw_headshot", 2), 2, weaponHold: AnimationWeaponHold.Rifle);

        foreach (var callback in oldCallbacks) callback();
        playback.StopIfCurrent(1, first).Should().BeFalse();
        playback.IsCurrent(1, second).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().Be("sw_headshot");
        runtime.Replacements[NamedAnimationPlayback.RifleHoldSource].Should().Be(NamedAnimationPlayback.NoHoldName);
        runtime.Replacements[NamedAnimationPlayback.ShoulderHoldSource].Should().Be("xbowr");
    }

    [Test]
    public void SwitchingFromRifleToRegularPlaybackRemovesEveryRifleMapping()
    {
        var runtime = new Runtime();
        var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_aimedshot", 1.8f), 1.8f, weaponHold: AnimationWeaponHold.Rifle);
        var oldCallbacks = runtime.Callbacks.ToArray();
        var regular = playback.Begin(1, new AnimationClip("sw_wave", 2), 2);

        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().BeEmpty();
        runtime.Replacements[NamedAnimationPlayback.RifleHoldSource].Should().BeEmpty();
        runtime.Replacements[NamedAnimationPlayback.ShoulderHoldSource].Should().BeEmpty();
        foreach (var callback in oldCallbacks) callback();
        playback.IsCurrent(1, regular).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().Be("sw_wave");
    }

    [TestCase(ActionType.MoveToPoint)]
    [TestCase(ActionType.AttackObject)]
    public void StoppingARifleClipRestoresMappingsWithoutClearingMovementOrCombat(ActionType action)
    {
        var runtime = new Runtime { Action = action };
        var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_aimedshot", 1.8f), 1.8f, weaponHold: AnimationWeaponHold.Rifle);
        var continued = false;
        runtime.Actions.Enqueue(() => continued = true);

        playback.Stop(1, cancelQueuedAnimation: true);
        runtime.Callbacks[^1]();
        runtime.RunActions();
        continued.Should().BeTrue();
        runtime.ClearedActions.Should().Be(0);
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
    }

    [Test]
    public void NativePreviewUsesNoAuthoredMappingsAndOldTimeoutCannotStopItsReplacement()
    {
        var runtime = new Runtime();
        var releases = 0;
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        playback.Begin(1, new AnimationClip("sw_old", 2), 2);
        var native = playback.BeginNative(1);
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        playback.IsCurrent(1, native).Should().BeTrue();
        var callbacks = runtime.Callbacks.ToArray();
        var authored = playback.Begin(1, new AnimationClip("sw_new", 2), 2);
        foreach (var callback in callbacks) callback();
        playback.StopIfCurrent(1, native).Should().BeFalse();
        playback.IsCurrent(1, authored).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().Be("sw_new");
        releases.Should().Be(0);
    }

    [Test]
    public void NativePreviewRepeatStopAndTimeoutPreserveNewerOwnershipAndNaturalNativeExit()
    {
        var runtime = new Runtime();
        var releases = 0;
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        var first = playback.BeginNative(1);
        var second = playback.BeginNative(1);
        playback.StopIfCurrent(1, first).Should().BeFalse();
        runtime.Callbacks[0]();
        playback.IsCurrent(1, second).Should().BeTrue();
        playback.StopIfCurrent(1, second).Should().BeTrue();
        releases.Should().Be(1);
        var third = playback.BeginNative(1);
        foreach (var callback in runtime.Callbacks.ToArray()) callback();
        playback.IsCurrent(1, third).Should().BeFalse();
        runtime.Token.Should().BeEmpty();
        releases.Should().Be(1, "native timeout must not force idle at a guessed model-specific duration");
        runtime.ClearedActions.Should().Be(0);
    }

    [TestCase(false)] [TestCase(true)]
    public void CancellationWithoutCurrentOwnershipPreservesUnrelatedQueuedWork(bool completed)
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        if (completed)
        {
            var token = playback.Begin(1, new AnimationClip("sw_finished", 2), 2);
            playback.Complete(1, token);
            runtime.Callbacks[^1]();
        }
        var continued = false;
        runtime.Actions.Enqueue(() => continued = true);
        playback.Stop(1, cancelQueuedAnimation: true);
        runtime.RunActions();
        continued.Should().BeTrue();
        runtime.ClearedActions.Should().Be(0);
        runtime.Token.Should().BeEmpty();
    }

    [Test]
    public void RepeatedCancellationDuringExitDoesNotClearNewQueuedWork()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_finished", 2), 2);
        playback.Stop(1, cancelQueuedAnimation: true);
        var continued = false;
        runtime.Actions.Enqueue(() => continued = true);
        playback.Stop(1, cancelQueuedAnimation: true);
        runtime.RunActions();
        continued.Should().BeTrue();
        runtime.ClearedActions.Should().Be(1);
    }

    [TestCase(ActionType.MoveToPoint, true)]
    [TestCase(ActionType.AttackObject, true)]
    [TestCase(ActionType.Invalid, false)]
    public void StoppingPreservesMovementCombatAndQueuesWithoutAnExplicitCancellation(ActionType action, bool cancel)
    {
        var runtime = new Runtime { Action = action }; var playback = new NamedAnimationPlayback(runtime);
        var continued = false;
        runtime.Actions.Enqueue(() => continued = true);
        playback.Stop(1, cancel);
        runtime.RunActions();
        continued.Should().BeTrue();
        runtime.ClearedActions.Should().Be(0);
    }

    [Test] public void CancellationOfAnActiveClipClearsTheQueueAndStillReleasesItsOwnedPose()
    {
        var runtime = new Runtime(); var releases = new List<uint>();
        var playback = new NamedAnimationPlayback(runtime, (creature, _) => releases.Add(creature));
        playback.Begin(1, new AnimationClip("sw_active", 2), 2);
        runtime.Actions.Enqueue(() => throw new InvalidOperationException("Cancelled action executed."));
        playback.Stop(1, cancelQueuedAnimation: true);
        runtime.RunActions();
        runtime.ClearedActions.Should().Be(1);
        releases.Should().Equal(1u);
        runtime.Callbacks[^1]();
        runtime.Token.Should().BeEmpty();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
    }

    [Test] public void CancellingACastWhoseGestureWasReplacedLeavesTheNewAnimationAndItsActions()
    {
        var runtime = new Runtime(); var releases = 0;
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        var gesture = playback.Begin(1, new AnimationClip("sw_cast", 2), 2);
        var preview = playback.Begin(1, new AnimationClip("sw_preview", 2), 2);
        runtime.Actions.Enqueue(() => { });

        playback.StopIfCurrent(1, gesture, cancelQueuedAnimation: true).Should().BeFalse();
        playback.StopIfCurrent(1, null, cancelQueuedAnimation: true).Should().BeFalse("a cast that never started a clip owns nothing");
        playback.IsCurrent(1, preview).Should().BeTrue();
        runtime.ClearedActions.Should().Be(0);
        releases.Should().Be(0);

        playback.StopIfCurrent(1, preview, cancelQueuedAnimation: true).Should().BeTrue();
        runtime.ClearedActions.Should().Be(1);
        releases.Should().Be(1);
    }

    [Test] public void TheThrowTakesTheWindupsPlaceAheadOfEverythingQueuedDuringTheCast()
    {
        var runtime = new Runtime(); var releases = 0; var order = new List<string>();
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        playback.TrackWindup(1, playback.Begin(1, new AnimationClip("sw_windup", 2), 20));
        runtime.LeadingAnimation = true;
        runtime.Actions.Enqueue(() => order.Add("attack"));
        runtime.Actions.Enqueue(() => order.Add("move"));

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => order.Add("throw")));

        runtime.LeadingAnimation.Should().BeFalse("the paced windup would hold the queue far past the cast");
        runtime.RunActions();
        order.Should().Equal("throw", "attack", "move");
        runtime.ClearedActions.Should().Be(0);
        runtime.Token.Should().BeEmpty();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        releases.Should().Be(0, "no ready pose may come between the windup and the throw");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AWindupThatNothingFollowsEndsWithoutTouchingTheQueue(bool replaced)
    {
        var runtime = new Runtime { LeadingAnimation = true }; var releases = 0; var order = new List<string>();
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        playback.GetWindup(1).Should().BeNull();
        var windup = playback.Begin(1, new AnimationClip("sw_windup", 2), 20);
        playback.TrackWindup(1, windup);
        var other = replaced ? playback.Begin(1, new AnimationClip("sw_other", 2), 5) : null;
        runtime.Actions.Enqueue(() => order.Add("move"));

        playback.StopKeepingQueue(1, playback.GetWindup(1)).Should().Be(!replaced);

        runtime.LeadingAnimation.Should().Be(replaced, "only the windup itself may be ended");
        playback.IsCurrent(1, windup).Should().BeFalse();
        if (replaced) playback.IsCurrent(1, other).Should().BeTrue();
        releases.Should().Be(0, "a ready pose would erase the queued action");
        runtime.RunActions();
        order.Should().Equal("move");
        runtime.ClearedActions.Should().Be(0);
    }

    [Test] public void TheThrowLeavesAnAnimationThatReplacedTheWindup()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        playback.TrackWindup(1, playback.Begin(1, new AnimationClip("sw_windup", 2), 20));
        var other = playback.Begin(1, new AnimationClip("sw_other", 2), 5);
        runtime.LeadingAnimation = true;
        var queued = false;

        playback.ReplaceWindup(1, () => queued = true);

        queued.Should().BeTrue();
        runtime.LeadingAnimation.Should().BeTrue();
        playback.IsCurrent(1, other).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().Be("sw_other");
    }

    [Test] public void TheThrowWaitsBehindAnActionThatAlreadyEndedTheWindup()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime); var order = new List<string>();
        playback.TrackWindup(1, playback.Begin(1, new AnimationClip("sw_windup", 2), 20));
        runtime.Actions.Enqueue(() => order.Add("running attack"));

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => order.Add("throw")));

        runtime.RunActions();
        order.Should().Equal("running attack", "throw");
        runtime.Token.Should().BeEmpty();
    }

    [TestCase(AnimationWeaponHold.Shoulder, NamedAnimationPlayback.ShoulderHoldSource, NamedAnimationPlayback.RifleHoldSource)]
    [TestCase(AnimationWeaponHold.Rifle, NamedAnimationPlayback.RifleHoldSource, NamedAnimationPlayback.ShoulderHoldSource)]
    public void AThrowThatMissesDropsTheCarryingHoldFirstAndKeepsItOff(AnimationWeaponHold hold, string held, string other)
    {
        var runtime = new Runtime(); var releases = 0;
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        playback.TrackWindup(1, playback.Begin(1, new AnimationClip("castpointlp", 1), 2, liftShoulderHoldInPlace: true));
        runtime.LeadingAnimation = true;
        runtime.Actions.Enqueue(() => runtime.Played.Add("move"));

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => runtime.Played.Add("throw")), hold, 2.3f);

        runtime.RunActions();
        runtime.Played.Should().Equal("hold removal", "throw", "move");
        runtime.Replacements[held].Should().Be(NamedAnimationPlayback.NoHoldName, "the client puts the hold back every two seconds");
        runtime.Replacements[other].Should().Be(held, "the other layer's removal must reach the hold already on the arm");
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().Be(NamedAnimationPlayback.NoHoldName, "no sidestep may show");
        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().BeEmpty("the windup is over");

        runtime.Delays[^1].Should().Be(2.3f);
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
        releases.Should().Be(0, "an idle pose would erase what is queued");
    }

    [TestCase(AnimationWeaponHold.None)] [TestCase(AnimationWeaponHold.Torch)]
    public void AThrowWithoutACarryingHoldStartsAtOnce(AnimationWeaponHold hold)
    {
        var runtime = new Runtime { LeadingAnimation = true }; var playback = new NamedAnimationPlayback(runtime);
        playback.TrackWindup(1, playback.Begin(1, new AnimationClip("sw_windup", 2), 20));

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => runtime.Played.Add("throw")), hold, 2.3f);

        runtime.RunActions();
        runtime.Played.Should().Equal("throw");
        runtime.Token.Should().BeEmpty();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AThrowWithoutAWindupLiftsTheHoldOnlyWhenItPlaysNext(bool waits)
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        if (waits) runtime.Actions.Enqueue(() => runtime.Played.Add("move"));

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => runtime.Played.Add("throw")), AnimationWeaponHold.Shoulder, 2.3f);

        runtime.RunActions();
        runtime.Played.Should().Equal(waits ? "move" : "hold removal", "throw");
        string.IsNullOrEmpty(runtime.Token).Should().Be(waits, "a long move would outlast the mappings and show the sidestep");
    }

    [Test] public void LiftingTheHoldLeavesAPlayingClipAndItsMappings()
    {
        var runtime = new Runtime { LeadingAnimation = true }; var playback = new NamedAnimationPlayback(runtime);
        var other = playback.Begin(1, new AnimationClip("sw_other", 2), 5, weaponHold: AnimationWeaponHold.Shoulder);

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => runtime.Played.Add("throw")), AnimationWeaponHold.Shoulder, 2.3f);

        runtime.RunActions();
        runtime.Played.Should().Equal("throw");
        playback.IsCurrent(1, other).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().Be("sw_other");
    }

    [Test] public void ALiftedHoldNeverOutlivesTheWeaponOrClearsANewerClip()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        void Lift()
        {
            var scheduled = runtime.Callbacks.Count;
            playback.ReplaceWindup(1, () => { }, AnimationWeaponHold.Shoulder, 2.3f);
            runtime.RunActions();
            runtime.Callbacks.Should().HaveCount(scheduled + 1, "the hold is lifted anew");
            Entries(playback).Should().Contain(runtime.Token);
        }

        Lift();
        playback.InvalidateEquipmentPlayback(1).Should().BeFalse("the throw itself must not be replaced by an idle pose");
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");

        Lift();
        var expiry = runtime.Callbacks[^1];
        var next = playback.Begin(1, new AnimationClip("sw_next", 2), 2, weaponHold: AnimationWeaponHold.Shoulder);
        expiry();
        playback.IsCurrent(1, next).Should().BeTrue();
        runtime.Replacements[NamedAnimationPlayback.HoldCarrierSource].Should().Be("sw_next");
        playback.InvalidateEquipmentPlayback(1).Should().BeTrue("the newer clip still ends with its weapon");

        Lift();
        runtime.Valid = false;
        runtime.Callbacks[^1]();
        Entries(playback).Should().BeEmpty("a caster who left mid-throw is forgotten");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void StoppingACastGestureKeepsWhatIsQueuedBehindIt(bool hasQueuedAction)
    {
        var runtime = new Runtime { LeadingAnimation = true }; var releases = 0; var continued = false;
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        var gesture = playback.Begin(1, new AnimationClip("sw_cast", 2), 20);
        if (hasQueuedAction) runtime.Actions.Enqueue(() => continued = true);

        playback.StopKeepingQueue(1, null).Should().BeFalse();
        playback.StopKeepingQueue(1, "another playback").Should().BeFalse();
        runtime.LeadingAnimation.Should().BeTrue();
        playback.StopKeepingQueue(1, gesture).Should().BeTrue();

        runtime.LeadingAnimation.Should().BeFalse();
        runtime.RunActions();
        continued.Should().Be(hasQueuedAction);
        runtime.ClearedActions.Should().Be(0);
        playback.IsCurrent(1, gesture).Should().BeFalse();
        releases.Should().Be(hasQueuedAction ? 0 : 1, "a ready pose would erase the queued action");
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void AWeaponChangeMidCastErasesNothingQueuedBehindTheClip(bool tracked, bool hasQueuedAction)
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        var cast = StartHeldCast(runtime, playback, tracked);
        if (hasQueuedAction) runtime.Actions.Enqueue(() => { });
        var keepsQueue = tracked && hasQueuedAction;

        playback.InvalidateEquipmentPlayback(1).Should().Be(!keepsQueue, "true makes the caller play an idle, which erases the queue");

        runtime.Replacements.Values.Should().OnlyContain(value => value == "", "the hold mappings fit the old weapon only");
        runtime.Actions.Should().HaveCount(hasQueuedAction ? 1 : 0);
        runtime.ReadyPose.Should().Be(keepsQueue);
        runtime.LeadingAnimation.Should().BeTrue("the clip's place holds the queued action back until the cast is over");
        playback.IsCurrent(1, cast).Should().Be(keepsQueue, "the cast must still be able to end what holds the queue");
        playback.InvalidateEquipmentPlayback(1).Should().BeFalse("equipping the next weapon finds nothing left to end");
    }

    [TestCase("another animation", true)]
    [TestCase("another animation", false)]
    [TestCase("the same animation for another time", true)]
    [TestCase("another action", true)]
    public void AWeaponChangeMidCastLeavesWhatTookTheClipsPlace(string leading, bool hasQueuedAction)
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        var cast = StartHeldCast(runtime, playback, tracked: true);
        if (leading == "another action") runtime.LeadingAnimation = false;
        else runtime.Leading = leading == "another animation" ? new QueuedAnimation(12, 1, 2) : runtime.Leading with { Duration = 9 };
        if (hasQueuedAction) runtime.Actions.Enqueue(() => { });
        playback.IsCurrent(1, cast).Should().BeTrue("a script that plays an animation itself does not take the token");

        playback.InvalidateEquipmentPlayback(1).Should().BeFalse("an idle would erase the other animation");

        runtime.ReadyPose.Should().BeFalse();
        runtime.LeadingAnimation.Should().Be(leading != "another action");
        runtime.Actions.Should().HaveCount(hasQueuedAction ? 1 : 0);
        runtime.Replacements.Values.Should().OnlyContain(value => value == "", "the hold mappings fit the old weapon only");
        playback.IsCurrent(1, cast).Should().BeFalse();
        Entries(playback).Should().BeEmpty();
    }

    [Test] public void OnlyAPlayingCastClipIgnoresChangesOutsideTheHands()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        playback.IsWindupPlaying(1).Should().BeFalse();
        var cast = StartHeldCast(runtime, playback, tracked: true);
        playback.IsWindupPlaying(1).Should().BeTrue();
        playback.Begin(1, new AnimationClip("sw_other", 2), 5);
        playback.IsWindupPlaying(1).Should().BeFalse("a newer clip that is no cast's follows its own rules");
        playback.IsCurrent(1, cast).Should().BeFalse();
    }

    private static string StartHeldCast(Runtime runtime, NamedAnimationPlayback playback, bool tracked)
    {
        var cast = playback.Begin(1, new AnimationClip("sw_cast", 2), 3, completeAtDuration: true, AnimationWeaponHold.Shoulder,
            playback.ReserveEquipmentPlayback(1), liftTorchHoldInPlace: true);
        playback.TrackWindup(1, tracked ? cast : null);
        runtime.LeadingAnimation = true;
        playback.TrackCarrier(1, cast);
        return cast;
    }

    [Test] public void AThrowStillGoesFirstAfterAWeaponChangeWithSomethingQueued()
    {
        var runtime = new Runtime { LeadingAnimation = true }; var playback = new NamedAnimationPlayback(runtime); var order = new List<string>();
        playback.TrackWindup(1, playback.Begin(1, new AnimationClip("sw_windup", 2), 20, equipmentRequest: playback.ReserveEquipmentPlayback(1)));
        playback.TrackCarrier(1, runtime.Token);
        runtime.Actions.Enqueue(() => order.Add("move"));
        playback.InvalidateEquipmentPlayback(1).Should().BeFalse();

        playback.ReplaceWindup(1, () => runtime.Actions.Enqueue(() => order.Add("throw")));

        runtime.RunActions();
        order.Should().Equal("throw", "move");
        runtime.Token.Should().BeEmpty();
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void ACastClipThatRunsOutDoesNotEraseWhatIsQueuedBehindIt(bool tracked, bool hasQueuedAction)
    {
        var runtime = new Runtime { LeadingAnimation = true }; var releases = 0;
        var playback = new NamedAnimationPlayback(runtime, (_, _) => releases++);
        var token = playback.Begin(1, new AnimationClip("sw_cast", 2), 3, completeAtDuration: true);
        playback.TrackWindup(1, tracked ? token : null);
        if (hasQueuedAction) runtime.Actions.Enqueue(() => { });

        runtime.Callbacks[runtime.Delays.IndexOf(3)]();

        playback.IsCurrent(1, token).Should().BeFalse();
        releases.Should().Be(tracked && hasQueuedAction ? 0 : 1);
    }

    [TestCase("stopped", true)]
    [TestCase("ran out", true)]
    [TestCase("replaced by the throw", true)]
    [TestCase("creature gone", true)]
    [TestCase("ran out", false)]
    [TestCase("creature gone", false)]
    public void AFinishedCastClipIsForgottenButNotTheNextOne(string ending, bool authored)
    {
        var runtime = new Runtime { LeadingAnimation = true }; var playback = new NamedAnimationPlayback(runtime);
        NamedAnimationPlayback.EquipmentRequest request = null;
        string Start()
        {
            // An authored cast clip owns an entry of every kind: a request, a lifted weapon hold, a lifted torch and the windup.
            request = authored ? playback.ReserveEquipmentPlayback(1) : null;
            var token = authored
                ? playback.Begin(1, new AnimationClip("sw_cast", 2), 3, completeAtDuration: true, AnimationWeaponHold.Shoulder, request,
                    liftTorchHoldInPlace: true)
                : playback.BeginNative(1, 2f);
            playback.TrackWindup(1, token);
            return token;
        }
        string[] Remembered() => Entries(playback);
        var kinds = authored ? 5 : 1;

        var first = Start();
        Remembered().Should().HaveCount(kinds);
        if (ending == "stopped") playback.StopKeepingQueue(1, first);
        if (ending == "replaced by the throw") playback.ReplaceWindup(1, () => { });
        if (ending == "creature gone") runtime.Valid = false;
        // The backup timeout, a second after the clip, is registered first. Hold it back so it cannot hide a missing cleanup.
        const float BackupSeconds = 4f;
        for (var index = 0; index < runtime.Callbacks.Count; index++)
            if (runtime.Delays[index] != BackupSeconds) runtime.Callbacks[index]();
        if (authored && ending == "creature gone")
        {
            Remembered().Should().HaveCount(kinds, "the normal end does nothing for a creature that is gone");
            runtime.Callbacks[runtime.Delays.IndexOf(BackupSeconds)]();
        }
        Remembered().Should().BeEmpty();

        runtime.Valid = true; runtime.Token = ""; runtime.Callbacks.Clear();
        Start();
        var late = runtime.Callbacks.ToArray();
        var next = Start();
        foreach (var callback in late) callback();
        Remembered().Should().HaveCount(kinds).And.OnlyContain(token => token == next, "late callbacks of an older cast must not forget it");
        if (authored) playback.CanStartEquipmentPlayback(1, request).Should().BeTrue();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AClipEndedByTheBackupTimeoutKeepsItsEntriesUntilItsExitIsOver(bool leavesDuringTheExit)
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        void EndByBackup()
        {
            runtime.Callbacks.Clear();
            playback.Begin(1, new AnimationClip("sw_cast", 2), 3, weaponHold: AnimationWeaponHold.Shoulder,
                equipmentRequest: playback.ReserveEquipmentPlayback(1), liftTorchHoldInPlace: true);
            runtime.Callbacks.Single()();
        }

        EndByBackup();
        playback.InvalidateEquipmentPlayback(1).Should().BeTrue("a weapon change still ends the exit at once");
        EndByBackup();
        if (leavesDuringTheExit) runtime.Valid = false;
        runtime.Callbacks[^1]();

        Entries(playback).Should().BeEmpty();
        if (!leavesDuringTheExit)
            runtime.Replacements.Values.Should().OnlyContain(value => value == "", "the torch hold comes back too");
    }

    /// <summary>The playback token of every entry, of any kind, that is remembered for any creature.</summary>
    private static string[] Entries(NamedAnimationPlayback playback)
    {
        object Field(string name) => typeof(NamedAnimationPlayback)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(playback)!;
        var tokens = new[] { "_restrictedPlaybackTokens", "_heldPlaybackTokens", "_torchPlaybackTokens", "_windupTokens", "_holdLiftTokens" }
            .SelectMany(name => ((Dictionary<uint, string>)Field(name)).Values);
        var requests = ((Dictionary<uint, NamedAnimationPlayback.EquipmentRequest>)Field("_equipmentRequests")).Values
            .Select(request => (string)request.GetType().GetField("PlaybackToken", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(request));
        var carriers = ((Dictionary<uint, (string Token, QueuedAnimation Entry)>)Field("_carriers")).Values.Select(carrier => carrier.Token);
        return tokens.Concat(requests).Concat(carriers).ToArray();
    }

    [Test] public void ANativeGestureIsOwnedOnlyForItsRequestedTime()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        var token = playback.BeginNative(1, 1.5f);
        runtime.Delays.Should().Equal(1.5f);
        playback.IsCurrent(1, token).Should().BeTrue();
        runtime.Callbacks.Single()();
        playback.IsCurrent(1, token).Should().BeFalse();
    }

    [Test] public void PreviewStopDoesNotCancelANewerAbilityAndReleasesOnlyOnce()
    {
        var runtime = new Runtime(); var released = new List<uint>();
        var playback = new NamedAnimationPlayback(runtime, (creature, _) => released.Add(creature));
        var preview = playback.Begin(1, new AnimationClip("sw_preview", 2), 2);
        playback.IsCurrent(1, preview).Should().BeTrue();
        var ability = playback.Begin(1, new AnimationClip("sw_ability", 3), 3);
        playback.IsCurrent(1, preview).Should().BeFalse("a deferred preview callback must skip a superseded animation");
        playback.StopIfCurrent(1, preview).Should().BeFalse();
        runtime.Token.Should().Be(ability);
        released.Should().BeEmpty();
        playback.StopIfCurrent(1, ability).Should().BeTrue();
        playback.StopIfCurrent(1, ability).Should().BeFalse();
        playback.IsCurrent(1, ability).Should().BeFalse("closing before the deferred play must prevent it from starting");
        released.Should().Equal(1u);
    }
    [Test] public void CompletionAndInterruptionReleaseThePoseOnlyForTheOwnedPlayback()
    {
        var runtime = new Runtime(); var released = new List<uint>();
        var playback = new NamedAnimationPlayback(runtime, (creature, _) => released.Add(creature));
        var first = playback.Begin(1, new AnimationClip("sw_wave", 2), 2);
        var second = playback.Begin(1, new AnimationClip("sw_point", 3), 3);
        playback.Complete(1, first); runtime.Callbacks[0]();
        released.Should().BeEmpty("an old timeout must not reset a newer animation's pose");
        playback.Stop(1);
        released.Should().Equal(1u);
        runtime.Callbacks[1](); playback.Complete(1, second);
        released.Should().HaveCount(1, "cleanup must not repeatedly restart idle");
        var third = playback.Begin(1, new AnimationClip("sw_wave", 2), 2);
        playback.Complete(1, third);
        released.Should().Equal(1u, 1u);
    }
    [Test] public void PlaybackUsesTheEngineCustomOneCarrierIncludingItsEntryAndExit()
    {
        ((int)Animation.PointForward).Should().Be(global::NWN.Core.NWScript.ANIMATION_LOOPING_CUSTOM1);
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        var token = playback.Begin(1, new AnimationClip("sw_wave", 2), 2);
        runtime.Replacements["custom1start"].Should().Be("sw_wave_in");
        runtime.Replacements["custom1lp"].Should().Be("sw_wave");
        runtime.Replacements["custom1end"].Should().Be("sw_wave_out");
        playback.Complete(1, token);
        runtime.Replacements["custom1end"].Should().Be("sw_wave_out", "the authored exit must remain mapped while leaving the emote");
        runtime.Delays[^1].Should().Be(NamedAnimationPlayback.ExitGraceSeconds);
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
    }
    [Test] public void AnOlderCompletionOrTimeoutCannotClearANewerPlayback()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        var first = playback.Begin(1, new AnimationClip("sw_wave", 2), 2);
        var second = playback.Begin(1, new AnimationClip("sw_point", 3), 3);
        playback.Complete(1, first); runtime.Callbacks[0]();
        runtime.Replacements["custom1lp"].Should().Be("sw_point");
        runtime.Token.Should().Be(second);
        runtime.Callbacks[1](); runtime.Callbacks[^1](); runtime.Token.Should().BeEmpty();
    }
    [TestCase(AnimationWeaponHold.None)] [TestCase(AnimationWeaponHold.Rifle)] [TestCase(AnimationWeaponHold.Shoulder)]
    public void AnInterruptedQueueStillRestoresAllMappingsViaTimeout(AnimationWeaponHold hold)
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_wave", 2), 2, weaponHold: hold);
        runtime.Callbacks[0]();
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
    }
    [Test] public void ImmediatePlaybackRestoresAtTheRequestedDurationWithoutClearingANewerClip()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_wave", 2), .5f, completeAtDuration: true);
        runtime.Delays.Should().Equal(1.5f, .5f);
        runtime.Callbacks[1]();
        runtime.Callbacks[^1]();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
        playback.Begin(1, new AnimationClip("sw_point", 3), 3, completeAtDuration: true);
        runtime.Callbacks[0](); runtime.Callbacks[1]();
        runtime.Replacements["custom1lp"].Should().Be("sw_point");
    }
    [Test] public void CleanupIgnoresADestroyedOrReusedObject()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        playback.Begin(1, new AnimationClip("sw_wave", 2), 2);
        runtime.Token = "new object token";
        runtime.Callbacks[0](); runtime.Token.Should().Be("new object token");
        runtime.Valid = false; playback.Stop(1); runtime.Token.Should().Be("new object token");
    }
    [Test] public void DeferredExitKeepsAuthoredPhasesAndCannotResetANewerAnimation()
    {
        var runtime = new Runtime(); var queued = new List<Action>(); var exits = new List<string>();
        var playback = new NamedAnimationPlayback(runtime, (_, stillOwnsExit) => queued.Add(() =>
        {
            if (stillOwnsExit()) exits.Add(runtime.Replacements[NamedAnimationPlayback.EndSource]);
        }));
        var first = playback.Begin(1, new AnimationClip("sw_first", 1), 1);
        playback.Complete(1, first);
        var oldRestore = runtime.Callbacks[^1];
        playback.IsCurrent(1, first).Should().BeFalse();
        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().Be("sw_first");
        var second = playback.Begin(1, new AnimationClip("sw_second", 1), 1);
        queued[0](); oldRestore();
        exits.Should().BeEmpty("an old deferred idle command must not interrupt the new clip");
        runtime.Replacements[NamedAnimationPlayback.EndSource].Should().Be("sw_second_out");
        playback.StopIfCurrent(1, second).Should().BeTrue();
        playback.StopIfCurrent(1, second).Should().BeFalse("ending playback must release only once");
        queued[1]();
        exits.Should().Equal(new[] { "sw_second_out" }, "leaving the emote must use the authored exit, not the pointing gesture");
        runtime.Callbacks[^1]();
        queued[1]();
        exits.Should().HaveCount(1);
        runtime.Token.Should().BeEmpty();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
    }
    [TestCase(false, AnimationWeaponHold.None)] [TestCase(true, AnimationWeaponHold.None)]
    [TestCase(false, AnimationWeaponHold.Rifle)] [TestCase(true, AnimationWeaponHold.Rifle)]
    [TestCase(false, AnimationWeaponHold.Shoulder)] [TestCase(true, AnimationWeaponHold.Shoulder)]
    public void NativeHandoffInvalidatesPreviewTimersAndDeferredRecoveryWithoutClearingActions(bool alreadyEnding, AnimationWeaponHold hold)
    {
        var runtime = new Runtime();
        var exits = new List<Func<bool>>();
        var playback = new NamedAnimationPlayback(runtime, (_, ownsExit) => exits.Add(ownsExit));
        var token = playback.Begin(1, new AnimationClip("sw_preview", 2), 2, completeAtDuration: true, weaponHold: hold);
        if (alreadyEnding) playback.Complete(1, token);
        var exitsBeforeHandoff = exits.Count;
        runtime.Actions.Enqueue(() => { });
        playback.ReleaseForNativePlayback(1);
        foreach (var callback in runtime.Callbacks.ToArray()) callback();
        runtime.Token.Should().BeEmpty();
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        exits.Should().HaveCount(exitsBeforeHandoff, "native handoff must not issue a recovery which interrupts the new native gesture");
        exits.Should().OnlyContain(ownsExit => !ownsExit());
        runtime.ClearedActions.Should().Be(0);
        runtime.Actions.Should().HaveCount(1);
    }

    [TestCase(false, AnimationWeaponHold.None)] [TestCase(true, AnimationWeaponHold.None)]
    [TestCase(false, AnimationWeaponHold.Rifle)] [TestCase(true, AnimationWeaponHold.Rifle)]
    [TestCase(false, AnimationWeaponHold.Shoulder)] [TestCase(true, AnimationWeaponHold.Shoulder)]
    public void DeathClearsActiveOrEndingMappingsWithoutARecoveryAfterRevival(bool alreadyEnding, AnimationWeaponHold hold)
    {
        var runtime = new Runtime(); var exits = new List<Func<bool>>();
        var playback = new NamedAnimationPlayback(runtime, (_, ownsExit) => exits.Add(ownsExit));
        var token = playback.Begin(1, new AnimationClip("sw_wave", 2), 2, weaponHold: hold);
        if (alreadyEnding) playback.Complete(1, token);
        playback.ClearOnDeath(1);
        runtime.Replacements.Values.Should().OnlyContain(value => value == "");
        runtime.Token.Should().BeEmpty();
        exits.Should().OnlyContain(ownsExit => !ownsExit());
        playback.Begin(1, new AnimationClip("sw_revived", 1), 1);
        runtime.Callbacks[0]();
        if (alreadyEnding) runtime.Callbacks[1]();
        runtime.Replacements[NamedAnimationPlayback.LoopSource].Should().Be("sw_revived");
    }
    [TestCase(AnimationWeaponHold.None)] [TestCase(AnimationWeaponHold.Rifle)] [TestCase(AnimationWeaponHold.Shoulder)]
    public void SchedulingFailureRestoresMappingsImmediately(AnimationWeaponHold hold)
    {
        var runtime = new Runtime { FailSchedule = true }; var playback = new NamedAnimationPlayback(runtime);
        Action act = () => playback.Begin(1, new AnimationClip("sw_wave", 2), 2, weaponHold: hold);
        act.Should().Throw<InvalidOperationException>();
        runtime.Replacements.Values.Should().OnlyContain(value => value == ""); runtime.Token.Should().BeEmpty();
    }
    [Test] public void InvalidDurationDoesNotChangeCreatureState()
    {
        var runtime = new Runtime(); var playback = new NamedAnimationPlayback(runtime);
        Action act = () => playback.Begin(1, new AnimationClip("sw_wave", 2), float.NaN);
        act.Should().Throw<ArgumentOutOfRangeException>(); runtime.Token.Should().BeEmpty(); runtime.Replacements.Should().BeEmpty();
    }
    [TestCase(12, true)] [TestCase(13, false)]
    public void ClipNamesLeaveRoomForAllNativeReplacementPhases(int length, bool valid)
    {
        var name = new string('a', length);
        if (valid) new AnimationClip(name, 1).EndName.Length.Should().BeLessThanOrEqualTo(16);
        else { Action create = () => new AnimationClip(name, 1); create.Should().Throw<ArgumentException>(); }
    }
    private sealed class Runtime : INamedAnimationRuntime
    {
        public string Token = "";
        public bool Valid = true, FailSchedule;
        public ActionType Action = ActionType.Invalid;
        public int ClearedActions;
        public Queue<Action> Actions { get; } = new();
        public Dictionary<string, string> Replacements { get; } = new();
        public List<Action> Callbacks { get; } = new();
        public List<float> Delays { get; } = new();
        public bool IsValid(uint creature) => Valid;
        public string GetToken(uint creature) => Token;
        public void SetToken(uint creature, string token) => Token = token;
        public void Replace(uint creature, string source, string replacement) => Replacements[source] = replacement;
        public ActionType CurrentAction(uint creature) => Action;
        /// <summary>The engine holds a played animation at the head of the queue, ahead of <see cref="Actions"/>.</summary>
        public bool LeadingAnimation;
        public void ClearActions(uint creature) { ClearedActions++; LeadingAnimation = false; Actions.Clear(); }
        public bool EndLeadingAnimation(uint creature) { var led = LeadingAnimation; LeadingAnimation = false; return led; }
        public void MoveQueuedAnimationToFront(uint creature)
        {
            for (var index = Actions.Count - 1; index > 0; index--) Actions.Enqueue(Actions.Dequeue());
        }
        public bool ReadyPose;
        public QueuedAnimation Leading = new(97, 1, 2);
        public void ShowReadyPose(uint creature) => ReadyPose = true;
        public QueuedAnimation? ReadLeadingAnimation(uint creature) => LeadingAnimation ? Leading : null;
        public void QueueHoldRemoval(uint creature) => Actions.Enqueue(() => Played.Add("hold removal"));
        public List<string> Played { get; } = new();
        public bool HasActions(uint creature) => LeadingAnimation || Actions.Count > 0;
        public bool HasOtherActions(uint creature) => Actions.Count > 0;
        public void RunActions() { while (Actions.TryDequeue(out var action)) action(); }
        public void Schedule(float seconds, Action callback)
        {
            if (FailSchedule) throw new InvalidOperationException("Schedule failed");
            Delays.Add(seconds);
            Callbacks.Add(callback);
        }
    }
}
