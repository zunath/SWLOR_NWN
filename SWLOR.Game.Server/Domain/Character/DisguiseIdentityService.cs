using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// A player's active disguise, the identity key known names are stored under and whether the account name is scrambled, read
    /// from the database. A part of the disguises with no state; the key prefix stays on <see cref="DisguiseService"/>.
    /// </summary>
    public class DisguiseIdentityService : IDisguiseIdentityService
    {
        private readonly IDBService _db;

        public DisguiseIdentityService(IDBService db)
        {
            _db = db;
        }

        public string BuildIdentityKey(string disguiseId)
        {
            return $"{DisguiseService.IdentityKeyPrefix}{disguiseId}";
        }

        public bool IsDisguiseIdentityKey(string identityKey)
        {
            return !string.IsNullOrWhiteSpace(identityKey) &&
                   identityKey.StartsWith(DisguiseService.IdentityKeyPrefix, StringComparison.OrdinalIgnoreCase);
        }

        public string GetIdentityKey(uint player)
        {
            var activeDisguise = GetActiveDisguise(player);
            return activeDisguise == null
                ? GetObjectUUID(player)
                : BuildIdentityKey(activeDisguise.Id);
        }

        public bool ShouldScrambleAccountName(uint player)
        {
            var activeDisguise = GetActiveDisguise(player);
            if (activeDisguise != null)
                return activeDisguise.ScrambleAccountId;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            return dbPlayer?.Settings?.ScrambleAccountName ?? true;
        }

        public PlayerDisguise GetActiveDisguise(uint player)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player))
                return null;

            var playerId = GetObjectUUID(player);
            if (string.IsNullOrWhiteSpace(playerId))
                return null;

            var dbPlayer = _db.Get<Player>(playerId);
            return GetActiveDisguise(dbPlayer);
        }

        public PlayerDisguise GetActiveDisguise(Player dbPlayer)
        {
            if (dbPlayer == null ||
                string.IsNullOrWhiteSpace(dbPlayer.ActiveDisguiseId))
            {
                return null;
            }

            var disguise = _db.Get<PlayerDisguise>(dbPlayer.ActiveDisguiseId);
            if (disguise == null ||
                disguise.IsRetired ||
                disguise.PlayerId != dbPlayer.Id)
            {
                return null;
            }

            return disguise;
        }
    }
}
