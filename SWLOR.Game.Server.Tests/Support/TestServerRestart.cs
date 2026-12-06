#nullable enable
using SWLOR.Game.Server.Domain.Gameplay;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The planned restart as the droid despawn part sees it: a flag the test sets, with no players to boot. The real
/// <see cref="ServerRestartService"/> is covered by <c>ServerRestartServiceTests</c>.
/// </summary>
public sealed class TestServerRestart : IServerRestartService
{
    private DateTime _warnedRestartUtc = DateTime.MinValue;

    public bool IsRestarting { get; set; }

    public void BootAllPlayers(string message) => IsRestarting = true;

    public void RecordReminder(DateTime nowUtc, DateTime restartUtc)
    {
        if (restartUtc > nowUtc && restartUtc - nowUtc <= ServerRestartService.WarningLeadTime)
            _warnedRestartUtc = restartUtc;
    }

    public bool IsNearRestart(DateTime nowUtc) =>
        IsRestarting || (_warnedRestartUtc != DateTime.MinValue && nowUtc < _warnedRestartUtc + ServerRestartService.AutomatedRestartWindow);
}
