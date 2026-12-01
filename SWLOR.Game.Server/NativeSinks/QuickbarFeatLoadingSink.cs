using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Abilities;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>Forwards the engine's quickbar loading to <see cref="IQuickbarFeatLoadingHook"/>, which applies saved targeting preferences.</summary>
public sealed unsafe class QuickbarFeatLoadingSink : IQuickbarFeatLoadingSink
{
    private readonly IQuickbarFeatLoadingHook _hook;

    public QuickbarFeatLoadingSink(IQuickbarFeatLoadingHook hook)
    {
        _hook = hook;
    }

    public void LoadQuickButtons(void* creature, void* resource, void* structure, nint original)
        => _hook.LoadQuickButtons(creature, resource, structure, original);
}
