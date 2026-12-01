namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// The work of the hook on every chat line the engine sends to one client (<see cref="ChatPortraitSpeakersHook"/>). The
    /// <c>ChatPortraitSpeakersSink</c> of <c>NativeSinks</c> forwards each call here with the engine function's own
    /// parameters and its trampoline.
    /// </summary>
    public unsafe interface IChatPortraitSpeakersHook
    {
        /// <summary>
        /// Records the line's speaker for the recipient's connection slot, then sends the line as the engine would.
        /// A failure to record is logged and never keeps the line from the client.
        /// </summary>
        int Send(void* message, uint recipient, uint speaker, void* text, nint original);
    }
}
