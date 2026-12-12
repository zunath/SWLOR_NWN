using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// When this server booted and when the previous one was last seen running. A restart or crash stops time-limited
    /// work the player cannot finish while the server is down, such as a freight run, so that work can be given its time
    /// back (<see cref="TradeService.FreightContractRules.RestartDeadline"/>).
    /// </summary>
    public static class ServerUptime
    {
        /// <summary>How often the running server saves that it is alive.</summary>
        public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(1);

        /// <summary>When this server booted (UTC), or the default before the module loads.</summary>
        public static DateTime BootedAtUtc { get; private set; }

        /// <summary>
        /// When the previous server run was last seen alive (UTC), at most <see cref="HeartbeatInterval"/> before it went
        /// down; the default when no run has saved it yet.
        /// </summary>
        public static DateTime PreviousLastAliveUtc { get; private set; }

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void StartHeartbeat()
        {
            PreviousLastAliveUtc = DB.Get<ServerHeartbeat>(ServerHeartbeat.RecordId)?.LastAliveAt ?? default;
            BootedAtUtc = DateTime.UtcNow;
            SaveHeartbeat();
            Scheduler.ScheduleRepeating(SaveHeartbeat, HeartbeatInterval);
        }

        private static void SaveHeartbeat()
        {
            DB.Set(new ServerHeartbeat { LastAliveAt = DateTime.UtcNow });
        }
    }
}
