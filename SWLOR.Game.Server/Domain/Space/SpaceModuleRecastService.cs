using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The recast timers and slot artwork of a pilot's fitted ship modules (a part of <c>Space</c>): a timed module's deadline on
    /// the hot bar, the fitted artwork and the unexpired cooldowns put back when a pilot enters space, and both cleared when a
    /// pilot leaves. The ship status, the slot arithmetic, the feats and the module catalog come from the stay part
    /// (<c>ISpaceService</c>).
    /// </summary>
    public class SpaceModuleRecastService : ISpaceModuleRecastService
    {
        private readonly IAbilityCooldownVisualService _abilityCooldownVisual;
        private readonly IDBService _db;
        private readonly IRecastService _recast;
        private readonly ISpaceService _space;

        public SpaceModuleRecastService(
            IAbilityCooldownVisualService abilityCooldownVisual,
            IDBService db,
            IRecastService recast,
            ISpaceService space)
        {
            _abilityCooldownVisual = abilityCooldownVisual;
            _db = db;
            _recast = recast;
            _space = space;
        }

        /// <summary>Pairs fitted high and low modules with their independent feat and recast slots.</summary>
        private IEnumerable<(ShipModuleFeat Feat, ShipStatus.ShipStatusModule Module)> ModuleRecastSlots(ShipStatus status)
        {
            foreach (var (slot, module) in status.HighPowerModules)
                yield return (_space.ShipModuleFeats[_space.HighSlotToFeat(slot)], module);
            foreach (var (slot, module) in status.LowPowerModules)
                yield return (_space.ShipModuleFeats[_space.LowSlotToFeat(slot)], module);
        }

        /// <summary>Publishes a timed active module; older records retain their deadline and infer their original start.</summary>
        public void ApplyShipModuleRecast(uint player, ShipModuleFeat feat, ShipStatus.ShipStatusModule module, ShipStatus status)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player) ||
                module.RecastTime <= DateTime.UtcNow || !_space.TryGetShipModuleDetail(module.ItemTag, out var detail) ||
                detail.CalculateRecastAction == null) return;
            var startedAt = module.RecastStartedAt;
            if (startedAt == default || startedAt >= module.RecastTime)
            {
                // Older fitted records have only the deadline. Estimate elapsed progress without restarting their timer.
                var seconds = detail.CalculateRecastAction(player, status, module.ModuleBonus);
                startedAt = module.RecastTime.AddSeconds(-Math.Max(0.1, seconds));
            }
            _recast.ApplyRecastDelay(player, feat.RecastGroup, startedAt, module.RecastTime, feat.TextureName, detail.Texture);
        }

        /// <summary>Replaces stale slot displays with fitted artwork and resumes unexpired hardware cooldowns.</summary>
        public void RestoreShipModuleRecasts(uint player)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player)) return;
            var status = _space.GetShipStatus(player);
            ClearShipModuleRecasts(player);
            if (status == null) return;
            foreach (var (feat, module) in ModuleRecastSlots(status))
            {
                if (_space.TryGetShipModuleDetail(module.ItemTag, out var detail)) SetTextureOverride(feat.TextureName, detail.Texture, player);
                ApplyShipModuleRecast(player, feat, module, status);
            }
        }

        /// <summary>Clears ship-slot timers and texture overrides while preserving regular ability recasts.</summary>
        public void ClearShipModuleRecasts(uint player, Player dbPlayer = null)
        {
            dbPlayer ??= _db.Get<Player>(GetObjectUUID(player));
            foreach (var feat in _space.ShipModuleFeats.Values.Where(x => x.RecastGroup != RecastGroup.Invalid))
            {
                _abilityCooldownVisual.ClearRecastDelay(player, feat.RecastGroup);
                SetTextureOverride(feat.TextureName, string.Empty, player);
                dbPlayer.RecastTimes?.Remove(feat.RecastGroup);
            }
            _db.Set(dbPlayer);
        }
    }
}
