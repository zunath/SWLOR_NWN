using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using static SWLOR.Game.Server.Composition.GameServices;
using static SWLOR.Game.Server.Domain.Foundation.StoredObjectData;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;

/// <summary>
/// The next release's only server migration. Every database change for that release goes here as another step,
/// never as another version (<c>Migrations.md</c>, "One migration per release"). Steps:
/// <list type="bullet">
/// <item>Moves market listings still saved under the removed Tunic category (20) to Armor so the Armor filter finds
/// them; the combat upgrade's category remap missed that id. New listings already get Armor from their base item.</item>
/// <item>Moves starships whose saved Eshan orbit is the old <c>Eshan_Orbit</c> waypoint spot, which sat on the
/// starlane arrival point, to the waypoint's new spot beside the Eshan dock, so launching from Eshan arrives at the
/// dock. Docking and registering copy the waypoint's position into the ship, so ships saved before the move keep the
/// old spot until changed here.</item>
/// <item>Applies the release's item rules to every saved item, in stored records and craft records here and in
/// character files through player migration 27: stored Perfect Leather, Fiberplast and Electronics lose the stale
/// NO_ECONOMY local so they stack with new copies, and dishes that could not be eaten are retagged FOOD with their
/// current Food Bonus.</item>
/// </list>
/// </summary>
public sealed class _32_NextReleaseServerMigration : IServerMigration
{
    public const int RemovedTunicCategory = 20;

    public int Version => 32;
    public MigrationExecutionType ExecutionType => MigrationExecutionType.PostCacheLoad;

    public void Migrate()
    {
        MoveTunicListingsToArmor();
        MoveStarshipsToNewEshanOrbit();
        MigrateStoredItems();
    }

    public const string EshanOrbitAreaResref = "eshanorbit";

    // Where the Eshan_Orbit waypoint sat before it moved beside the dock: on top of STARLANE_LANDING_ESHAN_1.
    public const float OldEshanOrbitX = 40.4878044128418f;
    public const float OldEshanOrbitY = 26.04280281066895f;
    private const float PositionTolerance = 0.01f;

    private void MoveStarshipsToNewEshanOrbit()
    {
        var orbitTag = PlanetType.Eshan.GetAttribute<PlanetType, PlanetAttribute>().SpaceOrbitWaypointTag;
        var waypoint = GetWaypointByTag(orbitTag);
        if (!GetIsObjectValid(waypoint))
            throw new InvalidOperationException($"The {orbitTag} waypoint is missing, so saved Eshan orbits cannot be moved.");

        var position = GetPosition(waypoint);
        var orbit = new PropertyLocation
        {
            AreaResref = GetResRef(GetArea(waypoint)),
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            Orientation = GetFacing(waypoint)
        };

        var query = new DBQuery<WorldProperty>()
            .AddFieldSearch(nameof(WorldProperty.PropertyType), (int)PropertyType.Starship);
        var count = (int)DB.SearchCount(query);
        if (count == 0)
            return;

        foreach (var property in DB.Search(query.AddPaging(count, 0)).ToList())
        {
            if (MoveToNewEshanOrbit(property.Positions, orbit))
                DB.Set(property);
        }
    }

    /// <summary>
    /// Replaces each saved orbit (the space position a docked ship launches to, and the safe orbit it returns to)
    /// that is still the old Eshan orbit spot with the new one. A ship's current position in space is left alone.
    /// </summary>
    /// <param name="positions">The starship property's positions. Updated in place.</param>
    /// <param name="orbit">The Eshan_Orbit waypoint's current location.</param>
    /// <returns>true if any position changed, false otherwise.</returns>
    public static bool MoveToNewEshanOrbit(Dictionary<PropertyLocationType, PropertyLocation> positions, PropertyLocation orbit)
    {
        var changed = false;
        foreach (var type in new[] { PropertyLocationType.SpacePosition, PropertyLocationType.LastNPCSpacePosition })
        {
            if (!positions.TryGetValue(type, out var location) ||
                location == null ||
                !string.Equals(location.AreaResref, EshanOrbitAreaResref, StringComparison.OrdinalIgnoreCase) ||
                Math.Abs(location.X - OldEshanOrbitX) > PositionTolerance ||
                Math.Abs(location.Y - OldEshanOrbitY) > PositionTolerance)
            {
                continue;
            }

            positions[type] = new PropertyLocation
            {
                AreaResref = orbit.AreaResref,
                X = orbit.X,
                Y = orbit.Y,
                Z = orbit.Z,
                Orientation = orbit.Orientation
            };
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// A listing's saved record and its search entry are written separately, so either can hold 20 while the other
    /// says Armor: this first checks every saved record, then re-saves every listing whose search entry still holds 20.
    /// </summary>
    private void MoveTunicListingsToArmor()
    {
        var progress = new ServerMigrationProgress(Version, Migration.CountRecords<MarketItem>());
        new ParallelStoredItemPass(progress).Process<MarketItem>(MoveTunicToArmor);
        ReindexTunicSearchEntries();
    }

    public static bool MoveTunicToArmor(MarketItem listing)
    {
        if ((int)listing.Category != RemovedTunicCategory)
            return false;

        listing.Category = MarketCategoryType.Armor;
        return true;
    }

    // After the record pass every saved record is off 20, so any search entry still at 20 is stale; saving the
    // listing again rewrites that entry from the record.
    private static void ReindexTunicSearchEntries()
    {
        var query = new DBQuery<MarketItem>().AddFieldSearch(nameof(MarketItem.Category), RemovedTunicCategory);
        var count = (int)DB.SearchCount(query);
        if (count == 0)
            return;

        // A failed save does not stop the rest; the migration still fails afterward so version 32 is not recorded.
        var failures = new List<Exception>();
        foreach (var id in DB.SearchIds(query.AddPaging(count, 0)).ToList())
        {
            try
            {
                var listing = DB.Get<MarketItem>(id);
                if (listing == null)
                    continue;

                MoveTunicToArmor(listing);
                DB.Set(listing);
            }
            catch (Exception ex)
            {
                failures.Add(new InvalidOperationException($"Could not move the search entry of MarketItem {id} to Armor.", ex));
            }
        }

        if (failures.Count > 0)
            throw new AggregateException($"{failures.Count} tunic listing search entries could not be moved to Armor.", failures);
    }

    // ---- Item rules: every saved item gets all of them in one pass (Migrations.md, "One pass per data set"). ----

    /// <summary>
    /// The combat upgrade put <see cref="ItemService.NoEconomyVariable"/> on the Perfect slicing supplies, so copies made since
    /// then carry that local and older copies do not. NWN stacks only items whose locals match, so the two never stacked.
    /// The blueprints no longer carry it; saved copies of these blueprints lose it.
    /// </summary>
    public static IReadOnlyList<string> StaleEconomyFlagResrefs() => new[] { "lth_perfect", "fiberp_perfect", "elec_perfect" };

    private static bool IsStaleEconomyFlagResref(string resref) =>
        StaleEconomyFlagResrefs().Contains(resref, StringComparer.OrdinalIgnoreCase);

    public const string FoodTag = "FOOD";

    // iprp_costtable row of the Food Bonus property (iprp_foodbonus values are the plain amount).
    private const int FoodBonusCostTable = 45;

    /// <summary>A dish property as its blueprint saved it: type, subtype and cost table value.</summary>
    public sealed record FoodProperty(ItemPropertyType Type, int Subtype, int Value);

    /// <summary>
    /// One dish's correction: <see cref="Previous"/> lists the blueprint properties a copy made before the fix carries,
    /// <see cref="Current"/> the Food Bonuses the blueprint now grants in their place.
    /// </summary>
    public sealed record FoodRepair(FoodProperty[] Previous, FoodProperty[] Current);

    private static FoodProperty Bonus(FoodItemPropertySubType subtype, int value) => new(ItemPropertyType.FoodBonus, (int)subtype, value);

    // The six rare elite dishes all granted +1 STM Regen before they were given their own niches.
    private static FoodRepair FromStaminaRegen(params FoodProperty[] current) =>
        new(new[] { Bonus(FoodItemPropertySubType.STMRegen, 1) }, current);

    private static FoodRepair From(FoodProperty[] previous, params FoodProperty[] current) => new(previous, current);

    /// <summary>Reads the repair for a dish resref (any case), or false when the resref is not a repaired dish.</summary>
    private static bool TryGetFoodRepair(string resref, out FoodRepair repair)
    {
        repair = resref.ToLowerInvariant() switch
        {
        "ss_skewer" => From(new[] { Bonus(FoodItemPropertySubType.RestRegen, 2) },
            Bonus(FoodItemPropertySubType.RestRegen, 3), Bonus(FoodItemPropertySubType.HPRegen, 1)),
        "mb_braise" => From(new[] { Bonus(FoodItemPropertySubType.CombatReadiness, 3), Bonus(FoodItemPropertySubType.XPBonus, 8) },
            Bonus(FoodItemPropertySubType.CombatReadiness, 6), Bonus(FoodItemPropertySubType.XPBonus, 14), Bonus(FoodItemPropertySubType.STMRegen, 1)),
        "gs_potpie" => From(new[] { Bonus(FoodItemPropertySubType.HP, 20) },
            Bonus(FoodItemPropertySubType.HP, 30), Bonus(FoodItemPropertySubType.HPRegen, 2)),
        "rk_roast" => From(new[] { Bonus(FoodItemPropertySubType.RestRegen, 3) },
            Bonus(FoodItemPropertySubType.RestRegen, 6), Bonus(FoodItemPropertySubType.HPRegen, 2)),
        "se_consomme" => From(new[] { Bonus(FoodItemPropertySubType.FPRegen, 1) },
            Bonus(FoodItemPropertySubType.FPRegen, 3), Bonus(FoodItemPropertySubType.FP, 5)),
        "rc_broth" => From(new[] { Bonus(FoodItemPropertySubType.STMRegen, 4) },
            Bonus(FoodItemPropertySubType.STMRegen, 3), Bonus(FoodItemPropertySubType.STM, 10)),
        "mv_tea" => From(new[] { Bonus(FoodItemPropertySubType.STMRegen, 4) },
            Bonus(FoodItemPropertySubType.STMRegen, 3), Bonus(FoodItemPropertySubType.FPRegen, 2)),
        "ae_broth" => FromStaminaRegen(Bonus(FoodItemPropertySubType.STMRegen, 1), Bonus(FoodItemPropertySubType.FPRegen, 1)),
        "bl_chowder" => FromStaminaRegen(Bonus(FoodItemPropertySubType.HPRegen, 3), Bonus(FoodItemPropertySubType.FPRegen, 1),
            Bonus(FoodItemPropertySubType.STMRegen, 1)),
        "fr_stew" => FromStaminaRegen(Bonus(FoodItemPropertySubType.CombatReadiness, 9), Bonus(FoodItemPropertySubType.FPRegen, 1),
            Bonus(FoodItemPropertySubType.STMRegen, 1)),
        "sf_curry" => FromStaminaRegen(Bonus(FoodItemPropertySubType.STM, 15), Bonus(FoodItemPropertySubType.STMRegen, 2)),
        "mi_noodles" => FromStaminaRegen(Bonus(FoodItemPropertySubType.FPRegen, 4), Bonus(FoodItemPropertySubType.FP, 10)),
        "dw_broth" => FromStaminaRegen(Bonus(FoodItemPropertySubType.HP, 40), Bonus(FoodItemPropertySubType.HPRegen, 2)),
        "dathomir_pie" => new(
            new FoodProperty[] { new(ItemPropertyType.FoodEnhancement, 64, 10), new(ItemPropertyType.FoodEnhancement, 29, 5) },
            new[] { Bonus(FoodItemPropertySubType.HPRegen, 4), Bonus(FoodItemPropertySubType.ResistancePoison, 15) }),
        "dan_flapjack" => new(
            new FoodProperty[] { new(ItemPropertyType.ForceAttack, 0, 15) },
            new[] { Bonus(FoodItemPropertySubType.Attack, 10) }),
            _ => null,
        };
        return repair != null;
    }

    /// <summary>
    /// Every dish <see cref="TryGetFoodRepair"/> repairs. Keep this list in step with the repairs above; the sweep tests
    /// read each listed dish's repair.
    /// </summary>
    private static string[] FoodRepairResrefs() => new[]
    {
        "ss_skewer", "mb_braise", "gs_potpie", "rk_roast", "se_consomme", "rc_broth", "mv_tea", "ae_broth", "bl_chowder",
        "fr_stew", "sf_curry", "mi_noodles", "dw_broth", "dathomir_pie", "dan_flapjack",
    };

    /// <summary>
    /// Cooking dishes whose saved copies could not be eaten. Thirteen were tagged with their resref instead of FOOD, so
    /// the item system never handled eating them, and each one's Food Bonus was rebalanced when it was tagged.
    /// Dathomir Pie and Dantooine Flapjacks were tagged FOOD but carried properties eating ignores (Food Enhancement and
    /// Force Attack).
    /// </summary>
    public static IEnumerable<KeyValuePair<string, FoodRepair>> FoodRepairs =>
        FoodRepairResrefs().Select(resref => new KeyValuePair<string, FoodRepair>(resref, TryGetFoodRepair(resref, out var repair) ? repair : null));

    /// <summary>Applies the item rules to a stored item or creature (base64 GFF), including nested and droid items.</summary>
    public static bool MigrateSavedObject(string original, out string migrated)
    {
        migrated = original;
        if (string.IsNullOrWhiteSpace(original)) return false;
        var document = new StoredObjectData(Convert.FromBase64String(original));
        if (document.FileType is not ("UTI " or "UTC " or "BIC "))
            throw new InvalidDataException($"Unsupported stored object type '{document.FileType}'.");
        if (!MigrateItems(document.Root, !document.IsCreature, new HashSet<Node>())) return false;
        migrated = document.Serialize();
        return true;
    }

    /// <summary>
    /// Applies every item rule to an item, the items inside it and the items of the droid saved on it. Player migration 27
    /// runs it over character files.
    /// </summary>
    internal static bool MigrateItems(Node node, bool isItem, HashSet<Node> visited)
    {
        if (!visited.Add(node)) return false;
        var changed = false;
        if (isItem)
        {
            changed |= RemoveStaleEconomyFlag(node);
            changed |= RepairFood(node);
            var droid = FindLocal(node, StoredObjectMigrations.ConstructedDroidVariable, 3);
            if (droid != null)
            {
                var original = ReadText(droid);
                var migrated = HeadgearSlotMigration.MigrateDroid(original,
                    data => MigrateSavedObject(data, out var result) ? result : data, repairHeadgear: false);
                if (original != migrated)
                {
                    WriteText(droid, migrated);
                    changed = true;
                }
            }
        }
        foreach (var list in node.Fields.Where(IsInventoryList))
        foreach (var item in list.Children)
            changed |= MigrateItems(item, true, visited);
        return changed;
    }

    private void MigrateStoredItems()
    {
        var progress = new ServerMigrationProgress(Version,
            Migration.CountRecords<InventoryItem>(),
            Migration.CountRecords<MarketItem>(),
            Migration.CountRecords<WorldPropertyCategory>(),
            Migration.CountRecords<WorldProperty>(),
            Migration.CountRecords<ResearchJob>(),
            Migration.CountRecords<DMCreature>(),
            Migration.CountRecords<PlayerShip>(),
            Migration.CountRecords<QuestContract>(),
            Migration.CountRecords<QuestContractDelivery>(),
            Migration.CountRecords<OverflowItem>(),
            Migration.CountRecords<Player>());
        var pass = new ParallelStoredItemPass(progress);
        var changed = 0;
        changed += pass.Process<InventoryItem>(item => Migrate(item.Data, value => item.Data = value));
        changed += pass.Process<MarketItem>(MigrateMarketListing);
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
        Log.Write(LogGroup.Migration, $"Migration #{Version}: Applied the release's item rules to {changed} stored records.", true);
    }

    /// <summary>
    /// A listing stores the market category its item had when it was posted. A repaired dish is now food, so its listing
    /// moves to Food; a mis-tagged dish or a Dathomir Pie carrying Food Enhancement properties was filed elsewhere.
    /// </summary>
    public static bool MigrateMarketListing(MarketItem listing)
    {
        if (!MigrateSavedObject(listing.Data, out var migrated))
            return false;
        listing.Data = migrated;
        var resref = ReadResRef(new StoredObjectData(Convert.FromBase64String(migrated)).Root);
        if (resref == null || !TryGetFoodRepair(resref, out _))
            return true;
        listing.Category = MarketCategoryType.Food;
        listing.Tag = FoodTag;
        return true;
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

    /// <summary>
    /// Removes the stale <see cref="ItemService.NoEconomyVariable"/> local. The emptied local list stays, as the engine saves an
    /// item without locals.
    /// </summary>
    private static bool RemoveStaleEconomyFlag(Node item)
    {
        var resref = ReadResRef(item);
        if (resref == null || !IsStaleEconomyFlagResref(resref)) return false;
        var variables = item.Fields.SingleOrDefault(x => x.Name == "VarTable" && x.Type == 15);
        return variables?.Children.RemoveAll(variable =>
            ReadVariableName(variable) == ItemService.NoEconomyVariable && ReadInteger(variable, "Type") == 1) > 0;
    }

    /// <summary>
    /// A dish copy made before the fix still has a tag other than FOOD or a property eating ignores; it is retagged, loses
    /// the old blueprint properties and gains the current Food Bonuses. Food Bonuses of one subtype are summed into one
    /// property, as crafting merges them, so bonuses crafting added stay. A copy without either mark was made after the
    /// fix and is left alone.
    /// </summary>
    private static bool RepairFood(Node item)
    {
        var resref = ReadResRef(item);
        if (resref == null || !TryGetFoodRepair(resref, out var repair)) return false;

        var tag = item.Fields.SingleOrDefault(x => x.Name == "Tag" && x.Type == 10);
        var properties = item.Fields.SingleOrDefault(x => x.Name == "PropertiesList" && x.Type == 15);
        var hasIgnoredProperty = properties != null && repair.Previous
            .Where(property => property.Type != ItemPropertyType.FoodBonus)
            .Any(previous => Matching(properties, previous.Type, previous.Subtype).Any());
        var isTagged = tag != null && ReadExoString(tag) == FoodTag;
        if (isTagged && !hasIgnoredProperty) return false;

        if (tag == null)
            item.Fields.Add(MakeField(10, "Tag", StringData(FoodTag)));
        else
            tag.Data = StringData(FoodTag);

        if (repair.Previous.Length == 0 && repair.Current.Length == 0) return true;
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
                properties.Children.RemoveAll(Matching(properties, previous.Type, previous.Subtype).Contains);
        }
        foreach (var current in repair.Current)
            AdjustFoodBonus(properties, current.Subtype, current.Value);
        NumberListElements(properties);
        return true;
    }

    private static List<Node> Matching(Field properties, ItemPropertyType type, int subtype) => properties.Children
        .Where(property => ReadInteger(property, "PropertyName") == (int)type && ReadInteger(property, "Subtype") == subtype)
        .ToList();

    /// <summary>
    /// Changes the item's Food Bonus of this subtype by the amount, keeping one property that holds the total (the
    /// first one, so its saved fields stay) and removing it when nothing is left.
    /// </summary>
    private static void AdjustFoodBonus(Field properties, int subtype, int amount)
    {
        var matches = Matching(properties, ItemPropertyType.FoodBonus, subtype);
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

    private static string ReadExoString(Field field) => Encoding.UTF8.GetString(field.Data.AsSpan(4));
}
