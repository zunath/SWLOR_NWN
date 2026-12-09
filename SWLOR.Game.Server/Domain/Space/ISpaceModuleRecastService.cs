using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The recast timers and slot artwork of a pilot's fitted ship modules, on the hot bar. A part of <c>Space</c>.
    /// </summary>
    public interface ISpaceModuleRecastService
    {
        /// <summary>Publishes a timed active module; older records retain their deadline and infer their original start.</summary>
        void ApplyShipModuleRecast(uint player, ShipModuleFeat feat, ShipStatus.ShipStatusModule module, ShipStatus status);

        /// <summary>Replaces stale slot displays with fitted artwork and resumes unexpired hardware cooldowns.</summary>
        void RestoreShipModuleRecasts(uint player);

        /// <summary>Clears ship-slot timers and texture overrides while preserving regular ability recasts.</summary>
        void ClearShipModuleRecasts(uint player, Player dbPlayer = null);
    }
}
