using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Gameplay
{
    /// <summary>
    /// The player side of a planned server restart. Being booted by one is not the player's choice, so it does not count as leaving.
    /// Static callers reach the container's instance of <see cref="IServerRestartService"/> through <c>GameServices.ServerRestart</c>.
    /// </summary>
    public class ServerRestartService : IServerRestartService
    {
        private readonly IStatusEffectSessionService _statusEffectSession;

        public ServerRestartService(IStatusEffectSessionService statusEffectSession)
        {
            _statusEffectSession = statusEffectSession;
        }

        /// <summary>
        /// True from the moment a planned restart starts booting players until the server stops. A new build starts it false; no
        /// reload runs during a planned restart, which boots every player and stops.
        /// </summary>
        [ReloadState(ReloadStateKind.Runtime)]
        private bool _isRestarting;

        /// <summary>
        /// A reminder sent this close to the automated restart is the restart warning.
        /// </summary>
        public static readonly TimeSpan WarningLeadTime = TimeSpan.FromHours(1);

        /// <summary>
        /// The automated restart starts on the first heartbeat within this long after its scheduled time.
        /// </summary>
        public static readonly TimeSpan AutomatedRestartWindow = TimeSpan.FromSeconds(30);

        [ReloadState(ReloadStateKind.Runtime)]
        private DateTime _warnedRestartUtc = DateTime.MinValue;

        public bool IsRestarting => _isRestarting;

        /// <summary>
        /// Records that a restart reminder went out. A reminder within <see cref="WarningLeadTime"/> of the restart is the restart warning.
        /// </summary>
        public void RecordReminder(DateTime nowUtc, DateTime restartUtc)
        {
            if (restartUtc > nowUtc && restartUtc - nowUtc <= WarningLeadTime)
                _warnedRestartUtc = restartUtc;
        }

        /// <summary>
        /// True once the restart warning has gone out until the automated restart window closes, or while a planned restart is booting players.
        /// </summary>
        public bool IsNearRestart(DateTime nowUtc) =>
            IsRestarting || (_warnedRestartUtc != DateTime.MinValue && nowUtc < _warnedRestartUtc + AutomatedRestartWindow);

        public void BootAllPlayers(string message)
        {
            _isRestarting = true;
            _statusEffectSession.SaveTogglesForRestart();

            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                ExportSingleCharacter(player);
                BootPC(player, message);
            }
        }
    }
}
