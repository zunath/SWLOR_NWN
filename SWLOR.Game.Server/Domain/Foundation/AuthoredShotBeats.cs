using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// When each authored pistol shot fires, in seconds after its impact clip starts: the recoil and shot beats of
/// <c>design/animations/pistol/choreographies.json</c>. A blaster bolt leaves the shooter on each beat, whatever
/// weapon is held, so the clip, its grip fallback and a missed shot all visibly fire.
/// </summary>
public static class AuthoredShotBeats
{
    // Built on each read so the table holds no static state.
    private static IEnumerable<(string Name, float[] Beats)> Entries()
    {
        yield return (AuthoredAnimation.DeadMansHand.Name, new[] { 0.76f });
        yield return (AuthoredAnimation.DisarmingShot.Name, new[] { 0.67f });
        yield return (AuthoredAnimation.DoubleShot.Name, new[] { 0.38f, 0.70f });
        yield return (AuthoredAnimation.FanTheHammer.Name, new[] { 0.38f, 0.75f, 1.15f });
        yield return (AuthoredAnimation.InterruptingShot.Name, new[] { 0.44f });
        yield return (AuthoredAnimation.LastWord.Name, new[] { 0.98f });
        yield return (AuthoredAnimation.PointBlankBurst.Name, new[] { 0.42f, 0.80f });
        yield return (AuthoredAnimation.QuickDraw.Name, new[] { 0.45f });
    }

    public static IReadOnlyCollection<string> ClipNames => Entries().Select(entry => entry.Name).ToList();

    public static IReadOnlyList<float> For(AnimationClip clip)
    {
        if (clip == null)
            return Array.Empty<float>();

        foreach (var (name, beats) in Entries())
        {
            if (name == clip.Name)
                return beats;
        }

        return Array.Empty<float>();
    }

    /// <summary>
    /// The shots fired on one beat. Shot n fires on beat n, cycling through the shots when there are more beats than
    /// shots; shots beyond the last beat all fire on it, so every shot is seen.
    /// </summary>
    public static IReadOnlyList<T> ShotsOnBeat<T>(int beat, int beatCount, IReadOnlyList<T> shots)
    {
        if (shots == null || shots.Count == 0 || beat < 0 || beat >= beatCount) return Array.Empty<T>();
        if (beat < beatCount - 1) return new[] { shots[beat % shots.Count] };
        var fired = new List<T>();
        for (var shot = beat; shot < Math.Max(beatCount, shots.Count); shot++)
            fired.Add(shots[shot % shots.Count]);
        return fired;
    }
}
