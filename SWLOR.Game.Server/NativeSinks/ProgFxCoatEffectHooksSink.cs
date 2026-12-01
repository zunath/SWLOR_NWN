using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Forwards the coating visual effect and petrification hooks to <see cref="IProgFxCoatEffectHook"/>, which tells
/// <see cref="IProgFxCoatService"/> when a coating is applied to or removed from a creature. <c>Native.ProgFxCoatEffectHooks</c>
/// installs the hooks.
/// </summary>
public sealed unsafe class ProgFxCoatEffectHooksSink : IProgFxCoatEffectHooksSink
{
    private readonly IProgFxCoatEffectHook _hook;

    public ProgFxCoatEffectHooksSink(IProgFxCoatEffectHook hook)
    {
        _hook = hook;
    }

    public int ApplyVisualEffect(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original)
        => _hook.ApplyVisualEffect(effectListHandler, pObject, pEffect, bLoadingGame, original);

    public int RemoveVisualEffect(void* effectListHandler, void* pObject, void* pEffect, nint original)
        => _hook.RemoveVisualEffect(effectListHandler, pObject, pEffect, original);

    public int ApplyPetrify(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original)
        => _hook.ApplyPetrify(effectListHandler, pObject, pEffect, bLoadingGame, original);

    public int RemovePetrify(void* effectListHandler, void* pObject, void* pEffect, nint original)
        => _hook.RemovePetrify(effectListHandler, pObject, pEffect, original);
}
