using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.NativeSinks;

namespace SWLOR.Game.Server.Native;

/// <summary>Enables the hook that lets <see cref="QuickbarFeatLoadingSink"/> restore saved quickbars with either targeting representation of an ability.</summary>
public sealed class QuickbarFeatLoading
{
    private readonly IHookControl _hooks;

    public QuickbarFeatLoading(IHookControl hooks)
    {
        _hooks = hooks;
    }

    [BootPhase(BootReload.NativeHook)]
    [NWNEventHandler(ScriptName.OnModuleLoad)]
    public void RegisterHook()
    {
        _hooks.Enable(NativeHookId.QuickbarFeatLoading);
    }
}
