using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Forwards the two engine functions that read the JSON clients send with NUI events and bind updates to
/// <see cref="IClientJsonUtf8GuardHook"/>, which makes that JSON safe for the engine to decode and log. The counters stay on
/// <see cref="Native.ClientJsonUtf8Guard"/>.
/// </summary>
public sealed unsafe class ClientJsonUtf8GuardSink : IClientJsonUtf8GuardSink
{
    private readonly IClientJsonUtf8GuardHook _hook;

    public ClientJsonUtf8GuardSink(IClientJsonUtf8GuardHook hook)
    {
        _hook = hook;
    }

    public int HandleNuiEvent(void* message, void* player, byte minor, nint original)
        => _hook.HandleNuiEvent(message, player, minor, original);

    public void* ReadJson(void* result, void* message, nint original)
        => _hook.ReadJson(result, message, original);
}
