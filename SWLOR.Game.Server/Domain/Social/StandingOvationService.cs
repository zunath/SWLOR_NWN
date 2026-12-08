using System.Collections.Generic;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// Standing Ovation's cooldown by player: the table and the method that writes it used to be static on the Inspired status
    /// effect and moved here unchanged. A hot reload carries the table, so a reload does not reset anyone's cooldown.
    /// </summary>
    public class StandingOvationService : IStandingOvationService
    {
        // Standing Ovation's ten-minute cooldown is kept by player, so rebuilding or re-banking Inspired does not reset it.
        [ReloadState(ReloadStateKind.Carried)]
        [ReloadCarriedFrom("SWLOR.Game.Server.Feature.StatusEffectDefinition.InspiredStatusEffect")]
        private readonly Dictionary<string, DateTime> _lastOvationByPlayer = new();

        public DateTime? GetLastOvation(string playerId)
        {
            return _lastOvationByPlayer.TryGetValue(playerId, out var lastProc) ? lastProc : null;
        }

        public void RememberOvation(string playerId, DateTime now)
        {
            var expired = new List<string>();
            foreach (var (id, proc) in _lastOvationByPlayer)
            {
                if ((now - proc).TotalSeconds >= PerformanceAudienceRules.StandingOvationCooldownSeconds)
                    expired.Add(id);
            }

            foreach (var id in expired)
                _lastOvationByPlayer.Remove(id);

            _lastOvationByPlayer[playerId] = now;
        }
    }
}
