namespace SWLOR.Game.Server.Entity
{
    /// <summary>One time the server was down: when it was last seen running and when it booted again (UTC).</summary>
    public class ServerRestartGap
    {
        /// <summary>The last heartbeat the stopped server saved.</summary>
        public DateTime StoppedAt { get; set; }

        /// <summary>When the next server booted.</summary>
        public DateTime BootedAt { get; set; }
    }
}
