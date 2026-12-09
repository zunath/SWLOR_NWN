using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Economy
{
    /// <summary>
    /// The bank terminal waypoints of each player property bank area. The table and the lines that fill it used to be static on the
    /// bank property layout and moved here unchanged. Like the static table it replaces, it is not carried: a hot reload starts it
    /// empty, and the layout fills it again only when it spawns a bank area.
    /// </summary>
    public class BankWaypointService : IBankWaypointService
    {
        private readonly Dictionary<uint, List<uint>> _bankWaypointsByArea = new();

        public void AddBankWaypoint(uint area, uint waypoint)
        {
            if (!_bankWaypointsByArea.ContainsKey(area))
                _bankWaypointsByArea[area] = new List<uint>();

            if (!_bankWaypointsByArea[area].Contains(waypoint))
            {
                _bankWaypointsByArea[area].Add(waypoint);
            }
        }

        public IReadOnlyList<uint> GetBankWaypoints(uint area)
        {
            return _bankWaypointsByArea.TryGetValue(area, out var waypoints) ? waypoints : Array.Empty<uint>();
        }
    }
}
