using System.Collections.Generic;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// Loads the ship lists shown in ship management. Static callers reach the container's instance of this interface through
    /// <c>GameServices.PlayerShipAccess</c>.
    /// </summary>
    public interface IPlayerShipAccessService
    {
        /// <summary>
        /// Retrieves every ship registered to a player.
        /// </summary>
        /// <param name="playerId">The player's Id.</param>
        /// <returns>All ships owned by the player.</returns>
        List<PlayerShip> GetOwnedShips(string playerId);

        /// <summary>
        /// Retrieves the property Ids a player holds permission records on, minus the properties of ships they own.
        /// Load this once and page through it with <see cref="GetSharedShipsPage"/>.
        /// </summary>
        /// <param name="playerId">The player's Id.</param>
        /// <returns>The candidate property Ids of ships shared with the player.</returns>
        List<string> GetSharedPropertyIds(string playerId);

        /// <summary>
        /// Retrieves one page of the shared ships behind <paramref name="sharedPropertyIds"/>, sorted by name.
        /// Only starships that exist and are not queued for deletion are counted.
        /// </summary>
        /// <param name="sharedPropertyIds">The Ids from <see cref="GetSharedPropertyIds"/>.</param>
        /// <param name="pageIndex">The zero-based page. A page past the end returns the last page.</param>
        /// <param name="pageSize">The number of ships per page.</param>
        /// <param name="totalCount">The number of shared ships across all pages.</param>
        /// <returns>The page's ships with their properties.</returns>
        List<(PlayerShip Ship, WorldProperty Property)> GetSharedShipsPage(
            IReadOnlyCollection<string> sharedPropertyIds,
            int pageIndex,
            int pageSize,
            out int totalCount);

        /// <summary>
        /// Deletes a player's permission records on a ship someone else owns, including the ship's storage
        /// categories, so the ship leaves their shared list. Owners keep their permissions.
        /// </summary>
        /// <param name="playerId">The player's Id.</param>
        /// <param name="ship">The ship to leave.</param>
        /// <returns>The number of permission records deleted.</returns>
        int RemoveSharedAccess(string playerId, PlayerShip ship);
    }
}
