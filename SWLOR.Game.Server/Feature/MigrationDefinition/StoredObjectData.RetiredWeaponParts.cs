using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

internal sealed partial class StoredObjectData
{
    /// <summary>
    /// Moves a saved weapon off each <see cref="RetiredWeaponParts"/> part onto its replacement, and the part the
    /// appearance editor remembered as the weapon's own (<see cref="WeaponOriginalParts"/>) with it. Nested items are
    /// the caller's to visit.
    /// </summary>
    internal static bool MigrateRetiredWeaponParts(Node item)
    {
        var baseItem = ReadBaseItem(item);
        var changed = false;
        foreach (var ((type, part, retired), replacement) in RetiredWeaponParts.Replacements)
        {
            if (type != baseItem) continue;
            var label = "ModelPart" + ((int)part + 1);
            if (ReadPart(item, label) == retired)
            {
                WritePart(item, label, replacement);
                changed = true;
            }

            var remembered = WeaponOriginalParts.VariablePrefix + (int)part;
            if (ReadLocalInteger(item, remembered) == RetiredWeaponParts.EditorId(retired))
            {
                WriteLocalInteger(item, remembered, RetiredWeaponParts.EditorId(replacement));
                changed = true;
            }
        }
        return changed;
    }
}
