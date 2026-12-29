using System.Collections.Generic;
using System.Numerics;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// The baked random spawn points of one area, keyed by the area's resref.
    /// </summary>
    public class AreaWalkmesh: EntityBase
    {
        public AreaWalkmesh()
        {
            WalkPoints = new List<Vector3>();
        }

        public AreaWalkmesh(string areaResref, List<Vector3> walkPoints, List<Vector3> placeableSpawnPoints)
        {
            Id = areaResref;
            WalkPoints = walkPoints;
            PlaceableSpawnPoints = placeableSpawnPoints;
        }

        public List<Vector3> WalkPoints { get; set; }

        /// <summary>
        /// The points that suit placeables, or null when the area has no spawn table and works them out on its
        /// first placeable spawn.
        /// </summary>
        public List<Vector3> PlaceableSpawnPoints { get; set; }
    }
}
