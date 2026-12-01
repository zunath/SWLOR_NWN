using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>Authorizes initial setup only after the engine accepts a new server character.</summary>
    public sealed unsafe class PlayerCreationHook : IPlayerCreationHook
    {
        private readonly IDBService _db;

        public PlayerCreationHook(IDBService db)
        {
            _db = db;
        }

        public uint Validate(void* server, void* client, void* data, uint size, nint original)
        {
            var result = ((delegate* unmanaged<void*, void*, void*, uint, uint>)original)(server, client, data, size);
            // Zero is success; other results are the engine's rejection-message strrefs.
            if (result != 0) return result;
            try
            {
                var nativePlayer = CNWSPlayer.FromPointer(client);
                var creature = nativePlayer.GetGameObject()?.AsNWSCreature();
                if (creature == null) throw new InvalidOperationException("Accepted character has no creature object.");
                using var uuid = creature.m_pUUID.GetOrAssignRandom();
                var playerId = uuid.ToString();
                RecordValidatedCreation(result, playerId, () => _db.Get<Player>(playerId), () =>
                {
                    // The engine's first save may predate UUID assignment. Persist that
                    // identity before creating the record used to resume initial setup.
                    if (nativePlayer.SaveServerCharacter() == 0)
                        throw new InvalidOperationException("The new character identity could not be saved.");
                }, player => _db.Set(player));
            }
            catch (Exception exception)
            {
                // The entry guard refuses setup if the durable authorization was not saved.
                Log.WriteError(exception, "Could not record accepted character creation");
            }
            return result;
        }

        internal static void RecordValidatedCreation(uint validationResult, string playerId,
            Func<Player> loadPlayer, Action saveCharacter, Action<Player> savePlayer)
        {
            if (validationResult != 0 || string.IsNullOrWhiteSpace(playerId) || loadPlayer() != null) return;
            saveCharacter();
            // Persist before module entry so reconnects and failed initial exports retain intent.
            savePlayer(new Player(playerId) { CharacterInitializationPending = true });
        }
    }
}
