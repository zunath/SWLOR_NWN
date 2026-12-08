using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// The install of the weapon damage roll hook. The damage rules live in <c>CombatWeaponDamageRollService</c>,
    /// <c>CombatWeaponDamageTargetService</c> and <c>CombatForceConversionStanceService</c>; <c>GetDamageRollSink</c> forwards to
    /// the first.
    /// </summary>
    public sealed class GetDamageRoll
    {
        private readonly IHookControl _hooks;

        public GetDamageRoll(IHookControl hooks)
        {
            _hooks = hooks;
        }

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.GetDamageRoll);
        }
    }
}
