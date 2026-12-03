using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.NativeSinks;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Enables the hook that lets <see cref="PlayerCreationSink"/> authorize initial setup only after the engine
    /// accepts a new server character.
    /// </summary>
    public sealed class PlayerCreation
    {
        private readonly IHookControl _hooks;

        public PlayerCreation(IHookControl hooks)
        {
            _hooks = hooks;
        }

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.PlayerCreation);
        }
    }
}
