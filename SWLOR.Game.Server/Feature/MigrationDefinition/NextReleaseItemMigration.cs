using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.MigrationService;
using SWLOR.Game.Server.Service.QuestContractService;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// The next release's one pass over saved items (<c>Migrations.md</c>, "One pass per data set"). Each item gets every
/// rule of the release: <see cref="StaleEconomyFlagMigration"/> (Perfect slicing supplies stack again) and
/// <see cref="FoodItemMigration"/> (dishes that could not be eaten). Server migration 32 runs it over stored items and
/// craft records, and player migration 27 over character files.
/// </summary>
public static class NextReleaseItemMigration
{
    /// <summary>Applies the item rules to a stored item or creature (base64 GFF), including nested and droid items.</summary>
    public static bool MigrateSavedObject(string original, out string migrated) =>
        StoredObjectData.MigrateNextReleaseItemData(original, out migrated);

    /// <summary>Applies the item rules to the character's carried, worn, nested and overflow-bound items.</summary>
    internal static void MigrateCharacter(SavedCharacter character)
    {
        var visited = new HashSet<StoredObjectData.Node>();
        foreach (var item in character.Carried.Concat(character.Equipped))
            StoredObjectData.MigrateNextReleaseItems(item.Node, true, visited);
    }

    /// <summary>Applies the item rules to every stored item and to the items players' craft records hold.</summary>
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
        Log.Write(LogGroup.Migration, $"Migration #{version}: Applied the next release's item rules to {changed} stored records.", true);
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
