using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Foundation;
using static SWLOR.Game.Server.Domain.Foundation.StoredObjectData;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

internal static partial class StoredObjectMigrations
{
    /// <summary>Saved-data rule of <see cref="StaleEconomyFlagMigration"/> for one stored item or creature.</summary>
    internal static bool MigrateStaleEconomyFlagData(string original, out string migrated)
    {
        migrated = original;
        if (string.IsNullOrWhiteSpace(original)) return false;
        var document = new StoredObjectData(Convert.FromBase64String(original));
        if (document.FileType is not ("UTI " or "UTC " or "BIC "))
            throw new InvalidDataException($"Unsupported stored object type '{document.FileType}'.");
        if (!RemoveStaleEconomyFlags(document.Root, !document.IsCreature, new HashSet<Node>())) return false;
        migrated = document.Serialize();
        return true;
    }

    /// <summary>
    /// Removes the stale <see cref="ItemService.NoEconomyVariable"/> local from an item, the items inside it and the items of the
    /// droid saved on it. The emptied local list stays, as the engine saves an item without locals.
    /// </summary>
    internal static bool RemoveStaleEconomyFlags(Node node, bool isItem, HashSet<Node> visited)
    {
        if (!visited.Add(node)) return false;
        var changed = false;
        if (isItem)
        {
            if (StaleEconomyFlagMigration.HasStaleFlag(ReadResRef(node)))
            {
                var variables = node.Fields.SingleOrDefault(x => x.Name == "VarTable" && x.Type == 15);
                changed |= variables?.Children.RemoveAll(variable =>
                    ReadVariableName(variable) == ItemService.NoEconomyVariable && ReadInteger(variable, "Type") == 1) > 0;
            }
            var droid = FindLocal(node, ConstructedDroidVariable, 3);
            if (droid != null)
            {
                var original = ReadText(droid);
                var migrated = HeadgearSlotMigration.MigrateDroid(original,
                    data => MigrateStaleEconomyFlagData(data, out var result) ? result : data, repairHeadgear: false);
                if (original != migrated)
                {
                    WriteText(droid, migrated);
                    changed = true;
                }
            }
        }
        foreach (var list in node.Fields.Where(IsInventoryList))
        foreach (var item in list.Children)
            changed |= RemoveStaleEconomyFlags(item, true, visited);
        return changed;
    }
}
