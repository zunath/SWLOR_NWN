namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// When the server was last seen running, saved every minute, so the next boot knows when the server went down
    /// (<see cref="Service.ServerUptime"/>). One record. A new type, so no migration.
    /// </summary>
    public class ServerHeartbeat : EntityBase
    {
        public const string RecordId = "SWLOR_SERVER_HEARTBEAT";

        public ServerHeartbeat()
        {
            Id = RecordId;
        }

        /// <summary>The last time the running server saved this record (UTC).</summary>
        public DateTime LastAliveAt { get; set; }
    }
}
