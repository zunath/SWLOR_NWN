using System.Collections.Generic;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Service.PerkService
{
    /// <summary>
    /// A read-only copy of the perk levels in a player's saved record.
    /// </summary>
    internal sealed class PlayerPerkLevels
    {
        private readonly Dictionary<PerkType, int> _levels;

        public PlayerPerkLevels(Player player)
        {
            _levels = new Dictionary<PerkType, int>(player.Perks);
        }

        public int Get(PerkType perkType) => _levels.GetValueOrDefault(perkType);
    }
}
