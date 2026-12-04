using System;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// The player side of a planned server restart. Being booted by one is not the player's choice, so it does not count as leaving.
    /// </summary>
    public static class ServerRestart
    {
        /// <summary>
        /// A reminder sent this close to the automated restart is the restart warning.
        /// </summary>
        public static readonly TimeSpan WarningLeadTime = TimeSpan.FromHours(1);

        /// <summary>
        /// The automated restart starts on the first heartbeat within this long after its scheduled time.
        /// </summary>
        public static readonly TimeSpan AutomatedRestartWindow = TimeSpan.FromSeconds(30);

        private static DateTime _warnedRestartUtc = DateTime.MinValue;

        /// <summary>
        /// True from the moment a planned restart starts booting players until the server stops.
        /// </summary>
        public static bool IsRestarting { get; private set; }

        /// <summary>
        /// Records that a restart reminder went out. A reminder within <see cref="WarningLeadTime"/> of the restart is the restart warning.
        /// </summary>
        public static void RecordReminder(DateTime nowUtc, DateTime restartUtc)
        {
            if (restartUtc > nowUtc && restartUtc - nowUtc <= WarningLeadTime)
                _warnedRestartUtc = restartUtc;
        }

        /// <summary>
        /// True once the restart warning has gone out until the automated restart window closes, or while a planned restart is booting players.
        /// </summary>
        public static bool IsNearRestart(DateTime nowUtc) =>
            IsRestarting || (_warnedRestartUtc != DateTime.MinValue && nowUtc < _warnedRestartUtc + AutomatedRestartWindow);

        public static void BootAllPlayers(string message)
        {
            IsRestarting = true;
            StatusEffect.SaveTogglesForRestart();

            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                ExportSingleCharacter(player);
                BootPC(player, message);
            }
        }
    }
}
