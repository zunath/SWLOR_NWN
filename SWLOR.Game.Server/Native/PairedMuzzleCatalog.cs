using System.Collections.Generic;
using MuzzleOffset = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Native;

/// <summary>
/// Where each body frame's barrels point from when a pistol pair fires, in metres right of, ahead of and above the
/// actor's feet.
/// </summary>
/// <remarks>
/// The server cannot evaluate client skeletal attachments, so these are read from the frame's skeleton in
/// <c>sw_twinpisto</c> when each hand fires: 0.19 s for the main hand, 0.42 s for the companion, whose arm is turned
/// inward. They hold the barrel tip of a median full-size pistol in the hand most species of that frame show. A longer or
/// shorter gun ends up to 17 cm ahead of or behind its point.
/// </remarks>
public static class PairedMuzzleCatalog
{
    public const string ReferenceBody = "pmh";

    public static readonly IReadOnlyDictionary<string, (MuzzleOffset Main, MuzzleOffset Companion)> Bodies =
        new Dictionary<string, (MuzzleOffset Main, MuzzleOffset Companion)>
    {
        ["pmh"] = (new(.17f, .91f, 1.59f), new(-.09f, .85f, 1.65f)),
        ["pfh"] = (new(.11f, .83f, 1.48f), new(.00f, .78f, 1.51f)),
        ["pme"] = (new(.13f, .84f, 1.45f), new(-.05f, .78f, 1.50f)),
        ["pfe"] = (new(.08f, .76f, 1.35f), new(.02f, .72f, 1.38f)),
        ["pmd"] = (new(.19f, .89f, 1.19f), new(-.09f, .85f, 1.24f)),
        ["pfd"] = (new(.18f, .85f, 1.13f), new(-.09f, .81f, 1.17f)),
        ["pmo"] = (new(.29f, 1.14f, 1.68f), new(-.19f, 1.09f, 1.71f)),
        ["pfo"] = (new(.26f, 1.07f, 1.60f), new(-.17f, 1.03f, 1.63f)),
        ["pmz"] = (new(.19f, .92f, 1.60f), new(-.09f, .88f, 1.63f)),
        ["pfz"] = (new(.19f, .87f, 1.58f), new(-.09f, .82f, 1.61f)),
    };

    /// <summary>The frame's muzzle, or the male human one for a body without its own.</summary>
    public static MuzzleOffset Get(string body, bool companion)
    {
        if (!Bodies.TryGetValue(body ?? string.Empty, out var muzzles))
            muzzles = Bodies[ReferenceBody];
        return companion ? muzzles.Companion : muzzles.Main;
    }
}
