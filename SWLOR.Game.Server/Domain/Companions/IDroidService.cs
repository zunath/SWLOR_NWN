using SWLOR.Game.Server.Domain.Companions;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Player droids: the controller-backed droid data (the constructed droid, the item details and the personality table). Static callers
    /// reach the container's instance through <c>GameServices.Droid</c>; summoning is on <see cref="DroidSpawnService"/> and <see cref="DroidRestoreService"/>,
    /// the event handlers are on <see cref="DroidEventService"/>, the despawn and death code is on <see cref="DroidDespawnService"/> and the
    /// item sync and the saved item snapshot are on <see cref="DroidInventoryService"/>.
    /// </summary>
    public interface IDroidService
    {
        string GetInstructionDiscValidationError(uint user, uint item);

        /// <summary>
        /// When the module loads, cache all relevant droid data into memory.
        /// </summary>
        void CacheData();

        /// <summary>
        /// Determines if a creature is a droid.
        /// </summary>
        /// <param name="creature">The creature to check</param>
        /// <returns>true if droid, false otherwise</returns>
        bool IsDroid(uint creature);

        /// <summary>
        /// Whether a creature is an enemy or NPC machine (droid, robot, or construct) and so cannot bleed.
        /// Player characters and player droids keep their normal Bleed behavior.
        /// </summary>
        bool IsBloodlessMachine(uint creature);

        /// <summary>
        /// Whether a droid is still being summoned and restoring its saved equipment.
        /// </summary>
        bool IsSpawning(uint droid);

        /// <summary>
        /// Retrieves the controller item associated with a droid.
        /// If not found, OBJECT_INVALID will be returned.
        /// </summary>
        /// <param name="droid">The droid to check</param>
        /// <returns>The controller item or OBJECT_INVALID.</returns>
        uint GetControllerItem(uint droid);

        /// <summary>
        /// Updates the controller-backed snapshot for an item currently equipped by a droid.
        /// </summary>
        /// <param name="droid">The droid wearing the item.</param>
        /// <param name="item">The equipped item to serialize.</param>
        void UpdateEquippedItemSnapshot(uint droid, uint item);

        /// <summary>
        /// Loads item property details from a droid's controller item.
        /// </summary>
        /// <param name="controller">The controller item to read from.</param>
        /// <returns>Droid item property details.</returns>
        DroidItemPropertyDetails LoadDroidItemPropertyDetails(uint controller);

        /// <summary>
        /// Loads item property details from a droid part item.
        /// </summary>
        /// <param name="item">The part item to read from</param>
        /// <returns>Droid part item property details</returns>
        DroidPartItemPropertyDetails LoadDroidPartItemPropertyDetails(uint item);

        /// <summary>
        /// Retrieves the droid assigned to a player.
        /// Returns OBJECT_INVALID if a droid is not assigned.
        /// </summary>
        /// <param name="player">The player to retrieve from</param>
        /// <returns>The droid object or OBJECT_INVALID.</returns>
        uint GetDroid(uint player);

        /// <summary>The controller inventory key a droid item waits under until it can be restored into a slot.</summary>
        string GetPendingItemRestoreKey(InventorySlot slot, string id);

        /// <summary>
        /// Loads constructed droid information stored as a local variable on the controller item.
        /// If this doesn't exist, a new object will be returned.
        /// </summary>
        /// <param name="controller">The controller item to read from.</param>
        /// <returns>A ConstructedDroid object.</returns>
        ConstructedDroid LoadConstructedDroid(uint controller);

        /// <summary>
        /// Saves constructed droid information onto a local variable on the controller item.
        /// </summary>
        /// <param name="controller">The controller item to write to.</param>
        /// <param name="constructedDroid">The constructed droid data to save.</param>
        void SaveConstructedDroid(uint controller, ConstructedDroid constructedDroid);

        void SaveInstructions(uint controller, ConstructedDroid constructedDroid);

        /// <summary>
        /// The personality that speaks a droid's phrases, from the table built at module load.
        /// </summary>
        /// <param name="type">The personality type saved on the droid.</param>
        IDroidPersonality GetPersonality(DroidPersonalityType type);
    }
}
