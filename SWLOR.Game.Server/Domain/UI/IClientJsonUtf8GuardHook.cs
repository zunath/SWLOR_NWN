namespace SWLOR.Game.Server.Domain.UI
{
    /// <summary>
    /// The work of the hooks on the JSON that clients send with NUI events and bind updates (<see cref="ClientJsonUtf8GuardHook"/>).
    /// The <c>ClientJsonUtf8GuardSink</c> of <c>NativeSinks</c> forwards each call here with the engine function's own
    /// parameters and its trampoline.
    /// </summary>
    public unsafe interface IClientJsonUtf8GuardHook
    {
        /// <summary>
        /// Handles a NUI event or bind update as the engine does, noting its sender so a repair of its JSON names the player.
        /// </summary>
        int HandleNuiEvent(void* message, void* player, byte minor, nint original);

        /// <summary>
        /// Repairs or rejects invalid UTF-8 in the JSON the engine is about to decode, decodes it as the engine does, and
        /// repairs the decoded string values. Returns the decoded json through the engine's hidden result pointer.
        /// </summary>
        void* ReadJson(void* result, void* message, nint original);
    }
}
