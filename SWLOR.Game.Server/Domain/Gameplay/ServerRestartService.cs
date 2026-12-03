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

        public bool IsRestarting => _isRestarting;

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
