using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// Watches each chat line the engine sends to one client, so <see cref="IChatPortraitTellsService"/> knows which speaker's
    /// portrait that client's chat log holds for each connection slot. Every player chat channel the engine fans out,
    /// including NWNX Chat sends and SpeakString, reaches one of the nine hooks per recipient
    /// (<c>Native.ChatPortraitSpeakers</c>), and all of them end here through the <c>ChatPortraitSpeakersSink</c>.
    /// </summary>
    public sealed unsafe class ChatPortraitSpeakersHook : IChatPortraitSpeakersHook
    {
        private readonly IChatPortraitTellsService _chatPortraitTells;

        public ChatPortraitSpeakersHook(IChatPortraitTellsService chatPortraitTells)
        {
            _chatPortraitTells = chatPortraitTells;
        }

        public int Send(void* message, uint recipient, uint speaker, void* text, nint original)
        {
            try
            {
                _chatPortraitTells.RecordChatLine(recipient, speaker);
            }
            catch (Exception exception)
            {
                Log.WriteError(exception, "Could not record a chat portrait speaker");
            }

            return ((delegate* unmanaged<void*, uint, uint, void*, int>)original)(message, recipient, speaker, text);
        }
    }
}
