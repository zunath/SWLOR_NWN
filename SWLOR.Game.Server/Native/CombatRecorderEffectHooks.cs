using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Observes every damage and heal effect the engine applies, so the combat recorder sees
    /// exact HP and temporary-HP changes from all sources. Installed the first time a recording
    /// starts; while no recording runs each hook only checks <see cref="Domain.Combat.ICombatRecorderService.IsRecording"/>
    /// and calls the original function. The hook bodies are <see cref="Domain.Combat.CombatRecordDamageEffectHooksService"/>
    /// and the pool reads are <see cref="Domain.Combat.CombatRecordHitPointReads"/>.
    /// </summary>
    public static class CombatRecorderEffectHooks
    {
        /// <summary>
        /// Enables the two hooks (<c>SWLOR.Game.NativeHooks.CombatRecorderEffectHooksTrampolines</c>), each once for the
        /// process. A hook that installed stays installed even if the other one fails, so a later retry never hooks the
        /// same function twice.
        /// </summary>
        public static void Install()
        {
            NativeHookAccess.Hooks.Enable(NativeHookId.CombatRecorderEffectHooks);
        }
    }
}
