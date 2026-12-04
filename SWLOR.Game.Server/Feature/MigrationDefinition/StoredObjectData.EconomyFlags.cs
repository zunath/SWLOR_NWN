using System.Linq;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

internal sealed partial class StoredObjectData
{
    /// <summary>
    /// Saved-data rule of <see cref="StaleEconomyFlagMigration"/> for one item: removes the stale
    /// <see cref="Item.NoEconomyVariable"/> local. The emptied local list stays, as the engine saves an item without locals.
    /// </summary>
    internal static bool RemoveStaleEconomyFlag(Node item)
    {
        if (!StaleEconomyFlagMigration.HasStaleFlag(ReadResRef(item))) return false;
        var variables = item.Fields.SingleOrDefault(x => x.Name == "VarTable" && x.Type == 15);
        return variables?.Children.RemoveAll(variable =>
            ReadVariableName(variable) == Item.NoEconomyVariable && ReadInteger(variable, "Type") == 1) > 0;
    }
}
