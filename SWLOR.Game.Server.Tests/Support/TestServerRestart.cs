#nullable enable
using SWLOR.Game.Server.Domain.Gameplay;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The planned restart as the droid despawn part sees it: a flag the test sets, with no players to boot. The real
/// <see cref="ServerRestartService"/> is covered by <c>ServerRestartServiceTests</c>.
/// </summary>
public sealed class TestServerRestart : IServerRestartService
{
    public bool IsRestarting { get; set; }

    public void BootAllPlayers(string message) => IsRestarting = true;
}
