using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.Feature;

/// <summary>
/// Removes the <see cref="Item.NoEconomyVariable"/> local from copies of blueprints that carried it by mistake.
/// The combat upgrade flagged the Perfect slicing supplies as unobtainable, so every copy created after it kept the
/// flag while older copies had none. NWN only stacks items whose locals match, so the two kinds never stacked.
/// The blueprints no longer carry the flag; this clears it from saved copies when they enter an inventory
/// (login, trades, bank, storage and market withdrawals), so every copy stacks again.
/// </summary>
public static class StaleEconomyFlagCleanup
{
    /// <summary>Blueprints that once carried <see cref="Item.NoEconomyVariable"/> and no longer do.</summary>
    public static readonly IReadOnlySet<string> Resrefs = new HashSet<string>
    {
        "lth_perfect",
        "fiberp_perfect",
        "elec_perfect",
    };

    /// <summary>Whether an item with this resref and saved flag value still carries the stale flag.</summary>
    public static bool HasStaleFlag(string resref, int flag) => flag != 0 && Resrefs.Contains(resref);

    [NWNEventHandler(ScriptName.OnModuleAcquire)]
    public static void OnAcquire() => ClearItemAndContents(GetModuleItemAcquired());

    [NWNEventHandler(ScriptName.OnModuleEnter)]
    public static void OnEnter()
    {
        var player = GetEnteringObject();
        if (!GetIsPC(player))
            return;

        var items = new List<uint>();
        for (var item = GetFirstItemInInventory(player); GetIsObjectValid(item); item = GetNextItemInInventory(player))
            items.Add(item);
        foreach (var item in items)
            ClearItemAndContents(item);
    }

    /// <summary>Clears the stale flag from an item and, for a bag, from every item inside it.</summary>
    public static void ClearItemAndContents(uint item)
    {
        if (!GetIsObjectValid(item))
            return;

        if (HasStaleFlag(GetResRef(item), GetLocalInt(item, Item.NoEconomyVariable)))
            DeleteLocalInt(item, Item.NoEconomyVariable);

        if (!GetHasInventory(item))
            return;

        var contents = new List<uint>();
        for (var content = GetFirstItemInInventory(item); GetIsObjectValid(content); content = GetNextItemInInventory(item))
            contents.Add(content);
        foreach (var content in contents)
            ClearItemAndContents(content);
    }
}
