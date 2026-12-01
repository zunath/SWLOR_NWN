using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Social;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Forwards each chat line the engine sends to one client to <see cref="IChatPortraitSpeakersHook"/>, which records the
/// speaker for portrait tells. The nine hooks of <see cref="Native.ChatPortraitSpeakers"/> all end here.
/// </summary>
public sealed unsafe class ChatPortraitSpeakersSink : IChatPortraitSpeakersSink
{
    private readonly IChatPortraitSpeakersHook _hook;

    public ChatPortraitSpeakersSink(IChatPortraitSpeakersHook hook)
    {
        _hook = hook;
    }

    public int Send(void* message, uint recipient, uint speaker, void* text, nint original)
        => _hook.Send(message, recipient, speaker, text, original);
}
