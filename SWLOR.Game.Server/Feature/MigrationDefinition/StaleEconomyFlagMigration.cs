using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// The combat upgrade put <see cref="ItemService.NoEconomyVariable"/> on the Perfect slicing supplies, so every copy made since then
/// carries that local and older copies do not. NWN stacks only items whose locals match, so the two kinds never stacked.
/// The blueprints no longer carry it; this removes it from saved copies so every copy stacks again. Server migration 32
/// cleans stored items and craft records, and player migration 27 cleans character files.
/// </summary>
public static class StaleEconomyFlagMigration
{
    private const string PerfectLeather = "lth_perfect";
    private const string PerfectFiberplast = "fiberp_perfect";
    private const string PerfectElectronics = "elec_perfect";

    /// <summary>The blueprints whose saved copies lose the flag.</summary>
    public static IReadOnlyCollection<string> CleanedResrefs => new[] { PerfectLeather, PerfectFiberplast, PerfectElectronics };

    internal static bool HasStaleFlag(string resref) =>
        string.Equals(resref, PerfectLeather, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(resref, PerfectFiberplast, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(resref, PerfectElectronics, StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes the flag from a stored item or creature (base64 GFF), including nested and droid items.</summary>
    public static bool MigrateSavedObject(string original, out string migrated) =>
        StoredObjectData.MigrateStaleEconomyFlagData(original, out migrated);

    /// <summary>Removes the flag from the character's carried, worn, nested and overflow-bound items.</summary>
    internal static void MigrateCharacter(SavedCharacter character)
    {
        var visited = new HashSet<StoredObjectData.Node>();
        foreach (var item in character.Carried.Concat(character.Equipped))
            StoredObjectData.RemoveStaleEconomyFlags(item.Node, true, visited);
    }

    /// <summary>Removes the flag from every stored item and from the items players' craft records hold.</summary>
    internal static void MigrateStoredItems(int version)
    {
        var progress = new ServerMigrationProgress(version,
            ServerMigrationProgress.CountRecords<InventoryItem>(),
            ServerMigrationProgress.CountRecords<MarketItem>(),
            ServerMigrationProgress.CountRecords<WorldPropertyCategory>(),
            ServerMigrationProgress.CountRecords<WorldProperty>(),
            ServerMigrationProgress.CountRecords<ResearchJob>(),
            ServerMigrationProgress.CountRecords<DMCreature>(),
            ServerMigrationProgress.CountRecords<PlayerShip>(),
            ServerMigrationProgress.CountRecords<QuestContract>(),
            ServerMigrationProgress.CountRecords<QuestContractDelivery>(),
            ServerMigrationProgress.CountRecords<OverflowItem>(),
            ServerMigrationProgress.CountRecords<Player>());
        var pass = new ParallelStoredItemPass(progress);
        var changed = 0;
        changed += pass.Process<InventoryItem>(item => Migrate(item.Data, value => item.Data = value));
        changed += pass.Process<MarketItem>(item => Migrate(item.Data, value => item.Data = value));
        changed += pass.Process<WorldPropertyCategory>(category =>
            category.Items?.Values.Aggregate(false, (any, item) => Migrate(item.Data, value => item.Data = value) | any) == true);
        changed += pass.Process<WorldProperty>(property => Migrate(property.SerializedItem, value => property.SerializedItem = value));
        changed += pass.Process<ResearchJob>(job => Migrate(job.SerializedItem, value => job.SerializedItem = value));
        changed += pass.Process<DMCreature>(creature => Migrate(creature.Data, value => creature.Data = value));
        changed += pass.Process<PlayerShip>(ship => Migrate(ship.SerializedItem, value => ship.SerializedItem = value));
        changed += pass.Process<QuestContract>(contract => MigrateContractItems(contract.RewardItems));
        changed += pass.Process<QuestContractDelivery>(delivery => MigrateContractItems(delivery.Items));
        changed += pass.Process<OverflowItem>(item => Migrate(item.Data, value => item.Data = value));
        changed += pass.Process<Player>(MigrateCraftItems);
        Log.Write(LogGroup.Migration, $"Migration #{version}: Removed the stale NO_ECONOMY flag from items in {changed} stored records.", true);
    }

    /// <summary>The materials of a craft in progress, and the items a settled craft is holding or returning.</summary>
    public static bool MigrateCraftItems(Player player)
    {
        var changed = MigrateAll(player.ActiveCraftSession?.Components);
        changed |= MigrateAll(player.ActiveCraftSession?.Enhancements);
        changed |= MigrateAll(player.HeldCraftItems);
        if (player.PendingCraftReturns != null)
            foreach (var pending in player.PendingCraftReturns)
                changed |= MigrateAll(pending.Items);
        return changed;
    }

    private static bool MigrateAll(List<string> items)
    {
        var changed = false;
        if (items != null)
            for (var index = 0; index < items.Count; index++)
                changed |= Migrate(items[index], value => items[index] = value);
        return changed;
    }

    private static bool MigrateContractItems(List<QuestContractItem> items)
    {
        var changed = false;
        if (items != null)
            foreach (var item in items)
                changed |= Migrate(item.Data, value => item.Data = value);
        return changed;
    }

    private static bool Migrate(string data, Action<string> setData)
    {
        if (!MigrateSavedObject(data, out var migrated))
            return false;
        setData(migrated);
        return true;
    }
}
