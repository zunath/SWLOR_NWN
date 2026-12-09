using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// The ship target a creature has selected: set, read and cleared, picked by clicking a ship or a space object. A part of
    /// <c>Space</c>.
    /// </summary>
    public interface ISpaceTargetService
    {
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

        void TargetSpaceObject();
    }
}
