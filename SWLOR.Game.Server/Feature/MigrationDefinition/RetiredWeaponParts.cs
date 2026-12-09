using System.Collections.Generic;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// Weapon parts removed from the haks because another part has the same geometry and textures, and the part
/// that replaces each. Saved items hold a weapon part as model * 10 + color (middle part 42 is
/// <c>wswgs_m_042</c>); the appearance editor shows it as color * 100 + model (204).
/// </summary>
public static class RetiredWeaponParts
{
    /// <summary>The replacement for each retired part, by base item, part slot and retired saved value.</summary>
    public static IReadOnlyDictionary<(BaseItem BaseItem, AppearanceWeapon Part, int Retired), int> Replacements { get; } =
        new Dictionary<(BaseItem, AppearanceWeapon, int), int>
        {
            [(BaseItem.GreatSword, AppearanceWeapon.Middle, 42)] = 101, // Disc Guard (editor 204) becomes Disc Plate (110).
            [(BaseItem.GreatSword, AppearanceWeapon.Top, 104)] = 44, // Saw Blade (editor 410) becomes Serrated Saw (404).
        };

    /// <summary>The appearance editor's ID (color * 100 + model) of a saved weapon part (model * 10 + color).</summary>
    public static int EditorId(int savedPart) => savedPart % 10 * 100 + savedPart / 10;
}
