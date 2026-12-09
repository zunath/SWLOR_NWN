using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The NPC ships' combat AI (a part of <c>Space</c>): a repeating tick, scheduled by its own <c>mod_cache_bef</c> handler, runs
    /// every NPC ship in the stay part's registry (<c>ISpaceService.NpcShips</c>) once a second. A ship recovers shield and
    /// capacitor, picks its highest enmity target, starts the combat leash when it strays, fires the repair and offensive modules
    /// it can use and closes to its shortest weapon's range or keeps its distance. The ship status and the ship registry come from the
    /// stay part (<c>ISpaceService</c>) and the target a ship picks is set through the target part.
    /// </summary>
    public class SpaceNpcAIService : ISpaceNpcAIService
    {
        private const float NPCShipKeepDistance = 15f;

        private readonly IEnmityService _enmity;
        private readonly ICombatLeash _leash;
        private readonly ISpaceService _space;
        private readonly ISpaceTargetService _target;

        public SpaceNpcAIService(IEnmityService enmity, ICombatLeash leash, ISpaceService space, ISpaceTargetService target)
        {
            _enmity = enmity;
            _leash = leash;
            _space = space;
            _target = target;
        }

        /// <summary>
        /// When the module caches its data, schedules the NPC ship AI every second. A hot reload reruns it, and each build
        /// schedules its own tick.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void ScheduleSpaceNpcAI()
        {
            Scheduler.ScheduleRepeating(ProcessSpaceNPCAI, TimeSpan.FromSeconds(1));
        }

        /// <summary>
        /// Every second, run through all known spaceship NPCs and process their AI.
        /// </summary>
        private void ProcessSpaceNPCAI()
        {
            var now = DateTime.UtcNow;

            // Ships destroyed or killed without their death event firing must stop acting.
            var defunctShips = _space.NpcShips.Keys
                .Where(creature => !GetIsObjectValid(creature) || GetIsDead(creature))
                .ToList();
            foreach (var creature in defunctShips)
            {
                _space.NpcShips.Remove(creature);
            }

            foreach (var (creature, shipStatus) in _space.NpcShips)
            {
                if (CreatureAIRules.IsLeashEvading(creature))
                    continue;

                _space.ApplyAutoShipRecovery(creature, shipStatus);

                // Determine target
                var target = _enmity.GetHighestEnmityTarget(creature);
                if (!GetIsObjectValid(target)) continue;

                // Ships follow the same combat leash as ground enemies.
                if (_leash.TryStartCombatLeashEvade(creature, target))
                    continue;

                // Determine which modules are available.
                var highModules = shipStatus.HighPowerModules.Where(x =>
                {
                    var shipModuleDetail = _space.GetShipModuleDetailByItemTag(x.Value.ItemTag);
                    var requiredCapacitor = shipModuleDetail.CalculateCapacitorAction?.Invoke(creature, shipStatus, 0) ?? 0;

                    return x.Value.RecastTime <= now &&
                           shipStatus.Capacitor >= requiredCapacitor &&
                           shipStatus.GlobalRecast <= now;
                })
                    .Select(s => new Tuple<FeatType, ShipStatus.ShipStatusModule>(ShipModuleSlotFeats.High(s.Key), s.Value));

                var lowModules = shipStatus.LowPowerModules.Where(x =>
                {
                    var shipModuleDetail = _space.GetShipModuleDetailByItemTag(x.Value.ItemTag);
                    var requiredCapacitor = shipModuleDetail.CalculateCapacitorAction?.Invoke(creature, shipStatus, 0) ?? 0;

                    return x.Value.RecastTime <= now &&
                           shipStatus.Capacitor >= requiredCapacitor &&
                           shipStatus.GlobalRecast <= now;
                })
                    .Select(s => new Tuple<FeatType, ShipStatus.ShipStatusModule>(ShipModuleSlotFeats.Low(s.Key), s.Value));

                var availableModules = highModules.Concat(lowModules).ToList();
                var targetShipStatus = _space.GetShipStatus(target);
                var distance = GetDistanceBetween(creature, target);

                // Engage at the range of the shortest weapon that can hit this target so every such weapon gets used.
                var engagementDistance = shipStatus.HighPowerModules.Values
                    .Concat(shipStatus.LowPowerModules.Values)
                    .Where(x => CanNPCFireShipModule(creature, shipStatus, target, targetShipStatus, x))
                    .Select(x => GetShipModuleMaxDistance(creature, shipStatus, target, targetShipStatus, x))
                    .DefaultIfEmpty(0f)
                    .Min();
                var holdDistance = engagementDistance > 0f
                    ? Math.Min(NPCShipKeepDistance, engagementDistance * 0.75f)
                    : NPCShipKeepDistance;

                // Determine which module(s) to activate
                _target.SetCurrentTarget(creature, target);
                var featsToUse = new List<FeatType>();
                foreach (var (feat, shipModule) in availableModules)
                {
                    var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    var useModule = false;
                    if (shipModuleDetail.Type == ShipModuleType.ShieldRepairer ||
                             shipModuleDetail.Type == ShipModuleType.BulwarkShieldGenerator)
                    {
                        var shieldPointsLost = shipStatus.MaxShield - shipStatus.Shield;
                        if (shieldPointsLost >= shipStatus.MaxShield * 0.75)
                        {
                            useModule = true;
                        }
                    }
                    else if(shipModuleDetail.Type == ShipModuleType.HullRepairer ||
                             shipModuleDetail.Type == ShipModuleType.RepairFieldGenerator)
                    {
                        var hullPointsLost = shipStatus.MaxHull - shipStatus.Hull;
                        if (hullPointsLost >= shipStatus.MaxHull * 0.75)
                        {
                            useModule = true;
                        }
                    }
                    else if (_space.IsOffensiveShipModule(shipModuleDetail.Type))
                    {
                        var maxDistance = GetShipModuleMaxDistance(creature, shipStatus, target, targetShipStatus, shipModule);
                        // Self-centered weapons hit enemies around the firing ship rather than the selected target.
                        useModule = CanNPCFireShipModule(creature, shipStatus, target, targetShipStatus, shipModule) &&
                                    (shipModuleDetail.CanTargetSelf
                                        ? HasEnemyShipWithin(creature, maxDistance)
                                        : distance <= maxDistance);
                    }

                    if (useModule)
                    {
                        featsToUse.Add(feat);
                    }
                }

                // Fire from the current position first, then close in when beyond weapon range or keep distance.
                AssignCommand(creature, () =>
                {
                    ClearAllActions();
                    foreach (var feat in featsToUse)
                    {
                        ActionUseFeat(feat, target);
                    }

                    if (engagementDistance > 0f && distance > engagementDistance)
                        ActionMoveToObject(target, true, holdDistance);
                    else
                        ActionMoveAwayFromObject(target, true, holdDistance);
                });
            }
        }

        private bool HasEnemyShipWithin(uint creature, float distance)
        {
            return ObjectSnapshot.InShape(Shape.Sphere, distance, GetLocation(creature), true, ObjectType.Creature)
                .Any(nearby => nearby != creature &&
                               GetIsObjectValid(nearby) &&
                               GetIsEnemy(nearby, creature) &&
                               _space.GetShipStatus(nearby) != null);
        }

        /// <summary>
        /// Whether an NPC ship's offensive module passes its target validation against the given target.
        /// </summary>
        private bool CanNPCFireShipModule(
            uint creature,
            ShipStatus shipStatus,
            uint target,
            ShipStatus targetShipStatus,
            ShipStatus.ShipStatusModule shipModule)
        {
            var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
            if (!_space.IsOffensiveShipModule(shipModuleDetail.Type) || targetShipStatus == null)
                return false;

            return string.IsNullOrWhiteSpace(shipModuleDetail.ModuleValidationAction?.Invoke(creature, shipStatus, target, targetShipStatus, shipModule.ModuleBonus));
        }

        private float GetShipModuleMaxDistance(
            uint activator,
            ShipStatus activatorShipStatus,
            uint target,
            ShipStatus targetShipStatus,
            ShipStatus.ShipStatusModule shipModule)
        {
            var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
            return shipModuleDetail.ModuleMaxDistanceAction == null
                ? 10f
                : shipModuleDetail.ModuleMaxDistanceAction(activator, activatorShipStatus, target, targetShipStatus, shipModule.ModuleBonus);
        }
    }
}
