using System.Collections.Generic;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// The live twin of the saved-data conversion of retired ship deeds and modules (<see cref="LegacySpaceItemConversion"/>),
/// for items a player picks up from a stale copy after the upgrade: the item is saved, converted the same way and
/// loaded back in its place. A configuration module is destroyed and its value paid to the player.
/// </summary>
internal static class LegacySpaceItemMigration
{
    /// <summary>
    /// Converts the retired items an object holds (or the object itself, when it is an item).
    /// <paramref name="replacedRoot"/> is true when the object itself was replaced or destroyed.
    /// </summary>
    public static bool MigrateObject(uint obj, out bool replacedRoot)
    {
        replacedRoot = false;
        if (!GetIsObjectValid(obj))
            return false;
        if (GetObjectType(obj) == ObjectType.Item && LegacySpaceItemCatalog.IsLegacySpaceItem(GetResRef(obj)))
        {
            replacedRoot = MigrateItem(obj);
            return replacedRoot;
        }
        if (!GetHasInventory(obj))
            return false;

        // Replacing an item moves the native inventory cursor, so take every entry first.
        var inventory = new List<uint>();
        for (var item = GetFirstItemInInventory(obj); GetIsObjectValid(item); item = GetNextItemInInventory(obj))
            inventory.Add(item);
        var changed = false;
        foreach (var item in inventory)
            changed |= MigrateObject(item, out _);
        return changed;
    }

    private static bool MigrateItem(uint item)
    {
        var holder = GetItemPossessor(item, true);
        var owner = GetItemPossessor(item);
        var player = GetIsPC(owner) && !GetIsDM(owner) ? owner : OBJECT_INVALID;
        if (!GetIsObjectValid(holder) || !GetIsObjectValid(owner))
            return false;

        var resref = GetResRef(item);

        if (LegacySpaceItemCatalog.TryGetConfigurationModule(resref, out var credits))
        {
            using var disposal = new MigrationItemDisposal();
            var name = GetName(item);
            disposal.Remove(item);
            if (GetIsObjectValid(player))
            {
                GiveGoldToCreature(player, credits);
                SendMessageToPC(player, $"{name} was retired, since ship roles are now built into each hull. You received {credits} credits for it.");
            }
            return true;
        }

        if (!LegacySpaceItemBlueprints.IsLoaded)
            LegacySpaceItemBlueprints.Load();
        var tally = new LegacySpaceItemTally();
        if (!StoredObjectData.MigrateLegacySpaceItems(ObjectPlugin.Serialize(item), out var migrated, tally))
            return false;
        var oldName = GetName(item);
        if (!TryReplace(item, holder, () => ObjectPlugin.Deserialize(migrated), ObjectPlugin.AcquireItem))
            return false;

        if (GetIsObjectValid(player))
        {
            SendMessageToPC(player, $"{oldName} was converted to {tally.RootReplacement.Name}.");
            if (tally.HullDesigns.Count > 0)
            {
                var playerId = GetObjectUUID(player);
                var dbPlayer = DB.Get<Player>(playerId);
                if (dbPlayer != null && LegacySpaceItemSweep.Pay(dbPlayer, 0, tally.HullDesigns))
                    DB.Set(dbPlayer);
            }
        }
        return true;
    }

    // A failed conversion must leave the original in its holder for the next login or pickup.
    // Even a valid ground copy could be lost to another player or a server restart.
    internal static bool TryReplace(uint original, uint holder, Func<uint> deserialize, Func<uint, uint, bool> acquire)
    {
        var replacement = OBJECT_INVALID;
        var committed = false;
        try
        {
            replacement = deserialize();
            if (!GetIsObjectValid(replacement))
                return false;

            // AcquireItem can return success after displacing another item from a full inventory.
            if (GetObjectType(holder) == ObjectType.Creature && !Item.FitsInInventory(holder, replacement))
                return false;
            if (GetObjectType(holder) == ObjectType.Item && !PlayerEquipmentStorage.FitsInBag(holder, replacement))
                return false;

            if (!acquire(holder, replacement) || GetItemPossessor(replacement, true) != holder)
                return false;

            using var disposal = new MigrationItemDisposal();
            disposal.Remove(original);
            committed = true;
            return true;
        }
        catch (Exception exception)
        {
            Log.Write(LogGroup.Error, $"Could not replace space item {original}: {exception.Message}");
            return false;
        }
        finally
        {
            if (!committed && GetIsObjectValid(replacement))
                DestroyObject(replacement);
        }
    }
}
