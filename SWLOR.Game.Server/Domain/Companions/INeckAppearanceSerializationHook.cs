namespace SWLOR.Game.Server.Domain.Companions;

/// <summary>
/// The work of the hook on the engine's item appearance writer (<see cref="NeckAppearanceSerializationHook"/>). The
/// <c>NeckAppearanceSerializationSink</c> of <c>NativeSinks</c> forwards each call here with the engine function's own parameters and its
/// trampoline. The member projects the equipped neck, shoulder and part-skin models, calls the engine function, then restores the
/// authored model ids.
/// </summary>
public unsafe interface INeckAppearanceSerializationHook
{
    /// <summary>Writes the item's appearance to the client message with the rendered neck, shoulder and part models in place of the authored ids.</summary>
    void Write(void* message, void* player, void* itemPointer, nint original);
}
