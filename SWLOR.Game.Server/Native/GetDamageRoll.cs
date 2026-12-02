using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// The install of the weapon damage roll hook. The damage rules live in <c>CombatWeaponDamageRollService</c>,
    /// <c>CombatWeaponDamageTargetService</c> and <c>CombatForceConversionStanceService</c>; <c>GetDamageRollSink</c> forwards to
    /// the first.
    /// </summary>
    public static class GetDamageRoll
    {
        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHook()
        {
            NativeHookAccess.Hooks.Enable(NativeHookId.GetDamageRoll);
        }
    }
}
