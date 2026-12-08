using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// A player setting their own base descriptor: the write that used to be on <see cref="PlayerDescriptorService"/>, moved here
    /// unchanged. A part of the descriptors with no state.
    /// </summary>
    public class PlayerDescriptorEditService : IPlayerDescriptorEditService
    {
        private readonly IDBService _db;
        private readonly IPlayerKnownNameService _playerKnownName;
        private readonly IPlayerNameOverrideService _playerNameOverride;
        private readonly IDisguiseIdentityService _identity;

        public PlayerDescriptorEditService(IDBService db, IPlayerKnownNameService playerKnownName, IPlayerNameOverrideService playerNameOverride, IDisguiseIdentityService identity)
        {
            _db = db;
            _playerKnownName = playerKnownName;
            _playerNameOverride = playerNameOverride;
            _identity = identity;
        }

        public void SetUnknownDisplayName(uint player, string name)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player))
                throw new ArgumentException("Unknown display names may only be set for player characters.");

            var validationError = _playerKnownName.ValidateKnownNameInput(name);
            if (!string.IsNullOrWhiteSpace(validationError))
                throw new ArgumentException(validationError);

            var sanitizedName = PlayerNameRules.SanitizeKnownName(name);
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var previousDescriptor = dbPlayer.UnknownDisplayName ?? string.Empty;
            dbPlayer.UnknownDisplayName = sanitizedName;
            _db.Set(dbPlayer);

            WriteStructuredLog(LogGroup.PublicDescriptors,
                "Base descriptor changed: PlayerId={PlayerId} PlayerName={PlayerName} IdentityKey={IdentityKey} ActiveIdentityKey={ActiveIdentityKey} PreviousDescriptor={PreviousDescriptor} Descriptor={Descriptor}",
                playerId, GetName(player), playerId, GetDisguiseIdentityKey(player), previousDescriptor, sanitizedName);

            _playerNameOverride.RefreshNameOverridesForPlayer(player);
        }

        /// <summary>The structured log line: <c>Log.WriteStructured</c> (<c>Log</c> stays static for now).</summary>
        protected virtual void WriteStructuredLog(LogGroup group, string messageTemplate, params object[] propertyValues)
        {
            Log.WriteStructured(group, messageTemplate, propertyValues);
        }

        /// <summary>The identity key of the player's active identity: <c>DisguiseIdentity.GetIdentityKey</c>.</summary>
        protected virtual string GetDisguiseIdentityKey(uint player)
        {
            return _identity.GetIdentityKey(player);
        }
    }
}
