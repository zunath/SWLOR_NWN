using System.Collections.Generic;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// Game data player migrations read while upgrading saved characters on worker threads, and the record effects of the
/// items a migration changes. Part of the migration service (<c>GameServices.SavedCharacterData</c>).
/// </summary>
public interface ISavedCharacterDataService
{
    /// <summary>Inventory grid of a container item, in item cells.</summary>
    int ContainerWidth { get; }
    int ContainerHeight { get; }

    bool IsLoaded { get; }

    /// <summary>Main thread only: reads baseitems.2da inventory sizes and itempropdef.2da tables.</summary>
    void Load();

    /// <summary>Supplies the data directly, for tests and for callers that read it elsewhere.</summary>
    void Load(IReadOnlyDictionary<int, (int Width, int Height)> inventorySizes,
        IReadOnlyDictionary<int, (int CostTable, int Param1Table)> propertyDefinitions);

    (int Width, int Height) GetInventorySize(BaseItem baseItem);

    (int CostTable, int Param1Table) GetPropertyDefinition(ItemPropertyType type);

    /// <summary>Applies one property amount of an equipped item to the character's record.</summary>
    void ApplyEquipmentStats(SavedCharacter character, SavedItem item, ItemPropertyType type, int subtype, int amount, bool isAdding);
}
