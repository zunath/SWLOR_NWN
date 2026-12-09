using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.World;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The launch of a player ship from its computer (a part of <c>Space</c>): the permission and destination checks, the pending
    /// launch that reserves the ship until the pilot arrives in the space area (then enters space mode) or the jump expires, the
    /// ship's saved position on arrival, the target cleared when a creature leaves an area, the ship clone left at logout and the
    /// emergency exit that tows an empty ship back to its dock. It owns the carried pending launches and puts their polls back
    /// after a hot reload. The pilot registries, the space mode check and the ship rules come from the stay part (<c>ISpaceService</c>); the current
    /// target from the target part, entering space from the entry part and the ship clone from the exit part.
    /// </summary>
    public class SpaceLaunchService : ISpaceLaunchService, IReloadStateAdopter
    {
        [ReloadState(ReloadStateKind.Carried)]
        [ReloadCarriedFrom("SWLOR.Game.Server.Domain.Space.SpaceService")]
        private readonly Dictionary<uint, PendingShipLaunch> _pendingShipLaunches = new();

        private readonly IAreaService _area;
        private readonly IDBService _db;
        private readonly ISpaceEntryService _entry;
        private readonly ISpaceExitService _exit;
        private readonly IPropertyService _property;
        private readonly ISpaceService _space;
        private readonly ISpaceTargetService _target;

        public SpaceLaunchService(
            IAreaService area,
            IDBService db,
            IPropertyService property,
            ISpaceService space,
            ISpaceEntryService entry,
            ISpaceExitService exit,
            ISpaceTargetService target)
        {
            _area = area;
            _db = db;
            _property = property;
            _space = space;
            _entry = entry;
            _exit = exit;
            _target = target;
        }

        [PlayerSession(PlayerReload.LogoutOnly,
            "Leaves the ship clone at logout; the players in space and the clones are carried.")]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public void ExitServer()
        {
            var player = GetExitingObject();
            _pendingShipLaunches.Remove(player);
            if (!_space.IsPlayerInSpaceMode(player))
                return;

            _exit.CloneShip(player);

            if (_space.PlayersInSpace.Contains(player))
                _space.PlayersInSpace.Remove(player);
        }

        /// <summary>
        /// When a player enters a space area, update the property's space position.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public void UpdateSpacePosition()
        {
            var player = GetEnteringObject();
            TryCompleteShipLaunch(player);
            UpdateSpacePosition(player);
        }

        /// <summary>Persists the actual ship position after launch completion or a later area change.</summary>
        private void UpdateSpacePosition(uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player)) return;
            if (!_space.IsPlayerInSpaceMode(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var dbShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);
            var dbProperty = _db.Get<WorldProperty>(dbShip.PropertyId);
            var position = GetPosition(player);
            var areaResref = GetResRef(GetArea(player));
            var orientation = GetFacing(player);

            dbProperty.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation
            {
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                Orientation = orientation,
                AreaResref = areaResref
            };

            _db.Set(dbProperty);
        }

        /// <summary>
        /// When a creature leaves an area, their current target is cleared.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaExit)]
        public void ClearTargetOnAreaExit()
        {
            var player = GetExitingObject();
            if (GetIsDM(player)) return;

            if (_pendingShipLaunches.TryGetValue(player, out var launch) &&
                OBJECT_SELF == GetAreaFromLocation(launch.PilotLocation))
                launch.HasDeparted = true;

            _target.ClearCurrentTarget(player);
        }

        /// <summary>
        /// When the ship computer is used, check the user's permissions.
        /// If player has permission and the ship isn't currently being controlled by another player,
        /// send the player into space mode.
        /// </summary>
        [NWNEventHandler(ScriptName.OnShipComputer)]
        public void UseShipComputer()
        {
            var area = GetArea(OBJECT_SELF);
            var player = GetLastUsedBy();
            if (_space.IsPlayerInSpaceMode(player))
                return;

            // A second click may replace a canceled jump while still inside. Once the
            // area transition starts, keep the original request and return location.
            if (_pendingShipLaunches.TryGetValue(player, out var previousLaunch))
            {
                if (previousLaunch.HasDeparted || GetArea(player) != GetAreaFromLocation(previousLaunch.PilotLocation))
                    return;
                _pendingShipLaunches.Remove(player);
            }

            var playerId = GetObjectUUID(player);
            var propertyId = _property.GetPropertyId(area);
            var permissionQuery = new DBQuery<WorldPropertyPermission>()
                .AddFieldSearch(nameof(WorldPropertyPermission.PropertyId), propertyId, false)
                .AddFieldSearch(nameof(WorldPropertyPermission.PlayerId), playerId, false);
            var permission = _db.Search(permissionQuery).FirstOrDefault();

            if (permission == null || !permission.Permissions[PropertyPermissionType.PilotShip])
            {
                SendMessageToPC(player, ColorToken.Red("You do not have permission to pilot this starship."));
                return;
            }

            var shipQuery = new DBQuery<PlayerShip>()
                .AddFieldSearch(nameof(PlayerShip.PropertyId), propertyId, false);
            var dbShip = _db.Search(shipQuery).FirstOrDefault();

            if (dbShip == null)
            {
                SendMessageToPC(player, ColorToken.Red("ERROR: Could not locate ship. Notify an admin."));
                return;
            }

            if ((_space.ShipClones.ContainsKey(dbShip.Id) && !GetIsObjectValid(_space.ShipClones[dbShip.Id])) ||
                _pendingShipLaunches.Values.Any(launch => launch.ShipId == dbShip.Id))
            {
                SendMessageToPC(player, ColorToken.Red("This ship's controls are in use."));
                return;
            }

            if (!_space.CanPlayerUseShip(player, dbShip.Status))
            {
                SendMessageToPC(player, ColorToken.Red("You do not have the ability to pilot this ship."));
                return;
            }

            var dbProperty = _db.Get<WorldProperty>(propertyId);

            // The existence of a current location means the ship is currently in space.
            // Warp the player to the ship's location.
            // Otherwise the player is docked. Warp the player to the space location of this dock.
            if (dbProperty == null ||
                (!dbProperty.Positions.TryGetValue(PropertyLocationType.CurrentPosition, out var propertyLocation) &&
                 !dbProperty.Positions.TryGetValue(PropertyLocationType.SpacePosition, out propertyLocation)) ||
                propertyLocation == null || string.IsNullOrWhiteSpace(propertyLocation.AreaResref))
            {
                SendMessageToPC(player, ColorToken.Red("Unable to locate this starship's space destination. Notify an admin."));
                Log.WriteStructured(LogGroup.Space, "Ship launch destination missing: PlayerId={PlayerId} ShipId={ShipId} PropertyId={PropertyId}", playerId, dbShip.Id, propertyId);
                return;
            }

            var spaceArea = _area.GetAreaByResref(propertyLocation.AreaResref);
            if (!GetIsObjectValid(spaceArea) || spaceArea == area)
            {
                SendMessageToPC(player, ColorToken.Red("This starship's space destination is unavailable. Notify an admin."));
                Log.WriteStructured(LogGroup.Space, "Ship launch area unavailable: PlayerId={PlayerId} ShipId={ShipId} AreaResref={AreaResref}", playerId, dbShip.Id, propertyLocation.AreaResref);
                return;
            }

            var spacePosition = Vector3(propertyLocation.X, propertyLocation.Y, propertyLocation.Z);
            var location = Location(spaceArea, spacePosition, propertyLocation.Orientation);

            var launch = new PendingShipLaunch
            {
                PlayerId = playerId,
                ShipId = dbShip.Id,
                SpaceArea = spaceArea,
                PilotLocation = GetLocation(player),
                ExpiresAt = DateTime.UtcNow.AddSeconds(30)
            };
            _pendingShipLaunches[player] = launch;
            Scheduler.Schedule(() => CheckShipLaunch(player, launch), TimeSpan.FromMilliseconds(100));

            // Only movement belongs in the action queue. Area entry and the scheduler
            // complete the launch independently of client input and area-load timing.
            AssignCommand(player, () =>
            {
                ClearAllActions();
                ActionJumpToLocation(location);
            });
        }

        /// <summary>
        /// After a hot reload has carried the pending ship launches (<see cref="IReloadStateAdopter"/>): each launch's poll, a closure
        /// the reload dropped, starts again, so a pilot whose jump is under way still enters space mode on arrival (the area-enter
        /// completion reads the same carried launch), and a jump that never starts still expires.
        /// </summary>
        public void OnCarriedStateAdopted()
        {
            foreach (var (player, launch) in _pendingShipLaunches.ToList())
                ScheduleShipLaunchCheck(player, launch);
        }

        /// <summary>The next poll of a pending launch, 100 ms from now; on its own so a unit test can answer it.</summary>
        protected virtual void ScheduleShipLaunchCheck(uint player, PendingShipLaunch launch)
        {
            Scheduler.Schedule(() => CheckShipLaunch(player, launch), TimeSpan.FromMilliseconds(100));
        }

        /// <summary>Commits ship state only after the player reaches the requested destination area.</summary>
        private bool TryCompleteShipLaunch(uint player)
        {
            if (!_pendingShipLaunches.TryGetValue(player, out var launch) || GetArea(player) != launch.SpaceArea)
                return false;

            _pendingShipLaunches.Remove(player);
            if (GetObjectUUID(player) != launch.PlayerId || _space.IsPlayerInSpaceMode(player) || GetIsDead(player))
                return false;

            SetLocalLocation(player, "SPACE_INSTANCE_LOCATION", launch.PilotLocation);
            SetLocalBool(player, "SPACE_INSTANCE_LOCATION_SET", true);
            _entry.EnterSpaceMode(player, launch.ShipId, launch.PilotLocation);
            return true;
        }

        /// <summary>Polls independently of creature actions, preserving loading requests and expiring unstarted jumps.</summary>
        private void CheckShipLaunch(uint player, PendingShipLaunch launch)
        {
            // A canceled request may have been replaced by a later click on the controls.
            if (!_pendingShipLaunches.TryGetValue(player, out var current) || current != launch)
                return;

            if (!GetIsObjectValid(player) || GetObjectUUID(player) != launch.PlayerId ||
                GetIsDead(player) || !GetIsObjectValid(launch.SpaceArea))
            {
                _pendingShipLaunches.Remove(player);
                return;
            }

            if (TryCompleteShipLaunch(player))
            {
                UpdateSpacePosition(player);
                return;
            }

            var area = GetArea(player);
            var interior = GetAreaFromLocation(launch.PilotLocation);
            if (GetIsObjectValid(area) && area != interior && area != launch.SpaceArea)
            {
                _pendingShipLaunches.Remove(player);
                return;
            }

            // Cancel an unstarted jump after a bounded wait. A player already loading
            // the new area keeps their reservation until arrival, death, or disconnect.
            if (!launch.HasDeparted && area == interior && DateTime.UtcNow >= launch.ExpiresAt)
            {
                _pendingShipLaunches.Remove(player);
                SendMessageToPC(player, ColorToken.Red("Unable to reach this starship's space destination. Please try again or notify an admin."));
                Log.WriteStructured(LogGroup.Space, "Ship launch did not arrive: PlayerId={PlayerId} ShipId={ShipId} AreaResref={AreaResref}",
                    launch.PlayerId, launch.ShipId, GetResRef(launch.SpaceArea));
                return;
            }

            Scheduler.Schedule(() => CheckShipLaunch(player, launch), TimeSpan.FromMilliseconds(100));
        }

        /// <summary>
        /// Performs an emergency exit on a ship.
        /// This will send the ship back to the last place it docked if there are no players in the property
        /// and no one is currently piloting the ship.
        /// </summary>
        /// <param name="instance">The area instance</param>
        public void PerformEmergencyExit(uint instance)
        {
            var propertyId = _property.GetPropertyId(instance);
            var shipQuery = new DBQuery<PlayerShip>()
                .AddFieldSearch(nameof(PlayerShip.PropertyId), propertyId, false);
            var dbShip = _db.Search(shipQuery).FirstOrDefault();

            if (dbShip == null)
                return;

            var playerCount = AreaPlugin.GetNumberOfPlayersInArea(instance);
            var shipClone = _space.ShipClones.ContainsKey(dbShip.Id)
                ? _space.ShipClones[dbShip.Id]
                : OBJECT_INVALID;
            var isPiloted = !GetIsObjectValid(shipClone) ||
                            _pendingShipLaunches.Values.Any(launch => launch.ShipId == dbShip.Id);

            // Other players are in the instance or someone is piloting the ship.
            // No need to send the ship back to the dock.
            if (playerCount > 1 || isPiloted)
                return;

            // No one's in the ship and it's lost in space. Let's send it back to the last dock
            // and apply penalties.
            var dbProperty = _db.Get<WorldProperty>(propertyId);

            if (dbProperty.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
            {
                dbProperty.Positions.Remove(PropertyLocationType.CurrentPosition);

                dbShip.Status.Shield = 0;
                dbShip.Status.Hull = 1;

                _db.Set(dbProperty);
                _db.Set(dbShip);
            }

            if (_space.ShipClones.ContainsKey(dbShip.Id))
            {
                _space.ShipClones.Remove(dbShip.Id);
            }

            DestroyObject(shipClone);
        }

        /// <summary>Forgets a player's pending launch (a pilot who dies before the jump lands), so the arrival does not enter space mode.</summary>
        public void ForgetPendingLaunch(uint player) => _pendingShipLaunches.Remove(player);
    }
}
