using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Forwards the engine's appearance writer to <see cref="INeckAppearanceSerializationHook"/>, which projects the equipped
/// neck, shoulder and part-skin models into the appearance sent to a client.
/// </summary>
public sealed unsafe class NeckAppearanceSerializationSink : INeckAppearanceSerializationSink
{
    private readonly INeckAppearanceSerializationHook _hook;

    public NeckAppearanceSerializationSink(INeckAppearanceSerializationHook hook)
    {
        _hook = hook;
    }

    public void Write(void* message, void* player, void* itemPointer, nint original)
        => _hook.Write(message, player, itemPointer, original);
}
