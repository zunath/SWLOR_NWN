namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// The work of the hook on the engine's validation of a new server character (<see cref="PlayerCreationHook"/>). The
    /// <c>PlayerCreationSink</c> of <c>NativeSinks</c> forwards the call here with the engine function's own parameters and
    /// its trampoline.
    /// </summary>
    public unsafe interface IPlayerCreationHook
    {
        /// <summary>
        /// Validates the character as the engine does and, when the engine accepts it, records that initial setup is
        /// pending. Returns the engine's result.
        /// </summary>
        uint Validate(void* server, void* client, void* data, uint size, nint original);
    }
}
