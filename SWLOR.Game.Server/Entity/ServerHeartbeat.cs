using System.Collections.Generic;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// When the server was last seen running, saved every minute, and the recent times it was down, so a login knows
    /// every restart since the player last played (<see cref="Service.ServerUptime"/>). One record. A new type, so no migration.
    /// </summary>
    public class ServerHeartbeat : EntityBase
    {
        public const string RecordId = "SWLOR_SERVER_HEARTBEAT";

        public ServerHeartbeat()
        {
            Id = RecordId;
            Restarts = new List<ServerRestartGap>();
        }

        /// <summary>The last time the running server saved this record (UTC).</summary>
        public DateTime LastAliveAt { get; set; }

        /// <summary>The restarts of the last <see cref="Service.ServerUptime.RestartHistory"/>, oldest first.</summary>
        public List<ServerRestartGap> Restarts { get; set; }
    }
}
