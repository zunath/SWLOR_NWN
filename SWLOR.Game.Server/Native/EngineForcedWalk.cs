using NWN.Native.API;

namespace SWLOR.Game.Server.Native;

/// <summary>
/// The engine forces walking while a limit-movement-speed effect is applied; stealth applies one.
/// Clearing NWNX's always-walk override rebuilds the forced-walk flag, but the NWNX lookup misses
/// those effects and leaves the flag set from encumbrance alone, which lets a stealthed creature run.
/// </summary>
public static class EngineForcedWalk
{
    // Engine effect type, numbered differently from the script effect types.
    private const int LimitMovementSpeedEffectType = 59;

    /// <summary>
    /// Sets the forced-walk flag again while a limit-movement-speed effect is applied. The engine clears
    /// it when that effect is removed, as it does when the override was never involved.
    /// </summary>
    public static void RestoreFromAppliedEffects(uint creature)
    {
        var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(creature);
        if (native == null)
            return;

        foreach (var effect in native.m_appliedEffects)
        {
            if (effect.m_nType != LimitMovementSpeedEffectType)
                continue;

            native.m_bForcedWalk = 1;
            return;
        }
    }
}
