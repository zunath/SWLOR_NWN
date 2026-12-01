using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>Serializes player-list additions separately for each observer's private names; <see cref="PlayerListNamePrivacy"/> does the work.</summary>
public sealed unsafe class PlayerListNamePrivacySink : IPlayerListNamePrivacySink
{
    public int SendPlayerListAdd(void* message, uint recipientId, void* newPlayer, nint original)
        => PlayerListNamePrivacy.SendPlayerListAdd(message, recipientId, newPlayer, original);
}
