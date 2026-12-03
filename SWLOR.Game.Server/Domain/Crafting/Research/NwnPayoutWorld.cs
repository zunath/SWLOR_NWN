using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Crafting.Research;

/// <summary>Pays Research Experiment XP through the live game: the player's state, saves and pending XP grant.</summary>
internal sealed class NwnPayoutWorld : IResearchPayoutWorld
{
    private readonly ICraftResearchExperimentService _craftResearchExperiment;
    private readonly ICraftSessionsService _craftSessions;
    private readonly IDBService _db;
    private readonly uint _player;

    public NwnPayoutWorld(ICraftResearchExperimentService craftResearchExperiment, ICraftSessionsService craftSessions, IDBService db, uint player)
    {
        _craftResearchExperiment = craftResearchExperiment;
        _craftSessions = craftSessions;
        _db = db;
        _player = player;
    }

    public bool CanReceiveXp() => !GetIsDead(_player) && GetCurrentHitPoints(_player) > 0;

    public int BaseXp(ResearchJob job) => _craftResearchExperiment.BaseXp(_player, job);

    public void SavePlayer(Player dbPlayer) => _db.Set(dbPlayer);

    public void SaveJob(ResearchJob job) => _db.Set(job);

    public void GrantPendingXp() => _craftSessions.GrantPendingXp(_player);
}
