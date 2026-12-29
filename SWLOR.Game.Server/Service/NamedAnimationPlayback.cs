using System;
using System.Collections.Generic;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service;

/// <summary>The native operations required for a temporary per-creature animation replacement.</summary>
public interface INamedAnimationRuntime
{
    bool IsValid(uint creature);
    string GetToken(uint creature);
    void SetToken(uint creature, string token);
    void Replace(uint creature, string source, string replacement);
    ActionType CurrentAction(uint creature);
    void ClearActions(uint creature);
    void Schedule(float seconds, Action callback);
}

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
    /// without cancelling gameplay actions.
    /// </summary>
    public bool InvalidateEquipmentPlayback(uint creature)
    {
        _equipmentRequests.Remove(creature);
        _restrictedPlaybackTokens.Remove(creature, out var restrictedToken);
        _heldPlaybackTokens.Remove(creature, out var heldToken);
        if (!_runtime.IsValid(creature)) return false;
        var token = _runtime.GetToken(creature);
        bool Owns(string active) => active != null && (token == active || token == EndingPrefix + active);
        if (!Owns(restrictedToken) && !Owns(heldToken)) return false;
        ReleaseForNativePlayback(creature);
        return true;
    }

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
            // DodgeSide clears xbowr and plpause1 before playing dodges. Replacement
            // lookup is a single pass: the other layer's alias removes the existing physical
            // hold while the held layer's own mapping suppresses subsequent hold refreshes.
            // Install all mappings in this script callback before issuing playback.
            var held = weaponHold != AnimationWeaponHold.None;
            _runtime.Replace(creature, HoldCarrierSource, held ? loop : "");
            _runtime.Replace(creature, RifleHoldSource, weaponHold switch
            {
                AnimationWeaponHold.Rifle => NoHoldName,
                AnimationWeaponHold.Shoulder => ShoulderHoldSource,
                AnimationWeaponHold.Torch => TorchHoldSource,
                _ => ""
            });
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
            _runtime.Replace(creature, ShoulderHoldSource, weaponHold switch
            {
                AnimationWeaponHold.Rifle => RifleHoldSource,
                AnimationWeaponHold.Shoulder => NoHoldName,
                _ => liftShoulderHoldInPlace ? NoHoldName : ""
            });
            // Native queue cleanup normally runs first. A module-owned timeout also restores the
            // map when combat, movement, death, or another script clears the queued cleanup action.
            _runtime.Schedule(duration + 1f, () => Complete(creature, token));
            if (completeAtDuration)
                _runtime.Schedule(duration, () => Complete(creature, token));
            return token;
        }
        catch
        {
            Complete(creature, token);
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
            });
            return token;
        }
        catch
        {
            if (IsCurrent(creature, token)) ReleaseForNativePlayback(creature);
            throw;
        }
    }

    public void Complete(uint creature, string token)
    {
        if (!IsCurrent(creature, token)) return;
        var endingToken = EndingPrefix + token;
        _runtime.SetToken(creature, endingToken);
        try
        {
            _releasePose?.Invoke(creature, () => OwnsExit(creature, endingToken));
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
        if (!OwnsExit(creature, endingToken)) return;
        if (_restrictedPlaybackTokens.TryGetValue(creature, out var activeToken) &&
            (activeToken == endingToken || EndingPrefix + activeToken == endingToken))
            _restrictedPlaybackTokens.Remove(creature);
        if (_heldPlaybackTokens.TryGetValue(creature, out var heldToken) &&
            (heldToken == endingToken || EndingPrefix + heldToken == endingToken))
            _heldPlaybackTokens.Remove(creature);
        if (_equipmentRequests.TryGetValue(creature, out var request) &&
            (request.PlaybackToken == endingToken || EndingPrefix + request.PlaybackToken == endingToken))
            _equipmentRequests.Remove(creature);
        _runtime.Replace(creature, StartSource, "");
        _runtime.Replace(creature, LoopSource, "");
        _runtime.Replace(creature, EndSource, "");
        _runtime.Replace(creature, HoldCarrierSource, "");
        _runtime.Replace(creature, RifleHoldSource, "");
        _runtime.Replace(creature, ShoulderHoldSource, "");
        if (_torchPlaybackTokens.Remove(creature))
            _runtime.Replace(creature, TorchHoldSource, "");
        _runtime.SetToken(creature, "");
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
        ReleaseForNativePlayback(creature);
    }

    /// <summary>Hands control to another animation without issuing an idle/recovery action.</summary>
    public void ReleaseForNativePlayback(uint creature)
    {
        if (!_runtime.IsValid(creature) || string.IsNullOrEmpty(_runtime.GetToken(creature))) return;
        Restore(creature, _runtime.GetToken(creature));
    }

    /// <summary>
    /// Hands control to a native animation that is about to be queued. The engine keeps a played pose at the head of
    /// the action queue for its whole duration, so an owned pose is dropped or the queued animation would wait for it.
    /// </summary>
    public void ReleaseForQueuedNativePlayback(uint creature)
    {
        if (!_runtime.IsValid(creature)) return;
        if (IsCurrent(creature, _runtime.GetToken(creature))) CancelAnimationAction(creature);
        ReleaseForNativePlayback(creature);
    }

    // Only a started, owned clip may cancel its scripted action. An idle creature can
    // also have unrelated queued script work, so action type alone is not ownership.
    private void CancelAnimationAction(uint creature)
    {
        if (_runtime.CurrentAction(creature) == ActionType.Invalid)
            _runtime.ClearActions(creature);
    }

    /// <summary>Stops only the playback that owns this token, leaving a newer animation and its actions alone.</summary>
    public bool StopIfCurrent(uint creature, string token, bool cancelQueuedAnimation = false)
    {
        if (!IsCurrent(creature, token)) return false;
        if (cancelQueuedAnimation) CancelAnimationAction(creature);
        Complete(creature, token);
        return true;
    }

    public bool IsCurrent(uint creature, string token) =>
        !string.IsNullOrEmpty(token) && !token.StartsWith(EndingPrefix, StringComparison.Ordinal) &&
        _runtime.IsValid(creature) && _runtime.GetToken(creature) == token;
}
