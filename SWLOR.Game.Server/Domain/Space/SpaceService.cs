using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;
using Vector3 = System.Numerics.Vector3;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.Domain.Space
{
    public class SpaceService : ISpaceService, IReloadStateAdopter
    {
        public const int MaxRegisteredShips = 10;

        private readonly Dictionary<string, ShipDetail> _shipTypes = new();
        private readonly Dictionary<string, ShipModuleDetail> _shipModules = new();
        private readonly Dictionary<string, SpaceObjectDetail> _spaceObjects = new();

        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, ShipStatus> _shipNPCs = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, ShipStatus> _spaceObjectInstances = new();

        public Dictionary<FeatType, ShipModuleFeat> ShipModuleFeats { get; } = ShipModuleFeat.GetAll();

        /// <summary>The status of each NPC ship, by creature: the registry the spawn, death and leash handlers keep (the same instance).</summary>
        public Dictionary<uint, ShipStatus> NpcShips => _shipNPCs;

        private readonly HashSet<string> _shipItemResrefs = new();
        private readonly HashSet<string> _shipModuleItemTags = new();
        private readonly HashSet<AppearanceType> _shipAppearances = new();

        [ReloadState(ReloadStateKind.Carried)]
        private readonly Dictionary<string, uint> _shipClones = new();
        [ReloadState(ReloadStateKind.Carried)]
        private readonly Dictionary<uint, PendingShipLaunch> _pendingShipLaunches = new();

        [ReloadState(ReloadStateKind.Carried)]
        private readonly HashSet<uint> _playersInSpace = new();


        private readonly IAbilityAuraService _abilityAura;
        private readonly IAbilityCooldownVisualService _abilityCooldownVisual;
        private readonly IAreaService _area;
        private readonly IDBService _db;
        private readonly IEnmityChangeService _enmityChange;
        private readonly IGuiService _gui;
        private readonly IPropertyService _property;
        private readonly IRaceService _race;
        private readonly IRecastService _recast;
        private readonly ICreatureStatService _creatureStat;
        private readonly IStatusEffectService _statusEffect;
        private readonly ITintMapService _tintMap;

        public SpaceService(
            IAbilityAuraService abilityAura,
            IAbilityCooldownVisualService abilityCooldownVisual,
            IAreaService area,
            IDBService db,
            IEnmityChangeService enmityChange,
            IGuiService gui,
            IPropertyService property,
            IRaceService race,
            IRecastService recast,
            ICreatureStatService creatureStat,
            IStatusEffectService statusEffect,
            ITintMapService tintMap)
        {
            _abilityAura = abilityAura;
            _abilityCooldownVisual = abilityCooldownVisual;
            _area = area;
            _db = db;
            _enmityChange = enmityChange;
            _gui = gui;
            _property = property;
            _race = race;
            _recast = recast;
            _creatureStat = creatureStat;
            _statusEffect = statusEffect;
            _tintMap = tintMap;
        }

        /// <summary>
        /// When the module loads, cache all space data into memory.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void LoadSpaceSystem()
        {
            LoadShips();
            LoadShipModules();
            LoadShipEnemies();

            Console.WriteLine($"Loaded {_shipTypes.Count} ships.");
            Console.WriteLine($"Loaded {_shipModules.Count} ship modules.");
            Console.WriteLine($"Loaded {_spaceObjects.Count} space objects.");

            Scheduler.ScheduleRepeating(PlayerShipRecovery, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(100d));
        }

        [PlayerSession(PlayerReload.LoginOnly,
            "Takes a pilot out of space at login; the players in space and the ship clones are carried.")]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void EnterServer()
        {
            var player = GetEnteringObject();
            ReloadPlayerTlkStrings();
            WarpPlayerInsideShip(player);
        }

        [PlayerSession(PlayerReload.LogoutOnly,
            "Leaves the ship clone at logout; the players in space and the clones are carried.")]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public void ExitServer()
        {
            var player = GetExitingObject();
            _pendingShipLaunches.Remove(player);
            if (!IsPlayerInSpaceMode(player))
                return;

            CloneShip(player);

            if (_playersInSpace.Contains(player))
                _playersInSpace.Remove(player);
        }

        /// <summary>
        /// Loads all of the implementations of IShipListDefinition into the cache.
        /// </summary>
        private void LoadShips()
        {
            var types = GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IShipListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);

            foreach (var type in types)
            {
                var instance = (IShipListDefinition)Activator.CreateInstance(type);
                var ships = instance.BuildShips();

                foreach (var (shipType, shipDetail) in ships)
                {
                    _shipTypes.Add(shipType, shipDetail);
                    _shipAppearances.Add(shipDetail.Appearance);

                    if (!_shipItemResrefs.Contains(shipDetail.ItemResref))
                        _shipItemResrefs.Add(shipDetail.ItemResref);
                }
            }
        }

        /// <summary>
        /// Loads all of the implementations of IShipModuleListDefinition into the cache.
        /// </summary>
        private void LoadShipModules()
        {
            var types = GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IShipModuleListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);

            foreach (var type in types)
            {
                var instance = (IShipModuleListDefinition)Activator.CreateInstance(type);
                var shipModules = instance.BuildShipModules();

                foreach (var (moduleType, moduleDetail) in shipModules)
                {
                    // Give warning if ship module is active and short name is longer than GUI will allow.
                    if (moduleDetail.ShortName.Length > 14 &&
                        moduleDetail.Type != ShipModuleType.Passive)
                    {
                        Log.Write(LogGroup.Space, $"Ship module with short name {moduleDetail.ShortName} is longer than 14 characters. Short names should be no more than 14 characters so they display on the UI properly.", true);
                    }

                    _shipModules.Add(moduleType, moduleDetail);

                    if (!_shipModuleItemTags.Contains(moduleType))
                        _shipModuleItemTags.Add(moduleType);
                }
            }
        }

        /// <summary>
        /// Loads all of the implementations of ISpaceObjectListDefinition into the cache.
        /// </summary>
        private void LoadShipEnemies()
        {
            var types = GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(ISpaceObjectListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);

            foreach (var type in types)
            {
                var instance = (ISpaceObjectListDefinition)Activator.CreateInstance(type);
                var ships = instance.BuildSpaceObjects();

                foreach (var (creatureTag, enemy) in ships)
                {
                    _spaceObjects.Add(creatureTag, enemy);
                }
            }
        }

        /// <summary>
        /// Retrieves a ship's detail by type.
        /// </summary>
        /// <param name="itemTag">The item tag to search for.</param>
        /// <returns>A ship detail matching the type.</returns>
        public ShipDetail GetShipDetailByItemTag(string itemTag)
        {
            return _shipTypes[itemTag];
        }

        /// <summary>
        /// Retrieves a ship module's detail by type.
        /// </summary>
        /// <param name="itemTag">The item tag of the ship module to search for.</param>
        /// <returns>A ship module detail matching the type.</returns>
        public ShipModuleDetail GetShipModuleDetailByItemTag(string itemTag)
        {
            return _shipModules[itemTag];
        }

        /// <summary>
        /// Determines whether an item's tag is registered to a ship module.
        /// </summary>
        /// <param name="itemTag">The item tag of the ship to search for.</param>
        /// <returns>true if registered, false otherwise</returns>
        public bool IsRegisteredShip(string itemTag)
        {
            return _shipTypes.ContainsKey(itemTag);
        }

        /// <summary>
        /// Determines whether an item's tag is registered to a ship module.
        /// </summary>
        /// <param name="itemTag">The item tag of the ship module to search for.</param>
        /// <returns>true if registered, false otherwise</returns>
        public bool IsRegisteredShipModule(string itemTag)
        {
            return _shipModules.ContainsKey(itemTag);
        }

        /// <summary>
        /// Determines whether an item is a ship deed.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is a ship deed, false otherwise</returns>
        public bool IsItemShip(uint item)
        {
            var resref = GetResRef(item);
            return _shipItemResrefs.Contains(resref);
        }

        /// <summary>
        /// Determines whether an item is a ship module.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is a ship module, false otherwise</returns>
        public bool IsItemShipModule(uint item)
        {
            var tag = GetTag(item);
            return _shipModuleItemTags.Contains(tag);
        }

        /// <summary>
        /// Determines whether an item is starship ammo.
        /// </summary>
        public bool IsStarshipAmmo(uint item)
        {
            var resref = GetResRef(item);
            if (resref == "ship_missile" ||
                resref == "ship_fuelcapsule" ||
                resref == "proton_bomb" ||
                resref == "acm_ammo")
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// Sets a player's current target.
        /// </summary>
        /// <param name="creature">The creature whose target will be set.</param>
        /// <param name="target">The target to set.</param>
        public void SetCurrentTarget(uint creature, uint target)
        {
            // Set the VFX to the new target if creature is a player.
            if (GetIsObjectValid(target) &&
                GetIsPC(creature))
            {
                PlayerPlugin.ApplyLoopingVisualEffectToObject(creature, target, VisualEffect.Vfx_Target_Marker);
            }
            SetLocalObject(creature, "SPACE_TARGET", target);

            if(GetIsPC(creature) && !_gui.IsWindowOpen(creature, GuiWindowType.TargetStatus) && GetShipStatus(target) != null)
                _gui.TogglePlayerWindow(creature, GuiWindowType.TargetStatus);
        }

        /// <summary>
        /// Retrieves the currently selected target of a player. Returns OBJECT_INVALID if not set.
        /// </summary>
        /// <param name="player">The player whose target to retrieve.</param>
        /// <returns>The selected target or OBJECT_INVALID.</returns>
        public (uint, ShipStatus) GetCurrentTarget(uint player)
        {
            var target = GetLocalObject(player, "SPACE_TARGET");
            return (target, GetShipStatus(target));
        }

        /// <summary>
        /// Clears a creature's current target.
        /// </summary>
        /// <param name="creature">The creature whose target will be cleared.</param>
        public void ClearCurrentTarget(uint creature)
        {
            // Remove the VFX from the current target if it exists.
            var (target, _) = GetCurrentTarget(creature);
            if (GetIsObjectValid(target) &&
                GetIsPC(creature))
            {
                PlayerPlugin.ApplyLoopingVisualEffectToObject(creature, target, VisualEffect.None);
            }

            DeleteLocalObject(creature, "SPACE_TARGET");

            if(GetIsPC(creature) && _gui.IsWindowOpen(creature, GuiWindowType.TargetStatus))
                _gui.TogglePlayerWindow(creature, GuiWindowType.TargetStatus);
        }

        /// <summary>
        /// Handles swapping a player's target to the object they attempted to attack using NWN's combat system.
        /// </summary>
        [NWNEventHandler(ScriptName.OnInputAttackObjectBefore)]
        public void SelectTarget()
        {
            var player = OBJECT_SELF;

            if (!IsPlayerInSpaceMode(player)) return;
            EventsPlugin.SkipEvent();

            // Clicking enemies will cause this flag to be true (and we should proceed with target selection)
            // Being attacked by enemies will have this flag set to false (and we should exit without doing anything else)
            var clearAllActions = Convert.ToInt32(EventsPlugin.GetEventData("CLEAR_ALL_ACTIONS"));
            if (clearAllActions == 0) return;

            var target = StringToObject(EventsPlugin.GetEventData("TARGET"));
            var (currentTarget, _) = GetCurrentTarget(player);

            // Targeted the same object - remove it.
            if (currentTarget == target)
            {
                PlayerPlugin.PlaySound(player, ShipSound.TargetCancel, target);
                ClearCurrentTarget(player);
            }
            // Targeted something new. Remove existing target and pick the new one.
            else
            {
                ClearCurrentTarget(player);
                SetCurrentTarget(player, target);
                PlayerPlugin.PlaySound(player, ShipSound.TargetSelect, target);
            }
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
            if (!IsPlayerInSpaceMode(player)) return;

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

            ClearCurrentTarget(player);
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
            if (IsPlayerInSpaceMode(player))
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

            if ((_shipClones.ContainsKey(dbShip.Id) && !GetIsObjectValid(_shipClones[dbShip.Id])) ||
                _pendingShipLaunches.Values.Any(launch => launch.ShipId == dbShip.Id))
            {
                SendMessageToPC(player, ColorToken.Red("This ship's controls are in use."));
                return;
            }

            if (!CanPlayerUseShip(player, dbShip.Status))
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
            if (GetObjectUUID(player) != launch.PlayerId || IsPlayerInSpaceMode(player) || GetIsDead(player))
                return false;

            SetLocalLocation(player, "SPACE_INSTANCE_LOCATION", launch.PilotLocation);
            SetLocalBool(player, "SPACE_INSTANCE_LOCATION_SET", true);
            EnterSpaceMode(player, launch.ShipId, launch.PilotLocation);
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
        /// Retrieves the slot number (1-30) of the ship module feat.
        /// </summary>
        /// <param name="feat">The feat to check</param>
        /// <returns>The slot number (1-30) of the ship module feat.</returns>
        public int GetFeatSlotNumber(FeatType feat)
        {
            var slotNumber = (int)feat - (int)FeatType.ShipModule1 + 1;
            return slotNumber;
        }

        /// <summary>
        /// Retrieves the associated feat given a high slot number.
        /// Must be in the range of 1-10
        /// </summary>
        /// <param name="slot">The slot number. Range is 1-10</param>
        /// <returns>The feat associated with the high slot number</returns>
        public FeatType HighSlotToFeat(int slot)
        {
            return ShipModuleSlotFeats.High(slot);
        }

        /// <summary>
        /// Retrieves the associated feat given a low slot number.
        /// Must be in the range of 1-10
        /// </summary>
        /// <param name="slot">The slot number. Range is 1-10</param>
        /// <returns>The feat associated with the low slot number.</returns>
        public FeatType LowSlotToFeat(int slot)
        {
            return ShipModuleSlotFeats.Low(slot);
        }

        /// <summary>
        /// Converts a high slot feat to its slot number.
        /// </summary>
        /// <param name="feat">The feat to convert</param>
        /// <returns>The slot number associated with the feat.</returns>
        public int HighFeatToSlot(FeatType feat)
        {
            var offset = (int)FeatType.ShipModule1 - 1;
            var slot = (int)feat - offset;

            return slot;
        }

        /// <summary>
        /// Converts a low slot feat to its slot number.
        /// </summary>
        /// <param name="feat">The feat to convert</param>
        /// <returns>The slot number associated with the feat.</returns>
        public int LowFeatToSlot(FeatType feat)
        {
            var offset = (int)FeatType.ShipModule1 - 1;
            var slot = (int)feat - offset;
            slot -= 10; // Offset by 10 for low modules.

            return slot;
        }

        /// <summary>
        /// When a player enters the game, reapply any custom TLK strings related to ship module feats.
        /// </summary>
        private void ReloadPlayerTlkStrings()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player)) return;
            if (!IsPlayerInSpaceMode(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var dbPlayerShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);

            foreach (var (slot, shipModule) in dbPlayerShip.Status.HighPowerModules)
            {
                var shipModuleDetail = _shipModules[shipModule.ItemTag];
                var feat = HighSlotToFeat(slot);
                ApplyShipModuleFeat(player, shipModuleDetail, feat);
            }
            foreach (var (slot, shipModule) in dbPlayerShip.Status.LowPowerModules)
                ApplyShipModuleFeat(player, _shipModules[shipModule.ItemTag], LowSlotToFeat(slot));
            RestoreShipModuleRecasts(player);
        }

        /// <summary>
        /// Checks whether a player is in Space mode.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <returns>true if player is in space mode, false otherwise</returns>
        public bool IsPlayerInSpaceMode(uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player))
                return false;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId) ?? new Player(playerId);
            return dbPlayer.ActiveShipId != Guid.Empty.ToString();
        }

        /// <summary>
        /// Makes the player enter space mode which changes the player's appearance, loads the ship's hot bar, etc.
        /// </summary>
        /// <param name="player">The player entering space mode.</param>
        /// <param name="shipId">The Id of the ship to enter space with.</param>
        /// <param name="pilotLocation">The interior location where the Pilot clone should remain.</param>
        public void EnterSpaceMode(uint player, string shipId, Location pilotLocation)
        {
            // Ground effects must be removed when entering space mode.
            // Otherwise players could buff on the ground, then get those same bonuses while in space.
            _statusEffect.RemoveAllStatusEffects(player, includeCraftingStyles: true);
            for (var effect = GetFirstEffect(player); GetIsEffectValid(effect); effect = GetNextEffect(player))
            {
                RemoveEffect(player, effect);
            }

            ClonePlayerAndSit(player, pilotLocation);

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var dbPlayerShip = _db.Get<PlayerShip>(shipId);
            var shipDetail = _shipTypes[dbPlayerShip.Status.ItemTag];

            // Snapshot the character's appearance at the moment it gets overwritten so exiting
            // space restores exactly what they looked like, even if the value captured at
            // character initialization is stale or corrupted.
            var currentAppearance = GetAppearanceType(player);
            if (currentAppearance != AppearanceType.Invalid && !IsShipAppearance(currentAppearance))
            {
                dbPlayer.OriginalAppearanceType = currentAppearance;
            }

            // Update player appearance to match that of the ship.
            SetCreatureAppearanceType(player, shipDetail.Appearance);
            _creatureStat.ApplyCreatureMovementRate(player);

            // Set active ship Id and serialize the player's hot bar.
            dbPlayer.SerializedHotBar = CreaturePlugin.SerializeQuickbar(player);
            dbPlayer.ActiveShipId = shipId;

            foreach(var (slot, shipModule) in dbPlayerShip.Status.HighPowerModules)
            {
                var feat = HighSlotToFeat(slot);
                var shipModuleDetail = _shipModules[shipModule.ItemTag];

                // Passive modules shouldn't be converted to feats.
                if (shipModuleDetail.Type == ShipModuleType.Passive) continue;

                // Convert current ship module to feat.
                CreaturePlugin.AddFeat(player, feat);

                // Rename the feat to match the configured name on the ship module.
                ApplyShipModuleFeat(player, shipModuleDetail, feat);
            }

            foreach (var (slot, shipModule) in dbPlayerShip.Status.LowPowerModules)
            {
                var feat = LowSlotToFeat(slot);
                var shipModuleDetail = _shipModules[shipModule.ItemTag];

                // Passive modules shouldn't be converted to feats.
                if (shipModuleDetail.Type == ShipModuleType.Passive) continue;

                // Convert current ship module to feat.
                CreaturePlugin.AddFeat(player, feat);

                // Rename the feat to match the configured name on the ship module.
                ApplyShipModuleFeat(player, shipModuleDetail, feat);
            }

            // Load the player's ship hot bar.
            if (!dbPlayerShip.PlayerHotBars.ContainsKey(playerId) ||
                !CreaturePlugin.DeserializeQuickbar(player, dbPlayerShip.PlayerHotBars[playerId]))
            {
                const int MaxSlots = 35;

                // Deserialization failed. Clear out the player's hot bar and start fresh.
                for (var slot = 0; slot <= MaxSlots; slot++)
                {
                    PlayerPlugin.SetQuickBarSlot(player, slot, PlayerQuickBarSlot.Empty(QuickBarSlotType.Empty));
                }

                var currentSlot = 0;
                foreach (var (slot, shipModule) in dbPlayerShip.Status.HighPowerModules)
                {
                    var feat = HighSlotToFeat(slot);
                    var shipModuleDetail = _shipModules[shipModule.ItemTag];
                    if (shipModuleDetail.Type != ShipModuleType.Passive)
                    {
                        PlayerPlugin.SetQuickBarSlot(player, currentSlot, PlayerQuickBarSlot.UseFeat(feat));

                        currentSlot++;
                    }
                }
                foreach (var (slot, shipModule) in dbPlayerShip.Status.LowPowerModules)
                {
                    var feat = LowSlotToFeat(slot);
                    var shipModuleDetail = _shipModules[shipModule.ItemTag];
                    if (shipModuleDetail.Type != ShipModuleType.Passive)
                    {
                        PlayerPlugin.SetQuickBarSlot(player, currentSlot, PlayerQuickBarSlot.UseFeat(feat));

                        currentSlot++;
                    }
                }

                dbPlayerShip.PlayerHotBars[playerId] = CreaturePlugin.SerializeQuickbar(player);
            }

            _db.Set(dbPlayer);
            _db.Set(dbPlayerShip);

            // Replace the unpiloted NPC with the player and mark the controls occupied
            // immediately; DestroyObject may leave the NPC valid until the frame ends.
            if (_shipClones.TryGetValue(dbPlayerShip.Id, out var clone) && GetIsObjectValid(clone))
            {
                DestroyObject(clone);
            }
            _shipClones[dbPlayerShip.Id] = OBJECT_INVALID;

            if(!_playersInSpace.Contains(player))
                _playersInSpace.Add(player);

            RestoreShipModuleRecasts(player);
            ExecuteScript("space_enter", player);
        }

        /// <summary>
        /// When a player enters the module, if they were piloting a ship, send them to the instance.
        /// Note that if the server rebooted since they logged off, the normal persistent locations script
        /// will take over and send them to the last dock they were at.
        /// A player who is no longer piloting (for example, their ship was destroyed) or whose ship
        /// interior is gone keeps their normal location instead.
        /// </summary>
        public void WarpPlayerInsideShip(uint player)
        {
            var wasPiloting = IsPlayerInSpaceMode(player);
            ExitSpaceMode(player);
            _abilityAura.ReapplyPlayerAuraAOE(player);

            if (!PilotReturnLocation.TryTake(player, wasPiloting, out var location))
                return;

            AssignCommand(player, () => ClearAllActions());
            AssignCommand(player, () => ActionJumpToLocation(location));
        }

        private void ClonePlayerAndSit(uint player, Location pilotLocation)
        {
            var copy = CopyObject(player, pilotLocation, OBJECT_INVALID, "spaceship_copy");
            var chair = GetNearestObjectByTag("pilot_chair", copy);
            SetName(copy, "Pilot");
            ChangeToStandardFaction(copy, StandardFaction.Defender);
            TakeGoldFromCreature(GetGold(copy), copy, true);

            ApplyEffectToObject(DurationType.Instant, EffectHeal(GetMaxHitPoints(copy)), copy);

            for (var item = GetFirstItemInInventory(copy); GetIsObjectValid(item); item = GetNextItemInInventory(copy))
            {
                SetDroppableFlag(item, false);
                DestroyObject(item);
            }

            AssignCommand(copy, () =>
            {
                ClearAllActions();
            });

            DelayCommand(1f, () =>
            {
                AssignCommand(copy, () =>
                {
                    ActionSit(chair);
                });
            });

            SetPlotFlag(copy, true);
            SetLocalObject(player, "SPACE_PILOT_CLONE", copy);
        }

        /// <summary>
        /// Applies the custom TLKs related to a ship module feat.
        /// Also applies an override of the ship module onto the ship feat's texture.
        /// </summary>
        /// <param name="player">The player who will receive the overrides.</param>
        /// <param name="shipModuleDetail">The ship module detail whose name, description, and graphic will be loaded.</param>
        /// <param name="feat">The ship module feat</param>
        private void ApplyShipModuleFeat(uint player, ShipModuleDetail shipModuleDetail, FeatType feat)
        {
            if (!GetIsObjectValid(player)) return;
            if (!ShipModuleFeats.ContainsKey(feat)) return;

            var shipModuleFeat = ShipModuleFeats[feat];

            PlayerPlugin.SetTlkOverride(player, shipModuleFeat.NameTlkId, shipModuleFeat.SlotName + ":" + shipModuleDetail.Name);
            PlayerPlugin.SetTlkOverride(player, shipModuleFeat.DescriptionTlkId, shipModuleDetail.Description);

            SetTextureOverride(shipModuleFeat.TextureName, shipModuleDetail.Texture, player);
        }

        /// <summary>
        /// Determines whether an appearance type belongs to a registered ship.
        /// </summary>
        /// <param name="appearance">The appearance type to check.</param>
        /// <returns>true if the appearance is used by a ship, false otherwise</returns>
        private bool IsShipAppearance(AppearanceType appearance)
        {
            return _shipAppearances.Contains(appearance);
        }

        /// <summary>
        /// Restores a player's character appearance after leaving space mode.
        /// If the stored appearance is missing or was corrupted to a ship appearance,
        /// it is repaired from the racial default and saved onto the provided entity.
        /// </summary>
        /// <param name="player">The player whose appearance will be restored.</param>
        /// <param name="dbPlayer">The player entity. Mutated if the stored appearance needs repair; the caller is responsible for persisting it.</param>
        private void RestoreCharacterAppearance(uint player, Player dbPlayer)
        {
            var appearance = dbPlayer.OriginalAppearanceType;

            if (appearance == AppearanceType.Invalid || IsShipAppearance(appearance))
            {
                appearance = _race.GetDefaultAppearance(GetRacialType(player), GetGender(player)).AppearanceType;
                Log.Write(LogGroup.Space, $"Stored appearance of player {GetName(player)} ({dbPlayer.Id}) was unusable ({dbPlayer.OriginalAppearanceType}). Repaired to racial default {appearance}.");
                dbPlayer.OriginalAppearanceType = appearance;
            }

            SetCreatureAppearanceType(player, appearance);

            // The ship model leaves the previous visual transform behind; restore the character's own height.
            var scale = dbPlayer.AppearanceScale <= 0f ? 1.0f : dbPlayer.AppearanceScale;
            SetObjectVisualTransform(player, ObjectVisualTransform.Scale, scale);
            var headScale = dbPlayer.HeadAppearanceScale <= 0f ? 1.0f : dbPlayer.HeadAppearanceScale;
            HelmetModelRenderer.SetHeadScale(player, headScale);

            // Reapply material colors after the client rebuilds the character model.
            _tintMap.QueueRefresh(player);
        }

        /// <summary>
        /// Makes the player exit space mode which reverts the player's appearance, loads the character's hot bar, etc.
        /// </summary>
        /// <param name="player">The player exiting space mode.</param>
        public void ExitSpaceMode(uint player)
        {
            if (!IsPlayerInSpaceMode(player))
                return;

            CloneShip(player);

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var shipId = dbPlayer.ActiveShipId;
            var dbShip = _db.Get<PlayerShip>(shipId);

            ClearCurrentTarget(player);
            RestoreCharacterAppearance(player, dbPlayer);
            _creatureStat.ApplyCreatureMovementRate(player);
            _enmityChange.RemoveCreatureEnmity(player);

            ClearShipModuleRecasts(player, dbPlayer);
            // Save the ship's hot bar and unassign the active ship Id.
            dbShip.PlayerHotBars[playerId] = CreaturePlugin.SerializeQuickbar(player);
            dbPlayer.ActiveShipId = Guid.Empty.ToString();

            // Remove all module feats from the player.
            foreach (var (feat, _) in ShipModuleFeats)
            {
                CreaturePlugin.RemoveFeat(player, feat);
            }

            // Load the player's hot bar.
            if (string.IsNullOrWhiteSpace(dbPlayer.SerializedHotBar) ||
                !CreaturePlugin.DeserializeQuickbar(player, dbPlayer.SerializedHotBar))
            {
                // Deserialization failed. Clear out the player's hot bar and start fresh.
                for (var slot = 0; slot <= 35; slot++)
                {
                    PlayerPlugin.SetQuickBarSlot(player, slot, PlayerQuickBarSlot.Empty(QuickBarSlotType.Empty));
                }

                dbPlayer.SerializedHotBar = CreaturePlugin.SerializeQuickbar(player);
            }

            _db.Set(dbPlayer);
            _db.Set(dbShip);

            // Destroy the NPC clone.
            DestroyPilotClone(player);

            if (_playersInSpace.Contains(player))
                _playersInSpace.Remove(player);

            ExecuteScript("space_exit", player);
        }

        private void CloneShip(uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var shipId = dbPlayer.ActiveShipId;
            var dbShip = _db.Get<PlayerShip>(shipId);
            var dbProperty = _db.Get<WorldProperty>(dbShip.PropertyId);
            var shipDetail = GetShipDetailByItemTag(dbShip.Status.ItemTag);

            // The existence of a current location on a ship property indicates it is currently in space.
            // Spawn an NPC representing the ship at the location of the player.
            if (dbProperty.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
            {
                if (_shipClones.ContainsKey(shipId) &&
                    !GetIsObjectValid(_shipClones[shipId]))
                {
                    var location = GetLocation(player);
                    var position = GetPositionFromLocation(location);
                    dbProperty.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation
                    {
                        AreaResref = GetResRef(GetAreaFromLocation(location)),
                        X = position.X,
                        Y = position.Y,
                        Z = position.Z,
                        Orientation = GetFacingFromLocation(location)
                    };
                    _db.Set(dbProperty);

                    var clone = CreateObject(ObjectType.Creature, "player_starship", location);
                    SetCreatureAppearanceType(clone, shipDetail.Appearance);
                    SetName(clone, dbProperty.CustomName);

                    _shipClones[dbShip.Id] = clone;
                }
            }
            // Otherwise the assumption is the ship is docked. A clone isn't needed and the ship should be removed
            // from the cache.
            else
            {
                _shipClones.Remove(dbShip.Id);
            }
        }

        private void DestroyPilotClone(uint player)
        {
            var copy = GetLocalObject(player, "SPACE_PILOT_CLONE");
            if (GetIsObjectValid(copy))
            {
                DestroyObject(copy);
            }

            DeleteLocalObject(player, "SPACE_PILOT_CLONE");
        }

        /// <summary>
        /// Determines if player can use the specified ship.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="playerShip">The player ship status to check</param>
        /// <returns>true if all requirements are met, false otherwise</returns>
        public bool CanPlayerUseShip(uint player, ShipStatus playerShip)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);

            var shipDetails = _shipTypes[playerShip.ItemTag];

            // Check ship requirements
            foreach (var (perkType, requiredLevel) in shipDetails.RequiredPerks)
            {
                if (!dbPlayer.Perks.ContainsKey(perkType)) return false;

                if (dbPlayer.Perks[perkType] < requiredLevel) return false;
            }

            foreach (var (_, shipModule) in playerShip.HighPowerModules)
            {
                if (!CanPlayerUseShipModule(player, shipModule.ItemTag)) return false;
            }

            foreach (var (_, shipModule) in playerShip.LowPowerModules)
            {
                if (!CanPlayerUseShipModule(player, shipModule.ItemTag)) return false;
            }

            return true;
        }

        /// <summary>
        /// Determines if player can use a ship module by its tag.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="itemTag">The ship module item tag</param>
        /// <returns>true if player can use the module, false otherwise</returns>
        public bool CanPlayerUseShipModule(uint player, string itemTag)
        {
            if (!_shipModules.ContainsKey(itemTag)) return false;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var shipModule = _shipModules[itemTag];

            foreach (var (perkType, requiredLevel) in shipModule.RequiredPerks)
            {
                if (!dbPlayer.Perks.ContainsKey(perkType)) return false;

                if (dbPlayer.Perks[perkType] < requiredLevel) return false;
            }

            return true;
        }

        /// <summary>
        /// When a ship module item is examined,
        /// append the configured description to the item's description and add prerequisite perk item properties.
        /// </summary>
        [NWNEventHandler(ScriptName.OnExamineObjectBefore)]
        public void ExamineShipModuleItem()
        {
            ApplyShipModuleExamineDetails(StringToObject(EventsPlugin.GetEventData("EXAMINEE_OBJECT_ID")));
        }

        /// <summary>
        /// Applies ship and ship module examine details to an item.
        /// </summary>
        public void ApplyExamineDetails(uint item)
        {
            ApplyShipModuleExamineDetails(item);
            ApplyShipExamineDetails(item);
        }

        /// <summary>
        /// Combines an item's authored description with its ship module description. An item with no
        /// authored description reports its base item's placeholder text, which is dropped.
        /// </summary>
        public string BuildShipModuleDescription(string originalDescription, string baseItemDescription, string moduleDescription)
        {
            var original = originalDescription?.Trim() ?? string.Empty;
            if (original.Length == 0 || original == (baseItemDescription?.Trim() ?? string.Empty))
                return moduleDescription;

            return $"{original}\n{moduleDescription}";
        }

        private void ApplyShipModuleExamineDetails(uint item)
        {
            // Must be an item
            if (GetObjectType(item) != ObjectType.Item) return;

            // Tag must be registered with the system.
            var itemTag = GetTag(item);
            if (!_shipModules.ContainsKey(itemTag)) return;

            var moduleDetail = GetShipModuleDetailByItemTag(itemTag);

            // A description must have been set.
            if (string.IsNullOrWhiteSpace(moduleDetail.Description)) return;

            // Append the ship module's description to the item's description.
            var baseItemDescription = GetStringByStrRef(StringToInt(Get2DAString("baseitems", "Description", (int)GetBaseItemType(item))));
            SetDescription(item, BuildShipModuleDescription(GetDescription(item, true), baseItemDescription, moduleDetail.Description));

            // Apply item properties defined in code.
            foreach (var (perkType, level) in moduleDetail.RequiredPerks)
            {
                var ip = ItemPropertyCustom(ItemPropertyType.UseLimitationPerk, (int)perkType, level);
                BiowareXP2.IPSafeAddItemProperty(item, ip, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
            }
        }

        /// <summary>
        /// When a ship item is examined, add the prerequisite perk item properties.
        /// </summary>
        [NWNEventHandler(ScriptName.OnExamineObjectBefore)]
        public void ExamineShipItem()
        {
            ApplyShipExamineDetails(StringToObject(EventsPlugin.GetEventData("EXAMINEE_OBJECT_ID")));
        }

        private void ApplyShipExamineDetails(uint item)
        {
            // Must be an item
            if (GetObjectType(item) != ObjectType.Item) return;

            // Tag must be registered with the system.
            var itemTag = GetTag(item);
            if (!_shipTypes.ContainsKey(itemTag)) return;
            var shipDetail = _shipTypes[itemTag];

            foreach (var (perkType, level) in shipDetail.RequiredPerks)
            {
                var ip = ItemPropertyCustom(ItemPropertyType.UseLimitationPerk, (int)perkType, level);
                BiowareXP2.IPSafeAddItemProperty(item, ip, 0.0f, AddItemPropertyPolicy.ReplaceExisting, true, false);
            }
        }

        public void ApplyAutoShipRecovery(uint player, ShipStatus shipStatus)
        {
            // Shield recovery
            shipStatus.ShieldCycle++;
            var rechargeRate = shipStatus.ShieldRechargeRate;
            if (rechargeRate <= 0)
                rechargeRate = 1;

            if (shipStatus.ShieldCycle >= rechargeRate)
            {
                RestoreShield(player, shipStatus, 1);
                shipStatus.ShieldCycle = 0;
            }

            // Capacitor recovery
            RestoreCapacitor(player, shipStatus, 1);

            if(GetIsPC(player))
                ExecuteScript("pc_target_upd", player);
        }

        /// <summary>
        /// Recover player ships every second.
        /// </summary>
        private void PlayerShipRecovery()
        {
            foreach (var player in _playersInSpace)
            {
                // Not in space mode, skip.
                if (!IsPlayerInSpaceMode(player))
                    continue;

                var playerId = GetObjectUUID(player);
                var dbPlayer = _db.Get<Player>(playerId);
                var dbShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);

                ApplyAutoShipRecovery(player, dbShip.Status);

                // Update changes
                _db.Set(dbShip);
            }
        }

        public void RestoreShield(uint creature, ShipStatus shipStatus, int amount)
        {
            shipStatus.Shield += amount;
            if (shipStatus.Shield > shipStatus.MaxShield)
                shipStatus.Shield = shipStatus.MaxShield;

            ExecuteScript("pc_shld_adjusted", creature);
        }

        public void ReduceShield(uint creature, ShipStatus shipStatus, int amount)
        {
            shipStatus.Shield -= amount;
            if (shipStatus.Shield < 0)
                shipStatus.Shield = 0;

            ExecuteScript("pc_shld_adjusted", creature);
        }

        public void RestoreHull(uint creature, ShipStatus shipStatus, int amount)
        {
            shipStatus.Hull += amount;
            if (shipStatus.Hull > shipStatus.MaxHull)
                shipStatus.Hull = shipStatus.MaxHull;

            ExecuteScript("pc_hull_adjusted", creature);
        }

        public void ReduceHull(uint creature, ShipStatus shipStatus, int amount)
        {
            shipStatus.Hull -= amount;
            if (shipStatus.Hull < 0)
                shipStatus.Hull = 0;

            if (shipStatus.Hull <= 0)
            {
                AssignCommand(OBJECT_SELF, () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), creature));
            }

            ExecuteScript("pc_hull_adjusted", creature);
        }

        public void RestoreCapacitor(uint creature, ShipStatus shipStatus, int amount)
        {
            shipStatus.Capacitor += amount;
            if (shipStatus.Capacitor > shipStatus.MaxCapacitor)
                shipStatus.Capacitor = shipStatus.MaxCapacitor;

            ExecuteScript("pc_cap_adjusted", creature);
        }

        public void ReduceCapacitor(uint creature, ShipStatus shipStatus, int amount)
        {
            shipStatus.Capacitor -= amount;
            if (shipStatus.Capacitor < 0)
                shipStatus.Capacitor = 0;

            ExecuteScript("pc_cap_adjusted", creature);
        }

        /// <summary>
        /// When a creature spawns, track it in the cache.
        /// </summary>
        [NWNEventHandler(ScriptName.OnCreatureSpawnBefore)]
        public void CreatureSpawn()
        {
            var creature = OBJECT_SELF;
            var creatureTag = GetTag(creature);

            // Not registered with the space system. Exit early.
            if (!_spaceObjects.ContainsKey(creatureTag)) return;

            var registeredEnemyType = _spaceObjects[creatureTag];
            var shipDetail = _shipTypes[registeredEnemyType.ShipItemTag];

            var shipStatus = new ShipStatus
            {
                ItemTag = registeredEnemyType.ShipItemTag,
                Shield = shipDetail.MaxShield,
                MaxShield = shipDetail.MaxShield,
                Hull = shipDetail.MaxHull,
                MaxHull = shipDetail.MaxHull,
                Capacitor = shipDetail.MaxCapacitor,
                MaxCapacitor = shipDetail.MaxCapacitor,
                EMDefense = shipDetail.EMDefense,
                ExplosiveDefense = shipDetail.ExplosiveDefense,
                ThermalDefense = shipDetail.ThermalDefense,
                Accuracy = shipDetail.Accuracy,
                Evasion = shipDetail.Evasion,
                ShieldRechargeRate = shipDetail.ShieldRechargeRate,
                CapitalShip = shipDetail.CapitalShip
            };

            // Attach the modules to the ship status.
            var featCount = 0;
            foreach (var itemTag in registeredEnemyType.HighPoweredModules)
            {
                var feat = ShipModuleFeats.ElementAt(featCount).Key;
                var slot = HighFeatToSlot(feat);
                var shipModule = _shipModules[itemTag];
                shipStatus.HighPowerModules.Add(slot, new ShipStatus.ShipStatusModule
                {
                    ItemTag = itemTag,
                    RecastTime = DateTime.UtcNow
                });

                if (shipModule.Type != ShipModuleType.Passive)
                {
                    shipStatus.ActiveModules.Add(slot);
                }

                shipModule.ModuleEquippedAction?.Invoke(shipStatus, 0);

                featCount++;
            }
            foreach (var itemTag in registeredEnemyType.LowPowerModules)
            {
                var feat = ShipModuleFeats.ElementAt(featCount).Key;
                var slot = LowFeatToSlot(feat);
                var shipModule = _shipModules[itemTag];
                shipStatus.LowPowerModules.Add(slot, new ShipStatus.ShipStatusModule
                {
                    ItemTag = itemTag,
                    RecastTime = DateTime.UtcNow
                });

                if (shipModule.Type != ShipModuleType.Passive)
                {
                    shipStatus.ActiveModules.Add(slot);
                }

                shipModule.ModuleEquippedAction?.Invoke(shipStatus, 0);

                featCount++;
            }

            _shipNPCs[creature] = shipStatus;
        }

        /// <summary>
        /// When a creature dies, remove it from the cache.
        /// </summary>
        [NWNEventHandler(ScriptName.OnCreatureDeathAfter)]
        public void CreatureDeath()
        {
            var creature = OBJECT_SELF;

            if (_shipNPCs.ContainsKey(creature))
            {
                _shipNPCs.Remove(creature);
            }
        }

        /// <summary>
        /// Retrieves the ship status of a given creature.
        /// If creature is an NPC, it will be retrieved from the cache.
        /// If creature is a PC, it will be retrieved from the database.
        /// </summary>
        /// <param name="creature">The creature to get the status of</param>
        /// <returns>A ship status containing current statistics about a creature's ship.</returns>
        public ShipStatus GetShipStatus(uint creature)
        {
            if (!GetIsObjectValid(creature))
            {
                return null;
            }

            // Player ship statuses must retrieved from the database.
            if (GetIsPC(creature))
            {
                var targetPlayerId = GetObjectUUID(creature);
                var dbTargetPlayer = _db.Get<Player>(targetPlayerId);

                if (string.IsNullOrEmpty(dbTargetPlayer?.ActiveShipId) || dbTargetPlayer.ActiveShipId == Guid.Empty.ToString())
                    return null;

                var dbPlayerShip = _db.Get<PlayerShip>(dbTargetPlayer.ActiveShipId);

                return dbPlayerShip?.Status;
            }
            // NPC ship statuses are stored directly in cache so we can return them immediately.
            else
            {
                return _shipNPCs.ContainsKey(creature)
                    ? _shipNPCs[creature]
                    : null;
            }
        }

        /// <summary>
        /// Applies death to a creature.
        /// If this is a PC:
        ///     - The ship modules will either drop or be destroyed.
        ///     - The ship will require repairs
        ///     - The pilot will be killed (inflicting default death system penalties)
        ///     - Everyone inside the ship instance will be killed (inflicting default death system penalties)
        ///     - The ship will relocate back to the last dock it was at
        /// If this is an NPC, they will be killed and explode in spectacular fashion.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public void ApplyDeath()
        {
            ApplyDeath(GetLastPlayerDied());
        }

        /// <summary>Applies the existing ship destruction and pilot cleanup to the specified creature.</summary>
        public void ApplyDeath(uint creature)
        {
            _pendingShipLaunches.Remove(creature);
            if (!IsPlayerInSpaceMode(creature))
                return;

            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Fnf_Fireball), creature);

            // When a player dies, they have a chance to drop every module installed on their ship.
            if (GetIsPC(creature))
            {
                const int ChanceToDropModule = 65;
                var deathLocation = GetLocation(creature);
                var playerId = GetObjectUUID(creature);
                var dbPlayer = _db.Get<Player>(playerId);
                var dbPlayerShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);
                var dbProperty = _db.Get<WorldProperty>(dbPlayerShip.PropertyId);

                // Give a chance to drop each installed module.
                foreach (var (_, shipModule) in dbPlayerShip.Status.HighPowerModules)
                {
                    if (Random.D100(1) <= ChanceToDropModule)
                    {
                        var deserialized = ObjectPlugin.Deserialize(shipModule.SerializedItem);
                        CopyObject(deserialized, deathLocation);
                        DestroyObject(deserialized);
                    }

                    var moduleDetails = GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    moduleDetails.ModuleUnequippedAction?.Invoke(dbPlayerShip.Status, shipModule.ModuleBonus);

                }

                foreach (var (_, shipModule) in dbPlayerShip.Status.LowPowerModules)
                {
                    if (Random.D100(1) <= ChanceToDropModule)
                    {
                        var deserialized = ObjectPlugin.Deserialize(shipModule.SerializedItem);
                        CopyObject(deserialized, deathLocation);
                        DestroyObject(deserialized);
                    }

                    var moduleDetails = GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    moduleDetails.ModuleUnequippedAction?.Invoke(dbPlayerShip.Status, shipModule.ModuleBonus);
                }

                // Player always loses all modules regardless if they actually dropped.
                dbPlayerShip.Status.HighPowerModules.Clear();
                dbPlayerShip.Status.LowPowerModules.Clear();
                dbPlayerShip.PlayerHotBars.Clear();
                dbPlayerShip.Status.Hull = 1;
                dbPlayerShip.Status.Shield = 0;

                // Exit space mode
                ClearCurrentTarget(creature);
                RestoreCharacterAppearance(creature, dbPlayer);
                _creatureStat.ApplyCreatureMovementRate(creature);
                _enmityChange.RemoveCreatureEnmity(creature);

                // Remove all module feats from the player.
                foreach (var (feat, _) in ShipModuleFeats)
                {
                    CreaturePlugin.RemoveFeat(creature, feat);
                }

                // Load the player's hot bar.
                if (string.IsNullOrWhiteSpace(dbPlayer.SerializedHotBar) ||
                    !CreaturePlugin.DeserializeQuickbar(creature, dbPlayer.SerializedHotBar))
                {
                    // Deserialization failed. Clear out the player's hot bar and start fresh.
                    for (var slot = 0; slot <= 35; slot++)
                    {
                        PlayerPlugin.SetQuickBarSlot(creature, slot, PlayerQuickBarSlot.Empty(QuickBarSlotType.Empty));
                    }

                    dbPlayer.SerializedHotBar = CreaturePlugin.SerializeQuickbar(creature);
                }

                _shipClones.Remove(dbPlayer.ActiveShipId);
                PilotReturnLocation.Clear(creature);
                ClearShipModuleRecasts(creature, dbPlayer);
                dbPlayer.ActiveShipId = Guid.Empty.ToString();

                // Removing the current position of the ship will automatically send it back to the last dock it was at.
                if (dbProperty.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
                {
                    dbProperty.Positions.Remove(PropertyLocationType.CurrentPosition);
                }

                // Update the changes
                _db.Set(dbProperty);
                _db.Set(dbPlayerShip);
                _db.Set(dbPlayer);

                // The pilot is no longer in space mode; stop tracking them and refresh space-dependent UI.
                _playersInSpace.Remove(creature);
                ExecuteScript("space_exit", creature);

                // Murder everyone inside the ship's instance.
                if (_property.TryGetLoadedInstance(dbPlayerShip.PropertyId, out var instance))
                {
                    foreach (var player in instance.Players)
                    {
                        ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Fnf_Fireball), player);
                        ApplyEffectToObject(DurationType.Instant, EffectDeath(), player);

                        FloatingTextStringOnCreature(ColorToken.Red("The ship has exploded!"), player, false);
                    }
                }

                DestroyPilotClone(creature);
            }
        }

        /// <summary>
        /// Whether a ship can keep firing a delayed salvo. Dead and leashed ships stop.
        /// </summary>
        public bool CanShipFire(uint ship)
        {
            return !GetIsDead(ship) && !CreatureAIRules.IsLeashEvading(ship);
        }

        /// <summary>
        /// Leashed ships start and finish returning home at full strength, matching the full heal ground enemies receive.
        /// </summary>
        [NWNEventHandler(ScriptName.OnCreatureLeashStarted)]
        [NWNEventHandler(ScriptName.OnCreatureLeashEnded)]
        public void RestoreLeashedShip()
        {
            if (!_shipNPCs.TryGetValue(OBJECT_SELF, out var shipStatus))
                return;

            shipStatus.Shield = shipStatus.MaxShield;
            shipStatus.Hull = shipStatus.MaxHull;
        }

        public bool IsOffensiveShipModule(ShipModuleType type)
        {
            return type == ShipModuleType.LaserBattery ||
                   type == ShipModuleType.AssaultConcussionMissile ||
                   type == ShipModuleType.StormCannon ||
                   type == ShipModuleType.QuadLaser ||
                   type == ShipModuleType.ProtonBomb ||
                   type == ShipModuleType.Missile ||
                   type == ShipModuleType.IonCannon ||
                   type == ShipModuleType.BeamLaser ||
                   type == ShipModuleType.CombatLaser;
        }

        /// <summary>
        /// When a creature clicks on a space object, target that object.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSpaceTarget)]
        public void TargetSpaceObject()
        {
            var creature = GetPlaceableLastClickedBy();
            var self = OBJECT_SELF;

            var tag = GetTag(self);

            // Space object not registered with the system.
            if (!_spaceObjects.ContainsKey(tag)) return;

            // Register this instance into the cache.
            if (!_spaceObjectInstances.ContainsKey(self))
                _spaceObjectInstances[self] = new ShipStatus();

            var (target, _) = GetCurrentTarget(creature);
            AssignCommand(creature, () => ClearAllActions());

            // Targeted the same object - remove it.
            if (target == self)
            {
                ClearCurrentTarget(creature);
            }
            // Targeted something new. Remove existing target and pick the new one.
            else
            {
                ClearCurrentTarget(creature);
                SetCurrentTarget(creature, self);
            }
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
            var shipClone = _shipClones.ContainsKey(dbShip.Id)
                ? _shipClones[dbShip.Id]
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

            if (_shipClones.ContainsKey(dbShip.Id))
            {
                _shipClones.Remove(dbShip.Id);
            }

            DestroyObject(shipClone);
        }

        /// <summary>
        /// Retrieves the module bonus item property off a given item.
        /// If the item property doesn't exist, 0 will be returned.
        /// </summary>
        /// <param name="item">The item to calculate.</param>
        /// <returns>The module bonus of an item or 0 if none are found.</returns>
        public int GetModuleBonus(uint item)
        {
            var moduleBonus = 0;
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.ModuleBonus)
                {
                    moduleBonus += GetItemPropertyCostTableValue(ip);
                }
            }

            return moduleBonus;
        }

        /// <summary>
        /// Reads all starship bonus properties off an item and returns their cumulative values.
        /// </summary>
        /// <param name="item">The item to read.</param>
        /// <returns>An object containing cumulative starship bonus information</returns>
        public ShipBonuses GetShipBonuses(uint item)
        {
            var bonuses = new ShipBonuses();
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.StarshipBonus)
                {
                    var type = GetItemPropertySubType(ip);
                    var amount = GetItemPropertyCostTableValue(ip);

                    switch (type)
                    {
                        case 46: // Starship Hull
                            bonuses.Hull += amount;
                            break;
                        case 47: // Starship Capacitor
                            bonuses.Capacitor += amount;
                            break;
                        case 48: // Starship Shield
                            bonuses.Shield += amount;
                            break;
                        case 49: // Starship Shield Recharge Rate
                            bonuses.ShieldRechargeRate += amount;
                            break;
                        case 50: // Starship EM Damage
                            bonuses.EMDamage += amount;
                            break;
                        case 51: // Starship Thermal Damage
                            bonuses.ThermalDamage += amount;
                            break;
                        case 52: // Starship Explosive Damage
                            bonuses.ExplosiveDamage += amount;
                            break;
                        case 53: // Starship Accuracy
                            bonuses.Accuracy += amount;
                            break;
                        case 54: // Starship Evasion
                            bonuses.Evasion += amount;
                            break;
                        case 55: // Starship Thermal Defense
                            bonuses.ThermalDefense += amount;
                            break;
                        case 56: // Starship Explosive Defense
                            bonuses.ExplosiveDefense += amount;
                            break;
                        case 57: // Starship EM Defense
                            bonuses.EMDefense += amount;
                            break;
                    }
                }
            }

            return bonuses;
        }

        /// <summary>
        /// When a player attempts to stealth while in space mode,
        /// exit the stealth mode and send an error message.
        /// </summary>
        [NWNEventHandler(ScriptName.OnStealthEnterBefore)]
        public void PreventSpaceStealth()
        {
            var creature = OBJECT_SELF;

            if (!IsPlayerInSpaceMode(creature))
                return;

            AssignCommand(creature, () =>
            {
                SetActionMode(creature, ActionMode.Stealth, false);
            });

            SendMessageToPC(creature, ColorToken.Red($"You cannot enter stealth mode in space."));
        }


        /// <summary>Pairs fitted high and low modules with their independent feat and recast slots.</summary>
        private IEnumerable<(ShipModuleFeat Feat, ShipStatus.ShipStatusModule Module)> ModuleRecastSlots(ShipStatus status)
        {
            foreach (var (slot, module) in status.HighPowerModules)
                yield return (ShipModuleFeats[HighSlotToFeat(slot)], module);
            foreach (var (slot, module) in status.LowPowerModules)
                yield return (ShipModuleFeats[LowSlotToFeat(slot)], module);
        }

        /// <summary>Publishes a timed active module; older records retain their deadline and infer their original start.</summary>
        public void ApplyShipModuleRecast(uint player, ShipModuleFeat feat, ShipStatus.ShipStatusModule module, ShipStatus status)
        {
            if (!GetIsObjectValid(player) || !GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player) ||
                module.RecastTime <= DateTime.UtcNow || !_shipModules.TryGetValue(module.ItemTag, out var detail) ||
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
            var status = GetShipStatus(player);
            ClearShipModuleRecasts(player);
            if (status == null) return;
            foreach (var (feat, module) in ModuleRecastSlots(status))
            {
                if (_shipModules.TryGetValue(module.ItemTag, out var detail)) SetTextureOverride(feat.TextureName, detail.Texture, player);
                ApplyShipModuleRecast(player, feat, module, status);
            }
        }

        /// <summary>Clears ship-slot timers and texture overrides while preserving regular ability recasts.</summary>
        private void ClearShipModuleRecasts(uint player, Player dbPlayer = null)
        {
            dbPlayer ??= _db.Get<Player>(GetObjectUUID(player));
            foreach (var feat in ShipModuleFeats.Values.Where(x => x.RecastGroup != RecastGroup.Invalid))
            {
                _abilityCooldownVisual.ClearRecastDelay(player, feat.RecastGroup);
                SetTextureOverride(feat.TextureName, string.Empty, player);
                dbPlayer.RecastTimes?.Remove(feat.RecastGroup);
            }
            _db.Set(dbPlayer);
        }
    }
}
