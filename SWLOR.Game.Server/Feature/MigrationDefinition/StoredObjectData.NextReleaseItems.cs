using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

internal sealed partial class StoredObjectData
{
    /// <summary>Saved-data rules of <see cref="NextReleaseItemMigration"/> for one stored item or creature.</summary>
    internal static bool MigrateNextReleaseItemData(string original, out string migrated)
    {
        migrated = original;
        if (string.IsNullOrWhiteSpace(original)) return false;
        var document = new StoredObjectData(Convert.FromBase64String(original));
        if (document.FileType is not ("UTI " or "UTC " or "BIC "))
            throw new InvalidDataException($"Unsupported stored object type '{document.FileType}'.");
        if (!MigrateNextReleaseItems(document.Root, !document.IsCreature, new HashSet<Node>())) return false;
        migrated = document.Serialize();
        return true;
    }

    /// <summary>
    /// Applies every item rule of the next release to an item, the items inside it and the items of the droid saved on
    /// it: <see cref="RemoveStaleEconomyFlag"/> and <see cref="RepairFood"/>.
    /// </summary>
    internal static bool MigrateNextReleaseItems(Node node, bool isItem, HashSet<Node> visited)
    {
        if (!visited.Add(node)) return false;
        var changed = false;
        if (isItem)
        {
            changed |= RemoveStaleEconomyFlag(node);
            changed |= RepairFood(node);
            var droid = FindLocal(node, ConstructedDroidVariable, 3);
            if (droid != null)
            {
                var original = ReadText(droid);
                var migrated = HeadgearSlotMigration.MigrateDroid(original,
                    data => MigrateNextReleaseItemData(data, out var result) ? result : data, repairHeadgear: false);
                if (original != migrated)
                {
                    WriteText(droid, migrated);
                    changed = true;
                }
            }
        }
        foreach (var list in node.Fields.Where(IsInventoryList))
        foreach (var item in list.Children)
            changed |= MigrateNextReleaseItems(item, true, visited);
        return changed;
    }
}
