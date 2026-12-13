using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.PropertyService
{
    /// <summary>
    /// Opens a starship interior's unlocked doors when the interior is created. A player who clicks a spot or a console
    /// behind a closed door walks up to the door and stops, because the client plans the walk to end there, so crew heading
    /// for a bridge console would stop at the bridge door. With the doors open, walks path straight through. Locked doors
    /// stay shut, and a player can still close any door.
    /// </summary>
    public static class StarshipInteriorDoors
    {
        /// <summary>
        /// Opens every closed, unlocked door in the area.
        /// </summary>
        /// <param name="area">The starship interior instance.</param>
        public static void OpenUnlocked(uint area)
        {
            for (var door = GetFirstObjectInArea(area, ObjectType.Door);
                 GetIsObjectValid(door);
                 door = GetNextObjectInArea(area, ObjectType.Door))
            {
                if (GetLocked(door) || GetIsOpen(door))
                    continue;

                var target = door;
                AssignCommand(target, () => ActionOpenDoor(target));
            }
        }
    }
}
