using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.NativeSinks;

namespace SWLOR.Game.Server.Native
{
    /// <summary>Enables the hook that lets <see cref="NeckAppearanceSerializationSink"/> project the equipped neck, shoulder and part-skin models into the appearance the engine sends.</summary>
    public sealed class NeckAppearanceSerialization
    {
        private readonly IHookControl _hooks;

        public NeckAppearanceSerialization(IHookControl hooks)
        {
            _hooks = hooks;
        }

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.NeckAppearanceSerialization);
        }
    }
}
