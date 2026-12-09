using System.Collections.Frozen;
using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// Moves incubation enzymes from their 2x2 base items to the 1x1 <see cref="BaseItem.Enzyme"/>, with the model that
/// selects each color's inventory icon (<c>iit_enzyme_NNN</c>), and updates building icons, Sandstorm Gaderffii looks
/// (<see cref="GaderffiiAppearanceMigration"/>) and retired appearances (<see cref="RetiredAppearanceMigration"/>) in the
/// same saved-data visit.
/// </summary>
public static class EnzymeBaseItemMigration
{
    private static readonly FrozenDictionary<string, (BaseItem Previous, int Model)> Enzymes = new Dictionary<string, (BaseItem Previous, int Model)>(StringComparer.OrdinalIgnoreCase)
    {
        ["hydrolase_blue"] = (BaseItem.Electronics5, 1),
        ["hydrolase_orange"] = (BaseItem.Electronics5, 2),
        ["hydrolase_purple"] = (BaseItem.Electronics5, 3),
        ["hydrolase_red"] = (BaseItem.Electronics5, 4),
        ["hydrolase_white"] = (BaseItem.Electronics5, 5),
        ["lyase_black"] = (BaseItem.Electronics5, 6),
        ["lyase_blue"] = (BaseItem.Electronics5, 7),
        ["lyase_green"] = (BaseItem.Electronics5, 8),
        ["lyase_orange"] = (BaseItem.Electronics5, 9),
        ["lyase_red"] = (BaseItem.Electronics5, 10),
        ["isomerase_blue"] = (BaseItem.Electronics4, 11),
        ["isomerase_green"] = (BaseItem.Electronics4, 12),
        ["isomerase_orange"] = (BaseItem.Electronics4, 13),
        ["isomerase_red"] = (BaseItem.Electronics4, 14),
        ["isomerase_yellow"] = (BaseItem.Electronics4, 15),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);


    public static bool MigrateSavedObject(string original, out string migrated) =>
        StoredObjectMigrations.MigrateEnzymeData(original, out migrated);

    /// <summary>
    /// Updates enzyme sizes, building icons, Gaderffii looks and retired appearances on the character and its carried,
    /// worn and nested items.
    /// </summary>
    internal static void MigrateCharacter(SavedCharacter character)
    {
        var visited = new HashSet<StoredObjectData.Node>();
        // A character saved in space has its ship's appearance; its head belongs to the species on its record.
        StoredObjectMigrations.MigrateRetiredAppearances(character.Root, false,
            RetiredAppearanceMigration.SpeciesAppearance(character.ReadInteger("Appearance_Type"), character.Record));
        StoredObjectMigrations.MigrateEnzymeNode(character.Root, false, visited);
        // Items waiting in overflow storage hang off the character separately from its inventory lists.
        foreach (var item in character.Carried.Concat(character.Equipped))
            StoredObjectMigrations.MigrateEnzymeNode(item.Node, true, visited);
    }

    /// <summary>True for an enzyme still on its 2x2 base item; <paramref name="model"/> is its new appearance.</summary>
    internal static bool TryGetConversion(string resref, BaseItem baseItem, out int model)
    {
        model = 0;
        if (resref == null || !Enzymes.TryGetValue(resref, out var enzyme) || enzyme.Previous != baseItem)
            return false;
        model = enzyme.Model;
        return true;
    }
}
