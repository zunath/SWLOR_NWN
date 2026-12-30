using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service;

/// <summary>Owns temporary replacements; callbacks from superseded playbacks cannot clear a newer one.</summary>
public sealed class NamedAnimationPlayback
{
    public const string StartSource = "custom1start";
    public const string LoopSource = "custom1lp";
    public const string EndSource = "custom1end";
    public const string HoldCarrierSource = "dodges";
    public const string RifleHoldSource = "xbowr";
    public const string ShoulderHoldSource = "plpause1";
    public const string TorchHoldSource = "torchl";
    public const string NoHoldName = "sw_nohold";
    // Keep the authored exit mapped while the engine leaves the custom-emote state.
    // Generated exits take 0.2 seconds; the remaining time allows a deferred script tick.
    public const float ExitGraceSeconds = .5f;
    private const string EndingPrefix = "ending:";
    private readonly INamedAnimationRuntime _runtime;
    private readonly Action<uint, Func<bool>> _releasePose;
    private readonly Dictionary<uint, EquipmentRequest> _equipmentRequests = new();
    private readonly Dictionary<uint, string> _restrictedPlaybackTokens = new();
    // Hold mappings match the weapon equipped at start, so any equipment change releases them.
    private readonly Dictionary<uint, string> _heldPlaybackTokens = new();
    private readonly Dictionary<uint, string> _torchPlaybackTokens = new();
    private readonly Dictionary<uint, string> _windupTokens = new();
    // The queue entry each playback started. A script can play an animation of its own without taking the token.
    private readonly Dictionary<uint, (string Token, QueuedAnimation Entry)> _carriers = new();
    // Mappings that keep a carrying hold off a native animation, which they must never interrupt.
    private readonly Dictionary<uint, string> _holdLiftTokens = new();

    /// <summary>Ownership of a restricted request, including time spent waiting in the native queue.</summary>
    public sealed class EquipmentRequest
    {
        internal string PlaybackToken;
    }

    /// <summary>Reserves a restricted request so equipment changes can invalidate it before playback begins.</summary>
    public EquipmentRequest ReserveEquipmentPlayback(uint creature)
    {
        var request = new EquipmentRequest();
        _equipmentRequests[creature] = request;
        return request;
    }

    /// <summary>Checks pending ownership without relying on the creature's current native animation.</summary>
    public bool CanStartEquipmentPlayback(uint creature, EquipmentRequest request) => request == null ||
        _equipmentRequests.TryGetValue(creature, out var current) && ReferenceEquals(current, request);

    /// <summary>
    /// Invalidates pending requests and immediately releases an owned restricted or weapon-held pose
    /// without cancelling gameplay actions. True when the caller must play an idle to end the pose, which erases what the
    /// creature has queued. A cast's clip with something queued behind it therefore ends without one.
    /// </summary>
    public bool InvalidateEquipmentPlayback(uint creature)
    {
        _equipmentRequests.Remove(creature);
        _restrictedPlaybackTokens.Remove(creature, out var restrictedToken);
        _heldPlaybackTokens.Remove(creature, out var heldToken);
        _holdLiftTokens.Remove(creature, out var holdLiftToken);
        if (!_runtime.IsValid(creature)) return false;
        var token = _runtime.GetToken(creature);
        bool Owns(string active) => active != null && (token == active || token == EndingPrefix + active);
        if (Owns(holdLiftToken))
        {
            // The mappings fit the old weapon only, but the native animation they accompany plays on.
            ReleaseForNativePlayback(creature);
            return false;
        }
        if (!Owns(restrictedToken) && !Owns(heldToken)) return false;
        if (IsTrackedWindup(creature, token))
        {
            var leads = IsCarrierLeading(creature, token);
            if (leads && _runtime.HasOtherActions(creature))
            {
                // The clip keeps its place at the head of the queue, so the next action cannot break the cast by starting
                // early, and the cast still ends or replaces it through its token.
                _runtime.ShowReadyPose(creature);
                ClearMappings(creature);
                return false;
            }
            if (!leads && _runtime.HasActions(creature))
            {
                // Something else took the clip's place, and an idle would erase it.
                ReleaseForNativePlayback(creature);
                return false;
            }
        }
        ReleaseForNativePlayback(creature);
        return true;
    }

    /// <summary>Remembers the queue entry this playback has just started, to tell it from any other animation.</summary>
    public void TrackCarrier(uint creature, string token)
    {
        if (IsCurrent(creature, token) && _runtime.ReadLeadingAnimation(creature) is { } entry) _carriers[creature] = (token, entry);
    }

    private bool IsCarrierLeading(uint creature, string token) => IsCurrent(creature, token) &&
        _carriers.TryGetValue(creature, out var carrier) && carrier.Token == token &&
        _runtime.ReadLeadingAnimation(creature) == carrier.Entry;

    /// <summary>
    /// True while a cast's clip plays. It ends only when what the hands hold changes: a ring or a helmet does not change the grip.
    /// </summary>
    public bool IsWindupPlaying(uint creature) => IsCurrent(creature, GetWindup(creature));

    public NamedAnimationPlayback(INamedAnimationRuntime runtime, Action<uint, Func<bool>> releasePose = null)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _releasePose = releasePose;
    }

    /// <param name="liftShoulderHoldInPlace">
    /// With no weaponHold, keeps the looping carrier but maps the two-handed and polearm hold to no animation, for a long
    /// loop that poses the arm itself.
    /// </param>
    public string Begin(uint creature, AnimationClip clip, float duration, bool completeAtDuration = false,
        AnimationWeaponHold weaponHold = AnimationWeaponHold.None, EquipmentRequest equipmentRequest = null,
        bool liftShoulderHoldInPlace = false, bool liftTorchHoldInPlace = false)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (!CanStartEquipmentPlayback(creature, equipmentRequest)) return null;
        if (equipmentRequest == null)
        {
            _equipmentRequests.Remove(creature);
            _restrictedPlaybackTokens.Remove(creature);
        }
        var liftInPlace = liftShoulderHoldInPlace && weaponHold == AnimationWeaponHold.None;
        var token = BeginMapped(creature, clip.StartName, clip.Name, clip.EndName, duration, completeAtDuration, weaponHold,
            liftInPlace, liftTorchHoldInPlace);
        if (equipmentRequest != null)
        {
            equipmentRequest.PlaybackToken = token;
            _restrictedPlaybackTokens[creature] = token;
        }
        if (weaponHold != AnimationWeaponHold.None || liftInPlace || liftTorchHoldInPlace) _heldPlaybackTokens[creature] = token;
        else _heldPlaybackTokens.Remove(creature);
        return token;
    }

    private string BeginMapped(uint creature, string start, string loop, string end, float duration, bool completeAtDuration,
        AnimationWeaponHold weaponHold, bool liftShoulderHoldInPlace, bool liftTorchHoldInPlace)
    {
        if (!float.IsFinite(duration) || duration <= 0 || duration > 600) throw new ArgumentOutOfRangeException(nameof(duration));
        if (!_runtime.IsValid(creature)) throw new ArgumentException("Animation target must be a valid creature.", nameof(creature));
        var token = Guid.NewGuid().ToString("N");
        _runtime.SetToken(creature, token);
        try
        {
            _runtime.Replace(creature, StartSource, start);
            _runtime.Replace(creature, LoopSource, loop);
            _runtime.Replace(creature, EndSource, end);
            // Install all mappings in this script callback before issuing playback.
            MapHolds(creature, weaponHold, loop, liftShoulderHoldInPlace);
            // Torch poses overlay the left arm even on an otherwise unarmed singer. DodgeSide's
            // xbowr removal is redirected to the existing torch layer for the opening, then only
            // the looping no-op mapping is retained. Other callers never touch torch mappings.
            if (weaponHold == AnimationWeaponHold.Torch || liftTorchHoldInPlace)
            {
                _torchPlaybackTokens[creature] = token;
                _runtime.Replace(creature, TorchHoldSource, NoHoldName);
            }
            else if (_torchPlaybackTokens.Remove(creature))
                _runtime.Replace(creature, TorchHoldSource, "");
            // Native queue cleanup normally runs first. A module-owned timeout also restores the
            // map when combat, movement, death, or another script clears the queued cleanup action.
            _runtime.Schedule(duration + 1f, () =>
            {
                Complete(creature, token);
                // A creature that is still here owns its entries until the exit that just started is over.
                if (!OwnsExit(creature, EndingPrefix + token)) ForgetPlayback(creature, token);
            });
            if (completeAtDuration)
                _runtime.Schedule(duration, () => Complete(creature, token, releasePose:
                    !(IsTrackedWindup(creature, token) && _runtime.HasOtherActions(creature))));
            return token;
        }
        catch
        {
            Complete(creature, token);
            throw;
        }
    }

    // DodgeSide clears xbowr and plpause1 before playing dodges. Replacement
    // lookup is a single pass: the other layer's alias removes the existing physical
    // hold while the held layer's own mapping suppresses subsequent hold refreshes.
    private void MapHolds(uint creature, AnimationWeaponHold weaponHold, string carrierClip, bool liftShoulderHoldInPlace)
    {
        _runtime.Replace(creature, HoldCarrierSource, weaponHold != AnimationWeaponHold.None ? carrierClip : "");
        _runtime.Replace(creature, RifleHoldSource, weaponHold switch
        {
            AnimationWeaponHold.Rifle => NoHoldName,
            AnimationWeaponHold.Shoulder => ShoulderHoldSource,
            AnimationWeaponHold.Torch => TorchHoldSource,
            _ => ""
        });
        _runtime.Replace(creature, ShoulderHoldSource, weaponHold switch
        {
            AnimationWeaponHold.Rifle => RifleHoldSource,
            AnimationWeaponHold.Shoulder => NoHoldName,
            _ => liftShoulderHoldInPlace ? NoHoldName : ""
        });
    }

    /// <summary>
    /// Maps the weapon's carrying hold away for a native animation, until the time is up, the weapon changes or another
    /// playback begins. False when there is no hold to lift, or when a playing clip needs its own mappings.
    /// </summary>
    private bool BeginHoldLift(uint creature, AnimationWeaponHold weaponHold, float seconds)
    {
        if (weaponHold is not (AnimationWeaponHold.Rifle or AnimationWeaponHold.Shoulder) || !_runtime.IsValid(creature) ||
            IsCurrent(creature, _runtime.GetToken(creature)))
            return false;
        ReleaseForNativePlayback(creature);
        var token = Guid.NewGuid().ToString("N");
        _runtime.SetToken(creature, token);
        _holdLiftTokens[creature] = token;
        try
        {
            MapHolds(creature, weaponHold, NoHoldName, liftShoulderHoldInPlace: false);
            _runtime.Schedule(seconds, () =>
            {
                if (IsCurrent(creature, token)) ReleaseForNativePlayback(creature);
                ForgetPlayback(creature, token);
            });
            return true;
        }
        catch
        {
            if (IsCurrent(creature, token)) ReleaseForNativePlayback(creature);
            throw;
        }
    }

    /// <summary>Reserves one-shot native preview ownership without installing authored mappings.</summary>
    /// <param name="ownershipSeconds">How long the caller can still stop the animation through its token.</param>
    public string BeginNative(uint creature, float ownershipSeconds = 10f)
    {
        _equipmentRequests.Remove(creature);
        _restrictedPlaybackTokens.Remove(creature);
        _heldPlaybackTokens.Remove(creature);
        if (!_runtime.IsValid(creature)) throw new ArgumentException("Animation target must be a valid creature.", nameof(creature));
        ReleaseForNativePlayback(creature);
        var token = Guid.NewGuid().ToString("N");
        _runtime.SetToken(creature, token);
        try
        {
            // Native one-shots finish at their model-specific length. Expire stale
            // preview ownership silently instead of interrupting their natural exit.
            _runtime.Schedule(ownershipSeconds, () =>
            {
                if (IsCurrent(creature, token)) ReleaseForNativePlayback(creature);
                ForgetPlayback(creature, token);
            });
            return token;
        }
        catch
        {
            if (IsCurrent(creature, token)) ReleaseForNativePlayback(creature);
            throw;
        }
    }

    public void Complete(uint creature, string token) => Complete(creature, token, releasePose: true);

    // Releasing the pose plays an idle animation, which erases everything the creature has queued.
    private void Complete(uint creature, string token, bool releasePose)
    {
        if (!IsCurrent(creature, token)) return;
        var endingToken = EndingPrefix + token;
        _runtime.SetToken(creature, endingToken);
        try
        {
            if (releasePose) _releasePose?.Invoke(creature, () => OwnsExit(creature, endingToken));
            _runtime.Schedule(ExitGraceSeconds, () => Restore(creature, endingToken));
        }
        catch
        {
            Restore(creature, endingToken);
            throw;
        }
    }

    private bool OwnsExit(uint creature, string endingToken) =>
        _runtime.IsValid(creature) && _runtime.GetToken(creature) == endingToken;

    private void Restore(uint creature, string endingToken)
    {
        if (!OwnsExit(creature, endingToken))
        {
            ForgetPlayback(creature, endingToken);
            return;
        }
        ClearMappings(creature);
        ForgetPlayback(creature, endingToken);
        _runtime.SetToken(creature, "");
    }

    private void ClearMappings(uint creature)
    {
        _runtime.Replace(creature, StartSource, "");
        _runtime.Replace(creature, LoopSource, "");
        _runtime.Replace(creature, EndSource, "");
        _runtime.Replace(creature, HoldCarrierSource, "");
        _runtime.Replace(creature, RifleHoldSource, "");
        _runtime.Replace(creature, ShoulderHoldSource, "");
        if (_torchPlaybackTokens.Remove(creature))
            _runtime.Replace(creature, TorchHoldSource, "");
    }

    public void Stop(uint creature, bool cancelQueuedAnimation = false)
    {
        if (!_runtime.IsValid(creature)) return;
        StopIfCurrent(creature, _runtime.GetToken(creature), cancelQueuedAnimation);
    }

    /// <summary>Death must clear ownership immediately, without playing a recovery on resurrection.</summary>
    public void ClearOnDeath(uint creature)
    {
        _equipmentRequests.Remove(creature);
        _restrictedPlaybackTokens.Remove(creature);
        _heldPlaybackTokens.Remove(creature);
        _windupTokens.Remove(creature);
        ReleaseForNativePlayback(creature);
    }

    /// <summary>Hands control to another animation without issuing an idle/recovery action.</summary>
    public void ReleaseForNativePlayback(uint creature)
    {
        if (!_runtime.IsValid(creature) || string.IsNullOrEmpty(_runtime.GetToken(creature))) return;
        Restore(creature, _runtime.GetToken(creature));
    }

    /// <summary>
    /// Remembers a cast's clip that outlasts the cast: <see cref="ReplaceWindup"/> may end it, and its own end keeps what the
    /// creature has queued. A null token forgets the last one.
    /// </summary>
    public void TrackWindup(uint creature, string token)
    {
        if (string.IsNullOrEmpty(token)) _windupTokens.Remove(creature);
        else _windupTokens[creature] = token;
    }

    /// <summary>The token of the tracked windup, or null. A newer playback may already have replaced it.</summary>
    public string GetWindup(uint creature) => _windupTokens.GetValueOrDefault(creature);

    private bool IsTrackedWindup(uint creature, string token) => IsPlayback(_windupTokens, creature, token);

    private static bool IsPlayback(Dictionary<uint, string> tokens, uint creature, string token) =>
        tokens.TryGetValue(creature, out var active) && (active == token || EndingPrefix + active == token);

    /// <summary>
    /// Drops everything remembered for this playback and nothing of a newer one. The scheduled ends also call this, because
    /// a creature that logged out or despawned restores nothing.
    /// </summary>
    private void ForgetPlayback(uint creature, string token)
    {
        foreach (var tokens in new[] { _restrictedPlaybackTokens, _heldPlaybackTokens, _torchPlaybackTokens, _windupTokens, _holdLiftTokens })
            if (IsPlayback(tokens, creature, token)) tokens.Remove(creature);
        if (_carriers.TryGetValue(creature, out var carrier) && (carrier.Token == token || EndingPrefix + carrier.Token == token))
            _carriers.Remove(creature);
        if (_equipmentRequests.TryGetValue(creature, out var request) &&
            (request.PlaybackToken == token || EndingPrefix + request.PlaybackToken == token))
            _equipmentRequests.Remove(creature);
    }

    /// <summary>
    /// Queues the animation a tracked windup leads into. The engine keeps the windup at the head of the action queue for
    /// its whole duration, so the animation takes its place there, ahead of anything queued during the windup. When the
    /// windup no longer plays, the animation waits its turn and whatever replaced the windup is left alone.
    /// </summary>
    /// <param name="liftedHold">The carrying hold to take the weapon out of just before the animation, when it plays next.</param>
    /// <param name="liftSeconds">How long that hold stays away.</param>
    public void ReplaceWindup(uint creature, Action queueAnimation,
        AnimationWeaponHold liftedHold = AnimationWeaponHold.None, float liftSeconds = 0f)
    {
        var ended = _windupTokens.Remove(creature, out var token) && IsCurrent(creature, token) &&
            _runtime.EndLeadingAnimation(creature);
        if (IsCurrent(creature, token)) ReleaseForNativePlayback(creature);
        // Behind other actions the mappings would run out first, so the animation then keeps the hold.
        var lifts = (ended || !_runtime.HasActions(creature)) && BeginHoldLift(creature, liftedHold, liftSeconds);
        if (lifts && !ended) _runtime.QueueHoldRemoval(creature);
        queueAnimation();
        if (!ended) return;
        _runtime.MoveQueuedAnimationToFront(creature);
        if (!lifts) return;
        // Queued last and moved in front of the animation, so the hold is gone when it starts.
        _runtime.QueueHoldRemoval(creature);
        _runtime.MoveQueuedAnimationToFront(creature);
    }

    /// <summary>
    /// Stops only the playback that owns this token, and keeps the actions queued behind it: the next one starts at
    /// once, and only a creature with nothing queued plays the clip's exit.
    /// </summary>
    public bool StopKeepingQueue(uint creature, string token)
    {
        if (!IsCurrent(creature, token)) return false;
        var hasOtherActions = _runtime.HasOtherActions(creature);
        _runtime.EndLeadingAnimation(creature);
        Complete(creature, token, releasePose: !hasOtherActions);
        return true;
    }

    /// <summary>Stops only the playback that owns this token, leaving a newer animation and its actions alone.</summary>
    public bool StopIfCurrent(uint creature, string token, bool cancelQueuedAnimation = false)
    {
        if (!IsCurrent(creature, token)) return false;
        // Only a started, owned clip may cancel its scripted action. An idle creature can
        // also have unrelated queued script work, so action type alone is not ownership.
        if (cancelQueuedAnimation && _runtime.CurrentAction(creature) == ActionType.Invalid)
            _runtime.ClearActions(creature);
        Complete(creature, token);
        return true;
    }

    public bool IsCurrent(uint creature, string token) =>
        !string.IsNullOrEmpty(token) && !token.StartsWith(EndingPrefix, StringComparison.Ordinal) &&
        _runtime.IsValid(creature) && _runtime.GetToken(creature) == token;
}
