using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The bank terminal waypoints of each player property bank area, which the bank property layout records as it spawns a
    /// terminal at each. Static callers reach the container's instance through <c>GameServices.BankWaypoint</c>.
    /// </summary>
    public interface IBankWaypointService
    {
        /// <summary>Records a bank terminal waypoint of <paramref name="area"/>, once.</summary>
        void AddBankWaypoint(uint area, uint waypoint);

        /// <summary>The bank terminal waypoints recorded for <paramref name="area"/>, in the order they were recorded.</summary>
        IReadOnlyList<uint> GetBankWaypoints(uint area);
    }
}
