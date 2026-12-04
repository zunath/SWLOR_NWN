using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

internal sealed partial class StoredObjectData
{
    // iprp_costtable row of the Food Bonus property (iprp_foodbonus values are the plain amount).
    private const int FoodBonusCostTable = 45;

    /// <summary>
    /// Saved-data rule of <see cref="FoodItemMigration"/> for one item. A copy made before the fix still has a tag other
    /// than FOOD or a property eating ignores; it is retagged, loses the old blueprint properties and gains the current
    /// Food Bonuses. Food Bonuses of one subtype are summed into one property, as crafting merges them, so bonuses
    /// crafting added stay. A copy without either mark was made after the fix and is left alone.
    /// </summary>
    internal static bool RepairFood(Node item)
    {
        var repair = FoodItemMigration.GetRepair(ReadResRef(item));
        if (repair == null) return false;

        var tag = item.Fields.SingleOrDefault(x => x.Name == "Tag" && x.Type == 10);
        var properties = item.Fields.SingleOrDefault(x => x.Name == "PropertiesList" && x.Type == 15);
        var ignoredProperties = repair.Previous.Where(property => property.Type != ItemPropertyType.FoodBonus).ToList();
        var hasIgnoredProperty = properties != null && ignoredProperties.Any(previous => Matching(properties, previous).Any());
        var isTagged = tag != null && ReadExoString(tag) == FoodItemMigration.FoodTag;
        if (isTagged && !hasIgnoredProperty) return false;

        if (tag == null)
            item.Fields.Add(MakeField(10, "Tag", StringData(FoodItemMigration.FoodTag)));
        else
            tag.Data = StringData(FoodItemMigration.FoodTag);

        if (repair.Previous.Count == 0 && repair.Current.Count == 0) return true;
        if (properties == null)
        {
            properties = MakeField(15, "PropertiesList", children: new List<Node>());
            item.Fields.Add(properties);
        }

        foreach (var previous in repair.Previous)
        {
            if (previous.Type == ItemPropertyType.FoodBonus)
                AdjustFoodBonus(properties, previous.Subtype, -previous.Value);
            else
                properties.Children.RemoveAll(Matching(properties, previous).Contains);
        }
        foreach (var current in repair.Current)
            AdjustFoodBonus(properties, current.Subtype, current.Value);
        NumberListElements(properties);
        return true;
    }

    private static List<Node> Matching(Field properties, FoodRepairProperty match) => properties.Children
        .Where(property => ReadInteger(property, "PropertyName") == (int)match.Type &&
                           ReadInteger(property, "Subtype") == match.Subtype)
        .ToList();

    /// <summary>
    /// Changes the item's Food Bonus of this subtype by the amount, keeping one property that holds the total (the
    /// first one, so its saved fields stay) and removing it when nothing is left.
    /// </summary>
    private static void AdjustFoodBonus(Field properties, int subtype, int amount)
    {
        var matches = Matching(properties, new FoodRepairProperty(ItemPropertyType.FoodBonus, subtype, 0));
        var total = Math.Max(0, matches.Sum(property => ReadInteger(property, "CostValue")) + amount);
        properties.Children.RemoveAll(property => matches.Skip(1).Contains(property));
        if (total == 0)
        {
            if (matches.Count > 0) properties.Children.Remove(matches[0]);
            return;
        }
        if (matches.Count > 0)
        {
            WriteInteger(matches[0], "CostValue", total);
            return;
        }
        properties.Children.Add(new Node
        {
            // ItemPropertyCustom(FoodBonus, subtype, total) as the engine saves it.
            Fields = new List<Field>
            {
                MakeField(2, "PropertyName", BitConverter.GetBytes((int)ItemPropertyType.FoodBonus)),
                MakeField(2, "Subtype", BitConverter.GetBytes(subtype)),
                MakeField(0, "CostTable", BitConverter.GetBytes(FoodBonusCostTable)),
                MakeField(2, "CostValue", BitConverter.GetBytes(total)),
                MakeField(0, "Param1", BitConverter.GetBytes((int)byte.MaxValue)),
                MakeField(0, "Param1Value", BitConverter.GetBytes((int)byte.MaxValue)),
                MakeField(0, "ChanceAppear", BitConverter.GetBytes(100)),
                MakeField(0, "UsesPerDay", BitConverter.GetBytes((int)byte.MaxValue)),
                MakeField(0, "Useable", BitConverter.GetBytes(1)),
                MakeField(10, "CustomTag", StringData(string.Empty)),
            }
        });
    }

    private static string ReadExoString(Field field) => System.Text.Encoding.UTF8.GetString(field.Data.AsSpan(4));
}
