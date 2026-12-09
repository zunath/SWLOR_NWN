using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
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
using Vector3 = System.Numerics.Vector3;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Abilities;

namespace SWLOR.Game.Server.Domain.Space
{
    public interface ISpaceService
    {
        Dictionary<FeatType, ShipModuleFeat> ShipModuleFeats { get; }

        /// <summary>The status of each NPC ship, by creature: the registry the spawn, death and leash handlers keep (the same instance).</summary>
        Dictionary<uint, ShipStatus> NpcShips { get; }

        /// <summary>The ships in space by ship id: an invalid object while a pilot flies it, the creature it is left as once the pilot leaves (the same instance).</summary>
        Dictionary<string, uint> ShipClones { get; }

        /// <summary>The players in space mode: the registry entering and leaving space keep (the same instance).</summary>
        HashSet<uint> PlayersInSpace { get; }

        void LoadSpaceSystem();

        void EnterServer();

        /// <summary>
        /// Retrieves a ship's detail by type.
        /// </summary>
        /// <param name="itemTag">The item tag to search for.</param>
        /// <returns>A ship detail matching the type.</returns>
        ShipDetail GetShipDetailByItemTag(string itemTag);

        /// <summary>
        /// Retrieves a ship module's detail by type.
        /// </summary>
        /// <param name="itemTag">The item tag of the ship module to search for.</param>
        /// <returns>A ship module detail matching the type.</returns>
        ShipModuleDetail GetShipModuleDetailByItemTag(string itemTag);

        /// <summary>
        /// Determines whether an item's tag is registered to a ship module.
        /// </summary>
        /// <param name="itemTag">The item tag of the ship to search for.</param>
        /// <returns>true if registered, false otherwise</returns>
        bool IsRegisteredShip(string itemTag);

        /// <summary>
        /// Determines whether an item's tag is registered to a ship module.
        /// </summary>
        /// <param name="itemTag">The item tag of the ship module to search for.</param>
        /// <returns>true if registered, false otherwise</returns>
        bool IsRegisteredShipModule(string itemTag);

        /// <summary>
        /// Determines whether an item is a ship deed.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is a ship deed, false otherwise</returns>
        bool IsItemShip(uint item);

        /// <summary>
        /// Determines whether an item is a ship module.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is a ship module, false otherwise</returns>
        bool IsItemShipModule(uint item);

        /// <summary>
        /// Determines whether an item is starship ammo.
        /// </summary>
        bool IsStarshipAmmo(uint item);

        /// <summary>
        /// Sets a player's current target.
        /// </summary>
        /// <param name="creature">The creature whose target will be set.</param>
        /// <param name="target">The target to set.</param>
        void SetCurrentTarget(uint creature, uint target);

        /// <summary>
        /// Retrieves the currently selected target of a player. Returns OBJECT_INVALID if not set.
        /// </summary>
        /// <param name="player">The player whose target to retrieve.</param>
        /// <returns>The selected target or OBJECT_INVALID.</returns>
        (uint, ShipStatus) GetCurrentTarget(uint player);

        /// <summary>
        /// Clears a creature's current target.
        /// </summary>
        /// <param name="creature">The creature whose target will be cleared.</param>
        void ClearCurrentTarget(uint creature);

        void SelectTarget();

        /// <summary>
        /// Retrieves the slot number (1-30) of the ship module feat.
        /// </summary>
        /// <param name="feat">The feat to check</param>
        /// <returns>The slot number (1-30) of the ship module feat.</returns>
        int GetFeatSlotNumber(FeatType feat);

        /// <summary>
        /// Retrieves the associated feat given a high slot number.
        /// Must be in the range of 1-10
        /// </summary>
        /// <param name="slot">The slot number. Range is 1-10</param>
        /// <returns>The feat associated with the high slot number</returns>
        FeatType HighSlotToFeat(int slot);

        /// <summary>
        /// Retrieves the associated feat given a low slot number.
        /// Must be in the range of 1-10
        /// </summary>
        /// <param name="slot">The slot number. Range is 1-10</param>
        /// <returns>The feat associated with the low slot number.</returns>
        FeatType LowSlotToFeat(int slot);

        /// <summary>
        /// Converts a high slot feat to its slot number.
        /// </summary>
        /// <param name="feat">The feat to convert</param>
        /// <returns>The slot number associated with the feat.</returns>
        int HighFeatToSlot(FeatType feat);

        /// <summary>
        /// Converts a low slot feat to its slot number.
        /// </summary>
        /// <param name="feat">The feat to convert</param>
        /// <returns>The slot number associated with the feat.</returns>
        int LowFeatToSlot(FeatType feat);

        /// <summary>
        /// Checks whether a player is in Space mode.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <returns>true if player is in space mode, false otherwise</returns>
        bool IsPlayerInSpaceMode(uint player);

        /// <summary>
        /// Makes the player enter space mode which changes the player's appearance, loads the ship's hot bar, etc.
        /// </summary>
        /// <param name="player">The player entering space mode.</param>
        /// <param name="shipId">The Id of the ship to enter space with.</param>
        /// <param name="pilotLocation">The interior location where the Pilot clone should remain.</param>
        void EnterSpaceMode(uint player, string shipId, Location pilotLocation);

        /// <summary>
        /// When a player enters the module, if they were piloting a ship, send them to the instance.
        /// Note that if the server rebooted since they logged off, the normal persistent locations script
        /// will take over and send them to the last dock they were at.
        /// </summary>
        void WarpPlayerInsideShip(uint player);

        /// <summary>
        /// Restores a player's character appearance after leaving space mode.
        /// If the stored appearance is missing or was corrupted to a ship appearance,
        /// it is repaired from the racial default and saved onto the provided entity.
        /// </summary>
        /// <param name="player">The player whose appearance will be restored.</param>
        /// <param name="dbPlayer">The player entity. Mutated if the stored appearance needs repair; the caller is responsible for persisting it.</param>
        void RestoreCharacterAppearance(uint player, Player dbPlayer);

        /// <summary>
        /// Makes the player exit space mode which reverts the player's appearance, loads the character's hot bar, etc.
        /// </summary>
        /// <param name="player">The player exiting space mode.</param>
        void ExitSpaceMode(uint player);

        /// <summary>Leaves the player's ship in space as a creature at the player's location, or forgets it when the ship is docked.</summary>
        void CloneShip(uint player);

        /// <summary>Destroys the pilot's seated stand-in in the ship's interior.</summary>
        void DestroyPilotClone(uint player);

        /// <summary>
        /// Determines if player can use the specified ship.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="playerShip">The player ship status to check</param>
        /// <returns>true if all requirements are met, false otherwise</returns>
        bool CanPlayerUseShip(uint player, ShipStatus playerShip);

        /// <summary>
        /// Determines if player can use a ship module by its tag.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="itemTag">The ship module item tag</param>
        /// <returns>true if player can use the module, false otherwise</returns>
        bool CanPlayerUseShipModule(uint player, string itemTag);

        void ExamineShipModuleItem();

        /// <summary>
        /// Applies ship and ship module examine details to an item.
        /// </summary>
        void ApplyExamineDetails(uint item);

        /// <summary>
        /// Combines an item's authored description with its ship module description. An item with no
        /// authored description reports its base item's placeholder text, which is dropped.
        /// </summary>
        string BuildShipModuleDescription(string originalDescription, string baseItemDescription, string moduleDescription);

        void ExamineShipItem();

        void ApplyAutoShipRecovery(uint player, ShipStatus shipStatus);

        void RestoreShield(uint creature, ShipStatus shipStatus, int amount);

        void ReduceShield(uint creature, ShipStatus shipStatus, int amount);

        void RestoreHull(uint creature, ShipStatus shipStatus, int amount);

        void ReduceHull(uint creature, ShipStatus shipStatus, int amount);

        void RestoreCapacitor(uint creature, ShipStatus shipStatus, int amount);

        void ReduceCapacitor(uint creature, ShipStatus shipStatus, int amount);

        void CreatureSpawn();

        void CreatureDeath();

        /// <summary>
        /// Retrieves the ship status of a given creature.
        /// If creature is an NPC, it will be retrieved from the cache.
        /// If creature is a PC, it will be retrieved from the database.
        /// </summary>
        /// <param name="creature">The creature to get the status of</param>
        /// <returns>A ship status containing current statistics about a creature's ship.</returns>
        ShipStatus GetShipStatus(uint creature);

        /// <summary>
        /// Whether a ship can keep firing a delayed salvo. Dead and leashed ships stop.
        /// </summary>
        bool CanShipFire(uint ship);

        void RestoreLeashedShip();

        bool IsOffensiveShipModule(ShipModuleType type);

        void TargetSpaceObject();

        /// <summary>
        /// Retrieves the module bonus item property off a given item.
        /// If the item property doesn't exist, 0 will be returned.
        /// </summary>
        /// <param name="item">The item to calculate.</param>
        /// <returns>The module bonus of an item or 0 if none are found.</returns>
        int GetModuleBonus(uint item);

        /// <summary>
        /// Reads all starship bonus properties off an item and returns their cumulative values.
        /// </summary>
        /// <param name="item">The item to read.</param>
        /// <returns>An object containing cumulative starship bonus information</returns>
        ShipBonuses GetShipBonuses(uint item);

        void PreventSpaceStealth();

        /// <summary>Publishes a timed active module; older records retain their deadline and infer their original start.</summary>
        void ApplyShipModuleRecast(uint player, ShipModuleFeat feat, ShipStatus.ShipStatusModule module, ShipStatus status);

        /// <summary>Replaces stale slot displays with fitted artwork and resumes unexpired hardware cooldowns.</summary>
        void RestoreShipModuleRecasts(uint player);

        /// <summary>Clears ship-slot timers and texture overrides while preserving regular ability recasts.</summary>
        void ClearShipModuleRecasts(uint player, Player dbPlayer = null);
    }
}
