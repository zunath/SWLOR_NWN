using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SpaceService;

namespace SWLOR.Game.Server.Service
{
    public static partial class Space
    {
        internal static void StartAbilityWeaponRecast(uint ship, ShipStatus status, int slot,
            ShipStatus.ShipStatusModule module, ShipModuleDetail detail)
        {
            var start = DateTime.UtcNow;
            var seconds = detail.CalculateRecastAction(ship, status, module.ModuleBonus);
            module.StartRecast(start, start.AddSeconds(seconds));
            if (GetIsPC(ship))
            {
                SaveShipStatus(ship, status);
                RefreshSlotVisuals(ship, status, slot);
            }
        }

        /// <summary>Pairs fitted high, mid and low modules with their slot number and independent feat and recast slots.</summary>
        private static IEnumerable<(int SlotNumber, ShipModuleFeat Feat, ShipStatus.ShipStatusModule Module)> ModuleRecastSlots(ShipStatus status)
        {
            foreach (var (slot, module) in status.HighPowerModules)
                yield return (GetFeatSlotNumber(HighSlotToFeat(slot)), ShipModuleFeats[HighSlotToFeat(slot)], module);
            foreach (var (slot, module) in status.MidPowerModules)
                yield return (GetFeatSlotNumber(MidSlotToFeat(slot)), ShipModuleFeats[MidSlotToFeat(slot)], module);
            foreach (var (slot, module) in status.LowPowerModules)
                yield return (GetFeatSlotNumber(LowSlotToFeat(slot)), ShipModuleFeats[LowSlotToFeat(slot)], module);
        }

        /// <summary>
        /// Publishes a timed active module; older records retain their deadline and infer their original start.
        /// A toggle that is on sweeps over its lit icon when that art exists.
        /// </summary>
        private static void ApplyShipModuleRecast(uint player, int slotNumber, ShipModuleFeat feat, ShipStatus.ShipStatusModule module, ShipStatus status)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player) ||
                feat.RecastGroup == RecastGroup.Invalid || module.RecastTime <= DateTime.UtcNow ||
                !_shipModules.TryGetValue(module.ItemTag, out var detail) ||
                detail.CalculateRecastAction == null) return;
            var startedAt = module.RecastStartedAt;
            if (startedAt == default || startedAt >= module.RecastTime)
            {
                // Older fitted records have only the deadline. Estimate elapsed progress without restarting their timer.
                var seconds = detail.CalculateRecastAction(player, status, module.ModuleBonus);
                startedAt = module.RecastTime.AddSeconds(-Math.Max(0.1, seconds));
            }
            Recast.ApplyRecastDelay(player, feat.RecastGroup, startedAt, module.RecastTime, feat.TextureName,
                GetShipModuleIconTexture(status, slotNumber, detail));
        }

        /// <summary>Replaces stale slot displays with fitted artwork and resumes unexpired hardware cooldowns.</summary>
        public static void RestoreShipModuleRecasts(uint player)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player)) return;
            var status = GetShipStatus(player);
            ClearShipModuleRecasts(player);
            if (status == null) return;
            foreach (var (slotNumber, feat, module) in ModuleRecastSlots(status))
            {
                if (_shipModules.TryGetValue(module.ItemTag, out var detail))
                    SetTextureOverride(feat.TextureName, GetShipModuleIconTexture(status, slotNumber, detail), player);
                ApplyShipModuleRecast(player, slotNumber, feat, module, status);
            }
        }

        /// <summary>Clears ship-slot timers and texture overrides while preserving regular ability recasts.</summary>
        private static void ClearShipModuleRecasts(uint player, Player dbPlayer = null)
        {
            dbPlayer ??= DB.Get<Player>(GetObjectUUID(player));
            foreach (var feat in ShipModuleFeats.Values.Where(x => x.RecastGroup != RecastGroup.Invalid))
            {
                AbilityCooldownVisual.ClearRecastDelay(player, feat.RecastGroup);
                SetTextureOverride(feat.TextureName, string.Empty, player);
                dbPlayer.RecastTimes?.Remove(feat.RecastGroup);
            }
            DB.Set(dbPlayer);
        }
    }
}
