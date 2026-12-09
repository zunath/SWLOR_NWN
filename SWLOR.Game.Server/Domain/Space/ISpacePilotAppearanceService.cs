using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The pilot's stand-in seated in the ship's interior and the character's own appearance put back on leaving space mode. A
    /// part of <c>Space</c>.
    /// </summary>
    public interface ISpacePilotAppearanceService
    {
        /// <summary>Leaves a seated copy of the player, named "Pilot", at the pilot location in the ship's interior.</summary>
        void ClonePlayerAndSit(uint player, Location pilotLocation);

        /// <summary>
        /// Restores a player's character appearance after leaving space mode.
        /// If the stored appearance is missing or was corrupted to a ship appearance,
        /// it is repaired from the racial default and saved onto the provided entity.
        /// </summary>
        /// <param name="player">The player whose appearance will be restored.</param>
        /// <param name="dbPlayer">The player entity. Mutated if the stored appearance needs repair; the caller is responsible for persisting it.</param>
        void RestoreCharacterAppearance(uint player, Player dbPlayer);

        /// <summary>Destroys the pilot's seated stand-in in the ship's interior.</summary>
        void DestroyPilotClone(uint player);
    }
}
