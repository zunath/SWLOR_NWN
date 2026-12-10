using static SWLOR.Game.Server.Composition.GameServices;
using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Enumeration;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Writes the loot audit log: each item a player takes from a corpse, container, creature, or the ground, each item
    /// staff take out of a player's inventory, and each item a loot table puts straight into a player's inventory, with who
    /// took it and where it came from. Items players hand to each other, purchases, storage, and items moved between a
    /// player and their own associates are not loot and are not recorded.
    /// </summary>
    public static class LootAudit
    {
        /// <summary>
        /// Ground pickups described before each NWNX acquisition, written once the engine reports it succeeded. NWNX
        /// signals the before and after events around the same engine call, so acquisitions started inside another one's
        /// scripts finish first and the stack unwinds in order. A null entry marks an acquisition that is not a ground pickup.
        /// </summary>
        private static readonly Stack<(uint Acquirer, string Entry)> _pendingEntries = new();

        private const string CreditsResref = "nw_it_gold001";

        /// <summary>
        /// Describes an item a player is picking up off the ground while it still lies there: once picked up, where it
        /// lay is gone, and a stack merged into one the player carries reports the merged quantity.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemAcquireBefore)]
        public static void BeforeAcquire()
        {
            string entry = null;
            try
            {
                var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
                var giver = StringToObject(EventsPlugin.GetEventData("GIVER"));
                entry = BuildGroundEntry(OBJECT_SELF, item, giver);
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Could not describe an item acquisition for the loot audit: {ex}");
            }
            finally
            {
                _pendingEntries.Push((OBJECT_SELF, entry));
            }
        }

        /// <summary>
        /// Writes the entry described before this acquisition if the item reached the player.
        /// </summary>
        [NWNEventHandler(ScriptName.OnItemAcquireAfter)]
        public static void AfterAcquire()
        {
            if (_pendingEntries.Count == 0)
                return;

            var (acquirer, entry) = _pendingEntries.Pop();
            if (acquirer != OBJECT_SELF)
            {
                // The events did not pair up. Drop what is pending rather than credit loot to the wrong player.
                Log.Write(LogGroup.Error, "Loot audit acquire events did not pair up; pending loot entries were dropped.");
                _pendingEntries.Clear();
                return;
            }

            if (entry != null && EventsPlugin.GetEventData("RESULT") == "1")
            {
                Log.Write(LogGroup.Loot, entry);
            }
        }

        /// <summary>
        /// Records an item a loot table created directly in a player's inventory, such as mining, prospecting, and
        /// scavenging finds. Loot created in a corpse or container is recorded when a player takes it instead.
        /// </summary>
        /// <param name="source">The object whose loot table produced the item.</param>
        /// <param name="receiver">The object the item was created on.</param>
        /// <param name="lootTableName">The loot table the item came from.</param>
        /// <param name="item">The created item. Credits become gold and leave no item.</param>
        /// <param name="resref">The resref the loot table picked.</param>
        /// <param name="quantity">The quantity the loot table rolled.</param>
        public static void RecordLootTableItem(uint source, uint receiver, string lootTableName, uint item, string resref, int quantity)
        {
            // A failed creation (a full inventory) gave the player nothing. Only credits leave no item when they succeed.
            if (!IsPlayerSide(receiver) || (!GetIsObjectValid(item) && resref != CreditsResref))
                return;

            try
            {
                // Credits are added to the player's gold and leave no item behind.
                var name = GetIsObjectValid(item) ? GetName(item) : resref == CreditsResref ? "Credits" : resref;
                var tag = GetIsObjectValid(item) ? GetTag(item) : string.Empty;
                Log.Write(LogGroup.Loot,
                    $"{AuditDescription.DescribeActor(receiver)} received '{name}' x{quantity} (Resref={resref}, Tag={tag})" +
                    $" from loot table '{lootTableName}' of {AuditDescription.DescribeObject(source)}");
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Could not write the loot audit entry for loot table '{lootTableName}': {ex}");
            }
        }

        /// <summary>
        /// Records an item a player took out of a container, a corpse, or a creature's inventory. The module event covers
        /// every such move, including the inventory windows players and DMs drag items out of, which raise no NWNX acquire
        /// event. It runs after the move, so it knows where the item came from but not where a ground item lay.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleAcquire)]
        public static void RecordTake()
        {
            try
            {
                var entry = BuildTakeEntry(
                    GetModuleItemAcquiredBy(),
                    GetModuleItemAcquired(),
                    GetModuleItemAcquiredFrom(),
                    GetModuleItemAcquiredStackSize());
                if (entry != null)
                {
                    Log.Write(LogGroup.Loot, entry);
                }
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Could not describe an item taken for the loot audit: {ex}");
            }
        }

        /// <summary>
        /// Builds the entry for an item a player is picking up off the ground, or null for any other acquisition. Items
        /// taken from a holder are recorded by <see cref="RecordTake"/>, and items created or restored by scripts
        /// (crafting, purchases, bank withdrawals) are in no area.
        /// </summary>
        /// <param name="acquirer">The creature acquiring the item.</param>
        /// <param name="item">The item being acquired.</param>
        /// <param name="giver">What held the item, or OBJECT_INVALID.</param>
        private static string BuildGroundEntry(uint acquirer, uint item, uint giver)
        {
            if (!IsPlayerSide(acquirer) ||
                !GetIsObjectValid(item) ||
                GetIsObjectValid(giver) ||
                GetIsObjectValid(GetItemPossessor(item)) ||
                !GetIsObjectValid(GetArea(item)))
            {
                return null;
            }

            return $"{AuditDescription.DescribeActor(acquirer)} took {AuditDescription.DescribeItem(item)} " +
                   $"from the ground in {AuditDescription.DescribePlace(item)}";
        }

        /// <summary>
        /// Builds the entry for an item taken out of a container, a corpse, or a creature's inventory, or a bag in one of
        /// them, or null when it is not loot.
        /// </summary>
        /// <param name="acquirer">The creature that received the item.</param>
        /// <param name="item">The item received.</param>
        /// <param name="from">The container, creature, or bag the item came from, or OBJECT_INVALID.</param>
        /// <param name="quantity">The quantity received, before it merged into a stack the receiver carries, or 0 for a trade.</param>
        private static string BuildTakeEntry(uint acquirer, uint item, uint from, int quantity)
        {
            var taker = GetControllingPlayer(acquirer);
            if (!GetIsObjectValid(taker) || !GetIsObjectValid(item) || !GetIsObjectValid(from))
                return null;

            var source = DescribeSource(taker, from);
            if (source == null)
                return null;

            // A completed trade reports no stack size; the traded item arrives whole.
            if (quantity <= 0)
                quantity = GetItemStackSize(item);

            return $"{AuditDescription.DescribeActor(acquirer)} took {AuditDescription.DescribeItem(item, quantity)} from {source}";
        }

        /// <summary>
        /// Describes where a taken item came from, or null when it is not loot: players hand items to each other and to
        /// their own associates freely (staff taking an item from a player is recorded), and store purchases are not loot.
        /// </summary>
        /// <param name="taker">The player or DM who took the item.</param>
        /// <param name="from">The container, creature, or bag the item came from.</param>
        private static string DescribeSource(uint taker, uint from)
        {
            var holder = GetObjectType(from) == ObjectType.Item ? GetItemPossessor(from) : from;
            if (!GetIsObjectValid(holder))
            {
                // A bag lying on the ground.
                return AuditDescription.DescribeObject(from);
            }

            var bag = from != holder ? $"the container '{GetName(from)}' (Resref={GetResRef(from)}) in " : string.Empty;
            var holderType = GetObjectType(holder);
            if (holderType == ObjectType.Creature)
            {
                var owner = GetControllingPlayer(holder);
                if (GetIsObjectValid(owner) && (owner == taker || !IsStaff(taker)))
                    return null;

                return !GetIsObjectValid(owner) || holder == owner
                    ? $"{bag}the inventory of {AuditDescription.DescribeObject(holder)}"
                    : $"{bag}the inventory of {AuditDescription.DescribeObject(holder)}, belonging to {AuditDescription.DescribeActor(owner)}";
            }

            if (holderType == ObjectType.Store)
                return null;

            var corpseBody = holderType == ObjectType.Placeable ? GetLocalObject(holder, LootService.CorpseBodyVariable) : OBJECT_INVALID;
            return GetIsObjectValid(corpseBody)
                ? $"{bag}the corpse of {AuditDescription.DescribeObject(corpseBody)}"
                : $"{bag}{AuditDescription.DescribeObject(holder)}";
        }

        /// <summary>
        /// A DM, or a player whose CD key is authorized for staff commands, including while they play a character.
        /// A player without a CD key cannot be authorized, and the authorization search cannot look up an empty key.
        /// </summary>
        private static bool IsStaff(uint player)
        {
            if (DMPresence.IsControlledByDM(player))
                return true;

            return !string.IsNullOrEmpty(GetPCPublicCDKey(player)) &&
                   (Authorization.GetAuthorizationLevel(player) & (AuthorizationLevel.DM | AuthorizationLevel.Admin)) != 0;
        }

        /// <summary>
        /// A player, DM, DM-possessed creature, or a creature one of them controls, such as a droid or beast.
        /// </summary>
        private static bool IsPlayerSide(uint creature)
        {
            return GetIsObjectValid(GetControllingPlayer(creature));
        }

        /// <summary>
        /// Returns the player or DM avatar in control of a creature: the creature itself for a player or DM avatar, the DM
        /// behind a possessed creature, or the player or DM an associate belongs to. OBJECT_INVALID for anything else.
        /// </summary>
        private static uint GetControllingPlayer(uint creature)
        {
            for (var depth = 0; depth < 4 && GetIsObjectValid(creature); depth++)
            {
                if (GetIsDMPossessed(creature))
                    return DMPresence.GetDM(creature);

                if (GetIsPC(creature) || GetIsDM(creature))
                    return creature;

                creature = GetMaster(creature);
            }

            return OBJECT_INVALID;
        }
    }
}
