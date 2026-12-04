using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AnimationService;

/// <summary>
/// When each authored pistol shot fires, in seconds after its impact clip starts: the recoil and shot beats of
/// <c>design/animations/pistol/choreographies.json</c>. A blaster bolt leaves the shooter on each beat, whatever
/// weapon is held, so the clip, its grip fallback and a missed shot all visibly fire.
/// </summary>
public static class AuthoredShotBeats
{
    private static readonly Dictionary<string, float[]> Beats = new()
    {
        [AuthoredAnimation.DeadMansHand.Name] = new[] { 0.76f },
        [AuthoredAnimation.DisarmingShot.Name] = new[] { 0.67f },
        [AuthoredAnimation.DoubleShot.Name] = new[] { 0.38f, 0.70f },
        [AuthoredAnimation.FanTheHammer.Name] = new[] { 0.38f, 0.75f, 1.15f },
        [AuthoredAnimation.InterruptingShot.Name] = new[] { 0.44f },
        [AuthoredAnimation.LastWord.Name] = new[] { 0.98f },
        [AuthoredAnimation.PointBlankBurst.Name] = new[] { 0.42f, 0.80f },
        [AuthoredAnimation.QuickDraw.Name] = new[] { 0.45f },
    };

    public static IReadOnlyCollection<string> ClipNames => Beats.Keys;

    public static IReadOnlyList<float> For(AnimationClip clip) =>
        clip != null && Beats.TryGetValue(clip.Name, out var beats) ? beats : Array.Empty<float>();

    /// <summary>
    /// Pairs each beat with a target in turn. Every target receives at least one bolt: targets beyond the
    /// last beat are fired at on that beat.
    /// </summary>
    public static IReadOnlyList<(float Seconds, uint Target)> Volley(IReadOnlyList<float> beats, IReadOnlyList<uint> targets)
    {
        var volley = new List<(float, uint)>();
        if (beats == null || beats.Count == 0 || targets == null || targets.Count == 0) return volley;
        var shots = Math.Max(beats.Count, targets.Count);
        for (var shot = 0; shot < shots; shot++)
            volley.Add((beats[Math.Min(shot, beats.Count - 1)], targets[shot % targets.Count]));
        return volley;
    }
}
