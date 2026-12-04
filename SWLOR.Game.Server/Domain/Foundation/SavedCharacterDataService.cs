using System;
using System.Collections.Generic;
using NWNXLib = NWN.Native.API.NWNXLib;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// Game data player migrations read while upgrading saved characters on worker threads. <see cref="Load()"/>
/// reads it from the 2DAs on the main thread before any character is upgraded.
/// </summary>
public sealed class SavedCharacterDataService : ISavedCharacterDataService
{
    private readonly ISavedEquipmentStatEffects _equipmentStatEffects;
    private readonly ISavedCharacterCacheWarmup _cacheWarmup;
    private IReadOnlyDictionary<int, (int Width, int Height)> _inventorySizes;
    private IReadOnlyDictionary<int, (int CostTable, int Param1Table)> _propertyDefinitions;

    public SavedCharacterDataService(ISavedEquipmentStatEffects equipmentStatEffects, ISavedCharacterCacheWarmup cacheWarmup)
    {
        _equipmentStatEffects = equipmentStatEffects;
        _cacheWarmup = cacheWarmup;
    }

    /// <summary>Inventory grid of a container item, in item cells.</summary>
    public int ContainerWidth { get; private set; } = 7;
    public int ContainerHeight { get; private set; } = 5;

    public bool IsLoaded => _inventorySizes != null && _propertyDefinitions != null;

    /// <summary>Main thread only: reads baseitems.2da inventory sizes and itempropdef.2da tables.</summary>
    public void Load()
    {
        var sizes = new Dictionary<int, (int, int)>();
        for (var row = 0; row < Get2DARowCount("baseitems"); row++)
        {
            if (int.TryParse(Get2DAString("baseitems", "InvSlotWidth", row), out var width) &&
                int.TryParse(Get2DAString("baseitems", "InvSlotHeight", row), out var height) && width > 0 && height > 0)
                sizes[row] = (width, height);
        }
        var definitions = new Dictionary<int, (int, int)>();
        for (var row = 0; row < Get2DARowCount("itempropdef"); row++)
        {
            definitions[row] = (ParseTable(Get2DAString("itempropdef", "CostTableResRef", row)),
                ParseTable(Get2DAString("itempropdef", "Param1ResRef", row)));
        }
        // These caches fill on first use; fill them before worker threads read them.
        _cacheWarmup.FillCaches();

        var storage = GetObjectByTag("TEMP_ITEM_STORAGE");
        // Container items all share one inventory grid; measure it from a bag.
        var bag = CreateItemOnObject("bag_b", storage);
        var repository = NWNXLib.g_pAppManager.m_pServerExoApp.GetItemByGameObjectID(bag)?.m_pItemRepository
            ?? throw new InvalidOperationException("A container could not be created to measure its inventory.");
        ContainerWidth = repository.m_nWidth;
        ContainerHeight = repository.m_nHeight;
        DestroyObject(bag);
        Load(sizes, definitions);
    }

    /// <summary>Supplies the data directly, for tests and for callers that read it elsewhere.</summary>
    public void Load(IReadOnlyDictionary<int, (int Width, int Height)> inventorySizes,
        IReadOnlyDictionary<int, (int CostTable, int Param1Table)> propertyDefinitions)
    {
        _inventorySizes = inventorySizes;
        _propertyDefinitions = propertyDefinitions;
    }

    // An empty 2DA cell ("****") saves as 255, as the engine stores a property without that table.
    private static int ParseTable(string value) => int.TryParse(value, out var table) ? table : byte.MaxValue;

    public (int Width, int Height) GetInventorySize(BaseItem baseItem)
    {
        if (_inventorySizes == null)
            throw new InvalidOperationException("Saved character data is not loaded.");
        return _inventorySizes.TryGetValue((int)baseItem, out var size)
            ? size
            : throw new InvalidOperationException($"No inventory size is known for base item {baseItem}.");
    }

    public (int CostTable, int Param1Table) GetPropertyDefinition(ItemPropertyType type)
    {
        if (_propertyDefinitions == null)
            throw new InvalidOperationException("Saved character data is not loaded.");
        return _propertyDefinitions.TryGetValue((int)type, out var definition)
            ? definition
            : throw new InvalidOperationException($"No item property definition is known for {type}.");
    }

    public void ApplyEquipmentStats(SavedCharacter character, SavedItem item, ItemPropertyType type, int subtype, int amount, bool isAdding) =>
        _equipmentStatEffects.Apply(character, item, type, subtype, amount, isAdding);
}
