using NumericsVector3 = System.Numerics.Vector3;

namespace SWLOR.Game.Server.Native;

/// <summary>
/// The muzzle geometry of the cosmetic pistol launches: the offsets, the constants and the pure functions that place a
/// muzzle and lease an anchor. The anchors, the launches and their handlers live in
/// <c>ICombatPairedRangedPresentationService</c>.
/// </summary>
public static class PairedRangedPresentation
{
    public const string MuzzleBlueprint = "tp_muzzle";
    public const string MuzzleTag = "paired_pistol_muzzle";
    // Rush, the other two instant recast groups, a finishing capstone and a pending
    // three-shot ordinary batch can overlap fifteen cosmetic projectiles.
    public const int SourceAnchorCount = 16;

    // The authored firing pose and registered 11/201/11 pistol appearance define
    // this approximation; the server cannot evaluate client skeletal attachments.
    public static readonly NumericsVector3 MainMuzzleOffset = new(.23f, .82f, 1.52f);
    public static readonly NumericsVector3 CompanionMuzzleOffset = new(-.23f, .82f, 1.52f);

    public static NumericsVector3 ResolveMuzzle(NumericsVector3 origin, float facingDegrees, float scale = 1f) =>
        ResolveMuzzle(origin, facingDegrees, true, scale);

    public static NumericsVector3 ResolveMuzzle(NumericsVector3 origin, float facingDegrees, bool companion, float scale = 1f)
    {
        var offset = companion ? CompanionMuzzleOffset : MainMuzzleOffset;
        var radians = facingDegrees * MathF.PI / 180f;
        var forward = new NumericsVector3(MathF.Cos(radians), MathF.Sin(radians), 0f);
        var right = new NumericsVector3(MathF.Sin(radians), -MathF.Cos(radians), 0f);
        return origin + (right * offset.X + forward * offset.Y + NumericsVector3.UnitZ * offset.Z) * scale;
    }

    public static float FlightSeconds(float distance) => Math.Max(.02f, distance / 50f);

    public static bool ShouldPresentAbilityWeapon(bool activePair, uint weapon, uint main, uint companion) =>
        activePair && weapon != OBJECT_INVALID && (weapon == main || weapon == companion);

    public static bool IsCompanionSlot(int slot) => slot % 2 == 1;

    public static NumericsVector3 ResolveSlotMuzzle(NumericsVector3 origin, float facingDegrees, int slot, float scale = 1f) =>
        ResolveMuzzle(origin, facingDegrees, IsCompanionSlot(slot), scale);

    /// <summary>
    /// Each source stays fixed until its projectile has arrived. A free slot already waiting at
    /// the firing hand is preferred; any other free slot has to move in the launch frame.
    /// </summary>
    public static int LeaseProjectileAnchor(long[] busyUntil, long now, float distance, bool companion = true)
    {
        var slot = -1;
        for (var index = 0; index < busyUntil.Length && slot < 0; index++)
            if (busyUntil[index] <= now && IsCompanionSlot(index) == companion) slot = index;
        if (slot < 0) slot = Array.FindIndex(busyUntil, until => until <= now);
        if (slot >= 0)
            busyUntil[slot] = now + (long)Math.Ceiling(FlightSeconds(distance) * 1000f) + 100;
        return slot;
    }
}
