using static SWLOR.Game.Server.Composition.GameServices;
using System.Globalization;
using System.Numerics;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Describes players, objects, areas and locations for audit log entries, so staff can tell from one line
    /// who acted, through which character, where, and on what.
    /// </summary>
    public static class AuditDescription
    {
        /// <summary>
        /// Describes who is behind an actor and how they are acting: on their player character, on their DM avatar,
        /// or possessing a creature. A creature controlled by a player (a droid, beast, or other associate) names its controller.
        /// </summary>
        /// <param name="actor">A player, DM avatar, DM-possessed creature, or associate.</param>
        public static string DescribeActor(uint actor)
        {
            if (!GetIsObjectValid(actor))
                return "nobody";

            if (GetIsDMPossessed(actor))
            {
                var dm = DMPresence.GetDM(actor);
                return $"DM {DescribeIdentity(dm, actor)} possessing {DescribeCreature(actor)}";
            }

            if (GetIsDM(actor))
                return $"DM {DescribeIdentity(actor, actor)} on their DM avatar";

            if (GetIsPC(actor))
                return $"{DescribeIdentity(actor, actor)} on their player character";

            var master = GetMaster(actor);
            return GetIsObjectValid(master)
                ? $"{DescribeObject(actor)} controlled by {DescribeActor(master)}"
                : DescribeObject(actor);
        }

        /// <summary>
        /// Describes any object: its type, name, tag, resref, and where it is. Creatures include their hit points
        /// and who controls them; items include their stack size and who holds them.
        /// </summary>
        /// <param name="target">The object to describe.</param>
        public static string DescribeObject(uint target)
        {
            if (!GetIsObjectValid(target))
                return "none";

            if (GetArea(target) == target)
                return $"Area {DescribeArea(target)}";

            if (GetIsDMPossessed(target))
                return $"{DescribeCreature(target)} possessed by DM {DescribeIdentity(DMPresence.GetDM(target), target)}";

            if (GetIsPC(target))
            {
                var role = GetIsDM(target) ? "DM" : "Player";
                return $"{role} {DescribeIdentity(target, target)}{DescribeHitPoints(target)} at {DescribePlace(target)}";
            }

            var type = GetObjectType(target);
            if (type == ObjectType.Creature)
                return DescribeCreature(target);

            var details = $"{DescribeType(type)} '{GetName(target)}' (Tag={GetTag(target)}, Resref={GetResRef(target)}";

            if (type == ObjectType.Item)
            {
                var possessor = GetItemPossessor(target);
                var where = GetIsObjectValid(possessor)
                    ? $"held by '{GetName(possessor)}' at {DescribePlace(possessor)}"
                    : $"at {DescribePlace(target)}";
                return $"{details}, Quantity={GetItemStackSize(target)}) {where}";
            }

            return $"{details}) at {DescribePlace(target)}";
        }

        /// <summary>
        /// Describes an item as it is right now: name, quantity, resref and tag.
        /// </summary>
        /// <param name="item">The item to describe.</param>
        public static string DescribeItem(uint item)
        {
            return DescribeItem(item, GetIsObjectValid(item) ? GetItemStackSize(item) : 0);
        }

        /// <summary>
        /// Describes an item with a given quantity, such as the part of a stack that was moved.
        /// </summary>
        /// <param name="item">The item to describe.</param>
        /// <param name="quantity">The quantity to report.</param>
        public static string DescribeItem(uint item, int quantity)
        {
            return GetIsObjectValid(item)
                ? $"'{GetName(item)}' x{quantity} (Resref={GetResRef(item)}, Tag={GetTag(item)})"
                : "no item";
        }

        /// <summary>
        /// Describes where an object is: its area and position.
        /// </summary>
        /// <param name="target">The object to locate.</param>
        public static string DescribePlace(uint target)
        {
            return DescribePlace(GetArea(target), GetPosition(target));
        }

        /// <summary>
        /// Describes a location: its area and position. A location that was never set is "none".
        /// </summary>
        /// <param name="location">The location to describe.</param>
        public static string DescribeLocation(Location location)
        {
            if (location == null || location.Handle == IntPtr.Zero)
                return "none";

            return DescribePlace(GetAreaFromLocation(location), GetPositionFromLocation(location));
        }

        /// <summary>
        /// Describes an area by name and resref.
        /// </summary>
        /// <param name="area">The area to describe.</param>
        public static string DescribeArea(uint area)
        {
            return GetIsObjectValid(area)
                ? $"'{GetName(area)}' ({GetResRef(area)})"
                : "no area";
        }

        /// <summary>
        /// Formats a position with two decimals, independent of the server's culture.
        /// </summary>
        /// <param name="position">The position to format.</param>
        public static string DescribePosition(Vector3 position)
        {
            return string.Create(CultureInfo.InvariantCulture, $"({position.X:0.00}, {position.Y:0.00}, {position.Z:0.00})");
        }

        private static string DescribePlace(uint area, Vector3 position)
        {
            return GetIsObjectValid(area)
                ? $"{DescribeArea(area)} {DescribePosition(position)}"
                : "no area";
        }

        /// <summary>
        /// Names a player and the account and CD key behind them. The account and CD key resolve from the creature the
        /// client controls, which is the possessed creature while a DM possesses one.
        /// </summary>
        private static string DescribeIdentity(uint player, uint controlled)
        {
            var playerId = GetIsDM(player) ? string.Empty : $"PlayerId={GetObjectUUID(player)}, ";
            return $"'{GetName(player)}' ({playerId}Account={GetPCPlayerName(controlled)}, CDKey={GetPCPublicCDKey(controlled)})";
        }

        private static string DescribeCreature(uint creature)
        {
            var master = GetMaster(creature);
            var controller = GetIsObjectValid(master) ? $", Master='{GetName(master)}'" : string.Empty;
            return $"Creature '{GetName(creature)}' (Tag={GetTag(creature)}, Resref={GetResRef(creature)}{controller})" +
                   $"{DescribeHitPoints(creature)} at {DescribePlace(creature)}";
        }

        private static string DescribeHitPoints(uint creature)
        {
            var dead = GetIsDead(creature) ? ", dead" : string.Empty;
            return $" [HP {GetCurrentHitPoints(creature)}/{GetMaxHitPoints(creature)}{dead}]";
        }

        private static string DescribeType(ObjectType type)
        {
            return type switch
            {
                ObjectType.Creature => "Creature",
                ObjectType.Item => "Item",
                ObjectType.Placeable => "Placeable",
                ObjectType.Door => "Door",
                ObjectType.Trigger => "Trigger",
                ObjectType.Waypoint => "Waypoint",
                ObjectType.Store => "Store",
                ObjectType.AreaOfEffect => "Area of effect",
                ObjectType.Encounter => "Encounter",
                _ => "Object"
            };
        }
    }
}
