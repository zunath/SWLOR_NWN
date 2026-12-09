using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The activation of a fitted ship module (a part of <c>Space</c>): the feat event, the checks that refuse an activation
    /// (capacitor, recast, target type, range, the module's own check), then the fire step: the module's code, the module and
    /// global recast, the capacitor it costs and the saved ship status of a player activator and target. The ship status, the
    /// slot arithmetic come from the stay part (<c>ISpaceService</c>); the current target from the target part and the recast display
    /// from the recast part.
    /// </summary>
    public class SpaceModuleActivationService : ISpaceModuleActivationService
    {
        private readonly IDBService _db;
        private readonly IPerkService _perk;
        private readonly ISpaceService _space;
        private readonly ISpaceTargetService _target;
        private readonly ISpaceModuleRecastService _recast;

        public SpaceModuleActivationService(IDBService db, IPerkService perk, ISpaceService space, ISpaceTargetService target, ISpaceModuleRecastService recast)
        {
            _db = db;
            _perk = perk;
            _space = space;
            _target = target;
            _recast = recast;
        }

        /// <summary>
        /// When a ship module's feat is used, execute the currently equipped module's custom code.
        /// </summary>
        [NWNEventHandler(ScriptName.OnFeatUseBefore)]
        public void HandleShipModuleFeats()
        {
            var feat = (FeatType)Convert.ToInt32(EventsPlugin.GetEventData("FEAT_ID"));
            ActivateShipModule(OBJECT_SELF, feat);
        }

        /// <summary>Validates and activates the fitted module, then publishes its paid hardware deadline through the regular recast display.</summary>
        public void ActivateShipModule(uint activator, FeatType feat)
        {
            if (!_space.ShipModuleFeats.ContainsKey(feat)) return;
            var activatorShipStatus = _space.GetShipStatus(activator);
            if (activatorShipStatus == null) return;
            var slotNumber = _space.GetFeatSlotNumber(feat);
            ShipStatus.ShipStatusModule shipModule;

            // Slot numbers between 1-10 are high powered slots
            if (slotNumber <= 10)
            {
                shipModule = activatorShipStatus.HighPowerModules[slotNumber];
            }
            // Slot Numbers between 10-20 are low powered slots.
            else if (slotNumber <= 20)
            {
                shipModule = activatorShipStatus.LowPowerModules[slotNumber-10];
            }
            else
            {
                Log.Write(LogGroup.Error, $"Failed to locate matching ship module by its feat for player {GetName(activator)}");
                SendMessageToPC(activator, "Unable to use that module.");
                return;
            }

            // Found the ship module. Run validation checks.
            var shipModuleDetails = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);

            // Check capacitor requirements
            var requiredCapacitor = shipModuleDetails.CalculateCapacitorAction?.Invoke(activator, activatorShipStatus, shipModule.ModuleBonus) ?? 0;

            // Perk bonuses
            var capacitorReduction = 1.0f - _perk.GetPerkLevel(activator, PerkType.EnergyManagement) * 0.2f;
            requiredCapacitor = (int)(requiredCapacitor * capacitorReduction);

            if (activatorShipStatus.Capacitor < requiredCapacitor)
            {
                SendMessageToPC(activator, $"Your ship does not have enough capacitor to use that module. (Required: {requiredCapacitor})");
                return;
            }

            // Check recast requirements
            var now = DateTime.UtcNow;
            if (shipModule.RecastTime > now)
            {
                SendMessageToPC(activator, "That module is not ready.");
                return;
            }

            // Check global recast requirements
            if (_space.GetShipStatus(activator).GlobalRecast > now)
            {
                return;
            }

            var (target, targetShipStatus) = _target.GetCurrentTarget(activator);
            // Modules that act on their user's own ship treat a target they cannot act on as no target.
            if (shipModuleDetails.FallsBackToOwnShip &&
                GetIsObjectValid(target) &&
                (targetShipStatus == null ||
                 shipModuleDetails.ValidTargetTypes.Count > 0 && !shipModuleDetails.ValidTargetTypes.Contains(GetObjectType(target))))
            {
                target = OBJECT_INVALID;
                targetShipStatus = null;
            }

            // Check for valid object type if the ship module requires it.
            if (shipModuleDetails.ValidTargetTypes.Count > 0 &&
                !shipModuleDetails.ValidTargetTypes.Contains(GetObjectType(target)) &&
                !(shipModuleDetails.CanTargetSelf && !GetIsObjectValid(target)))
            {
                SendMessageToPC(activator, "This module cannot be used on that target type.");
                return;
            }

            // Check for a selected target that doesn't have a ship status.
            if (GetObjectType(target) != ObjectType.Placeable && targetShipStatus == null && !shipModuleDetails.CanTargetSelf)
            {
                SendMessageToPC(activator, "Invalid target.");
                return;
            }

            // Check to ensure activator is within maximum distance.
            var maxDistance = shipModuleDetails.ModuleMaxDistanceAction == null ? 10f : shipModuleDetails.ModuleMaxDistanceAction(activator, activatorShipStatus, target, targetShipStatus, shipModule.ModuleBonus);
            var targetIsEnemy = GetIsObjectValid(target) && GetIsEnemy(target, activator);
            if (GetIsPC(activator) &&
                shipModuleDetails.RequiresTargetInRange(targetIsEnemy) &&
                GetDistanceBetween(activator, target) > maxDistance)
            {
                SendMessageToPC(activator, $"Target is too far away. Maximum distance: {maxDistance} meters.");
                return;
            }

            if (!GetIsPC(activator) &&
                _space.IsOffensiveShipModule(shipModuleDetails.Type) &&
                !shipModuleDetails.CanTargetSelf &&
                GetDistanceBetween(activator, target) > maxDistance)
            {
                return;
            }

            // Run any custom validation specific to the ship module.
            if (shipModuleDetails.ModuleValidationAction != null)
            {
                var result = shipModuleDetails.ModuleValidationAction(activator, activatorShipStatus, target, targetShipStatus, shipModule.ModuleBonus);
                if (!string.IsNullOrWhiteSpace(result))
                {
                    SendMessageToPC(activator, result);
                    return;
                }
            }

            FireShipModule(activator, activatorShipStatus, feat, shipModule, shipModuleDetails, target, targetShipStatus, requiredCapacitor, now);
        }

        /// <summary>
        /// Fires a module that passed its checks: runs the module's code, starts its recast and the global recast, takes the
        /// capacitor and saves the ship status of a player activator and a player target.
        /// </summary>
        private void FireShipModule(
            uint activator,
            ShipStatus activatorShipStatus,
            FeatType feat,
            ShipStatus.ShipStatusModule shipModule,
            ShipModuleDetail shipModuleDetails,
            uint target,
            ShipStatus targetShipStatus,
            int requiredCapacitor,
            DateTime now)
        {
            // Validation succeeded, run the module-specific code now.
            shipModuleDetails.ModuleActivatedAction?.Invoke(activator, activatorShipStatus, target, targetShipStatus, shipModule.ModuleBonus);

            // Update the recast and global recast timer.
            if (shipModuleDetails.CalculateRecastAction != null)
            {
                var recastSeconds = shipModuleDetails.CalculateRecastAction(activator, activatorShipStatus, shipModule.ModuleBonus);
                var recastTimer = now.AddSeconds(recastSeconds);
                shipModule.RecastStartedAt = now;
                shipModule.RecastTime = recastTimer;
                activatorShipStatus.GlobalRecast = now.AddSeconds(2f);
            }

            // Reduce capacitor
            if (requiredCapacitor > 0)
            {
                activatorShipStatus.Capacitor -= requiredCapacitor;
            }

            // Update changes for players. No need to update NPCs as they are already stored in memory cache.
            if (GetIsPC(activator))
            {
                var playerId = GetObjectUUID(activator);
                var dbPlayer = _db.Get<Player>(playerId);
                var dbShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);
                dbShip.Status = activatorShipStatus;

                _db.Set(dbShip);
                _recast.ApplyShipModuleRecast(activator, _space.ShipModuleFeats[feat], shipModule, activatorShipStatus);
                ExecuteScript("pc_target_upd", activator);
            }

            if (GetIsPC(target))
            {
                var playerId = GetObjectUUID(target);
                var dbPlayer = _db.Get<Player>(playerId);
                var dbShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);
                dbShip.Status = targetShipStatus;

                _db.Set(dbShip);
                ExecuteScript("pc_target_upd", target);
            }
        }
    }
}
