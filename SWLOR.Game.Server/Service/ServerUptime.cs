using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.LogService;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// When this server booted and the recent times the server was down. A restart or crash stops time-limited work the
    /// player cannot finish while the server is down, such as a freight run, so that work can be given its time back
    /// (<see cref="TradeService.FreightContractRules.RestartDeadline(TradeService.FreightContract, IEnumerable{ServerRestartGap})"/>).
    /// </summary>
    public static class ServerUptime
    {
        /// <summary>How often the running server saves that it is alive.</summary>
        public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(1);

        /// <summary>
        /// How long a restart is remembered. A freight window lasts hours at most, so a contract older than this was late
        /// long before, whatever the restarts.
        /// </summary>
        public static readonly TimeSpan RestartHistory = TimeSpan.FromDays(7);

        private static ServerHeartbeat _heartbeat;

        /// <summary>When this server booted (UTC), or the default before the module loads.</summary>
        public static DateTime BootedAtUtc { get; private set; }

        /// <summary>
        /// The restarts of the last <see cref="RestartHistory"/>, oldest first, this boot included once the heartbeat is
        /// read. A player offline through several restarts has each one applied in turn.
        /// </summary>
        public static IReadOnlyList<ServerRestartGap> Restarts =>
            (IReadOnlyList<ServerRestartGap>)_heartbeat?.Restarts ?? Array.Empty<ServerRestartGap>();

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void StartHeartbeat()
        {
            BootedAtUtc = DateTime.UtcNow;
            // The repeating save is scheduled whatever the first one does, and retries reading the record until it can.
            SaveHeartbeat();
            Scheduler.ScheduleRepeating(SaveHeartbeat, HeartbeatInterval);
        }

        /// <summary>
        /// The restart history after a boot: the previous run's stop (its last heartbeat, if any) and this boot added, and
        /// restarts older than <paramref name="history"/> dropped. Oldest first.
        /// </summary>
        public static List<ServerRestartGap> AddRestart(IEnumerable<ServerRestartGap> restarts, DateTime lastAliveUtc, DateTime bootUtc, TimeSpan history)
        {
            var kept = (restarts ?? Enumerable.Empty<ServerRestartGap>())
                .Where(x => x != null && x.BootedAt < bootUtc && x.BootedAt > bootUtc - history)
                .ToList();
            if (lastAliveUtc != default && lastAliveUtc < bootUtc)
                kept.Add(new ServerRestartGap { StoppedAt = lastAliveUtc, BootedAt = bootUtc });
            return kept.OrderBy(x => x.BootedAt).ToList();
        }

        private static void SaveHeartbeat()
        {
            try
            {
                if (_heartbeat == null)
                {
                    // Until this server's first save the record still holds the previous run's last heartbeat.
                    var heartbeat = DB.Get<ServerHeartbeat>(ServerHeartbeat.RecordId) ?? new ServerHeartbeat();
                    heartbeat.Restarts = AddRestart(heartbeat.Restarts, heartbeat.LastAliveAt, BootedAtUtc, RestartHistory);
                    _heartbeat = heartbeat;
                }

                _heartbeat.LastAliveAt = DateTime.UtcNow;
                DB.Set(_heartbeat);
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"SERVER HEARTBEAT - not saved, retried in {HeartbeatInterval.TotalMinutes:0} minute(s): {ex.Message}");
            }
        }
    }
}
