using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>Forwards the engine's validation of a new server character to <see cref="IPlayerCreationHook"/>, which authorizes initial setup.</summary>
public sealed unsafe class PlayerCreationSink : IPlayerCreationSink
{
    private readonly IPlayerCreationHook _hook;

    public PlayerCreationSink(IPlayerCreationHook hook)
    {
        _hook = hook;
    }

    public uint Validate(void* server, void* client, void* data, uint size, nint original)
        => _hook.Validate(server, client, data, size, original);
}
