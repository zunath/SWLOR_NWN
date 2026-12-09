using System;
using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Composition.GameServices;
using static SWLOR.Game.Server.Domain.Foundation.StoredObjectData;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// The stored-item sweep applied to saved GFF with no game engine, so the server can convert stored records
/// on worker threads at boot. Each rule mirrors its native counterpart on an unequipped item: <see cref="HeadgearSlotMigration.ConvertItem"/>,
/// <see cref="EquipmentTypeMigration.ConvertItem"/>, <see cref="ItemIconMigration.MigrateItem"/> (with
/// <see cref="ItemAppearanceCatalogMigration.ConvertItem"/>), <see cref="LootStatRevisionMigration"/>'s stat
/// revision, <see cref="DroidWeaponSkillMigration.MigrateItem"/> and <see cref="FurnitureRenameMigration.RenameItem"/>, in the same order. Fields the sweep does not
/// change keep their saved bytes. New properties and locals are written the way the engine saves them.
/// </summary>
internal static partial class StoredObjectMigrations
{
    internal const string ConstructedDroidVariable = "CONSTRUCTED_DROID";

    /// <summary>itempropdef.2da CostTableResRef for every property type the stat revision catalogs and droid weapon skills add.</summary>
    internal static FrozenDictionary<ItemPropertyType, byte> RevisedPropertyCostTables { get; } = new Dictionary<ItemPropertyType, byte>
    {
        [ItemPropertyType.HPBonus] = 37,
        [ItemPropertyType.Stamina] = 36,
        [ItemPropertyType.DMG] = 34,
        [ItemPropertyType.Defense] = 35,
        [ItemPropertyType.Attack] = 45,
        [ItemPropertyType.ForceAttack] = 45,
        [ItemPropertyType.Evasion] = 41,
        [ItemPropertyType.CombatReadiness] = 42,
        [ItemPropertyType.STMRegen] = 45,
        [ItemPropertyType.RequiresSkill] = 48,
        [ItemPropertyType.Resistance] = 54,
        [ItemPropertyType.DroidStat] = 45,
    }.ToFrozenDictionary();

    /// <summary>Saved-data counterpart of <see cref="LootStatRevisionMigration.MigrateStoredObjectData"/>.</summary>
    internal static bool MigrateStoredItemData(string original, out string migrated, bool repairHeadgear, Action<RootListing> rootChanged,
        bool updateArtwork = true)
    {
        migrated = original;
        if (string.IsNullOrWhiteSpace(original))
            return false;
        // Saved creatures keep authored stats and slots; only their items' artwork changes.
        if (IsCreatureData(original))
            return MigrateSavedArtwork(original, out migrated);

        var document = new StoredObjectData(Convert.FromBase64String(original));
        if (Encoding.ASCII.GetString(document._header, 0, 4) != "UTI ")
            throw new InvalidDataException($"Unsupported stored object type '{Encoding.ASCII.GetString(document._header, 0, 4)}'.");
        var root = document._root;
        var resref = ReadResRef(root);
        var baseItem = ReadBaseItem(root);
        var model = ReadSimpleModel(root);
        var refreshRootMetadata = repairHeadgear &&
            (HeadgearSlotMigration.IsLegacyHeadgear(resref, baseItem) ||
             HeadgearSlotMigration.GetCorrectedModel(resref, baseItem, model) != model ||
             EquipmentTypeMigration.IsLegacyEquipment(resref, baseItem)) ||
            IsLegacyAppearance(root);
        if (!MigrateSavedItem(root, repairHeadgear, new HashSet<Node>(), updateArtwork))
            return false;
        if (refreshRootMetadata)
            rootChanged?.Invoke(GetRootListing(root));
        migrated = document.Serialize();
        return true;
    }

    /// <summary>Saved-data counterpart of <see cref="ItemIconMigration.MigrateSerializedObject"/>: artwork and renamed furniture only.</summary>
    internal static bool MigrateSavedArtwork(string original, out string migrated)
    {
        migrated = original;
        if (string.IsNullOrWhiteSpace(original))
            return false;
        var document = new StoredObjectData(Convert.FromBase64String(original));
        var visited = new HashSet<Node>();
        bool Visit(Node node, bool isItem)
        {
            if (!visited.Add(node)) return false;
            var changed = false;
            if (isItem)
            {
                changed |= UpdateArtwork(node);
                changed |= RenameFurnitureItem(node);
                var droid = FindLocal(node, ConstructedDroidVariable, 3);
                var saved = droid == null ? null : ReadText(droid);
                if (ItemIconMigration.MigrateDroidArtwork(saved, MigrateSavedArtwork, out var updated))
                {
                    WriteText(droid, updated);
                    changed = true;
                }
            }
            foreach (var list in node.Fields.Where(IsInventoryList))
            foreach (var item in list.Children)
                changed |= Visit(item, true);
            return changed;
        }
        if (!Visit(document._root, !document.IsCreature))
            return false;
        migrated = document.Serialize();
        return true;
    }

    internal static bool MigrateSavedItem(Node item, bool repairHeadgear, HashSet<Node> visited, bool updateArtwork = true)
    {
        if (!visited.Add(item)) return false;
        var changed = false;
        if (repairHeadgear)
        {
            changed |= ConvertHeadgear(item);
            changed |= ConvertEquipmentType(item);
        }
        if (updateArtwork) changed |= UpdateArtwork(item);
        changed |= ReviseStats(item);
        if (updateArtwork) changed |= AddDroidWeaponSkills(item);
        changed |= RenameFurnitureItem(item);
        changed |= MigrateSavedDroid(item, repairHeadgear, updateArtwork);

        foreach (var list in item.Fields.Where(IsInventoryList))
        foreach (var child in list.Children)
            changed |= MigrateSavedItem(child, repairHeadgear, visited, updateArtwork);
        return changed;
    }

    /// <summary>The droid saved on a controller item: its parts, equipment and inventory get the same rules.</summary>
    internal static bool MigrateSavedDroid(Node item, bool repairHeadgear, bool updateArtwork)
    {
        var droid = FindLocal(item, ConstructedDroidVariable, 3);
        if (droid == null)
            return false;
        var original = ReadText(droid);
        var migrated = HeadgearSlotMigration.MigrateDroid(original, data =>
            MigrateStoredItemData(data, out var result, repairHeadgear, null, updateArtwork) ? result : data, repairHeadgear);
        if (original == migrated)
            return false;
        WriteText(droid, migrated);
        return true;
    }

    internal static bool ConvertHeadgear(Node item)
    {
        var resref = ReadResRef(item);
        var baseItem = ReadBaseItem(item);
        if (baseItem == BaseItem.Helmet)
        {
            var model = ReadSimpleModel(item);
            var corrected = HeadgearSlotMigration.GetCorrectedModel(resref, baseItem, model);
            if (corrected == model) return false;
            WriteSimpleModel(item, corrected);
            return true;
        }
        if (!HeadgearSlotMigration.IsLegacyHeadgear(resref, baseItem)) return false;
        WriteInteger(item, "BaseItem", (int)BaseItem.Helmet);
        var current = ReadSimpleModel(item);
        var fallback = HeadgearSlotMigration.GetCorrectedModel(resref, baseItem, current);
        if (fallback != current)
            WriteSimpleModel(item, fallback);
        return true;
    }

    internal static bool ConvertEquipmentType(Node item)
    {
        var resref = ReadResRef(item);
        if (!EquipmentTypeMigration.IsLegacyEquipment(resref, ReadBaseItem(item))) return false;
        var correction = EquipmentTypeMigration.Corrections[resref];
        WriteInteger(item, "BaseItem", (int)correction.Type);
        WriteSimpleModel(item, correction.Model);
        return true;
    }

    internal static bool UpdateArtwork(Node item)
    {
        var changed = ConvertAppearance(item);
        var current = ReadSimpleModel(item);
        var updated = ItemIconMigration.GetUpdatedModel(ReadResRef(item), (int)ReadBaseItem(item), current);
        if (updated == current) return changed;
        WriteSimpleModel(item, updated);
        return true;
    }

    // AppearanceArmor order.
    private static readonly ImmutableArray<string> ArmorPartLabels = ImmutableArray.Create(
        "RFoot", "LFoot", "RShin", "LShin", "LThigh", "RThigh", "Pelvis", "Torso", "Belt", "Neck",
        "RFArm", "LFArm", "RBicep", "LBicep", "RShoul", "LShoul", "RHand", "LHand", "Robe");

    /// <summary>Mirrors <see cref="ItemAppearanceCatalogMigration.IsLegacyAppearance"/>.</summary>
    private static bool IsLegacyAppearance(Node item)
    {
        if (!TryGetAppearanceRevision(item, out var revision))
            return false;
        var parts = ReadAppearanceParts(item, revision.Previous.Length);
        return Enumerable.Range(0, parts.Length)
            .All(index => revision.Current[index] == revision.Previous[index] || parts[index] == revision.Previous[index]);
    }

    /// <summary>Mirrors <see cref="ItemAppearanceCatalogMigration.ConvertItem"/> on an unequipped item.</summary>
    private static bool ConvertAppearance(Node item)
    {
        if (!IsLegacyAppearance(item))
            return false;
        var revision = ItemAppearanceCatalogMigration.Revisions[ReadResRef(item)];
        for (var index = 0; index < revision.Current.Length; index++)
            if (revision.Current[index] != revision.Previous[index])
                WritePart(item, PartLabel(revision.Current.Length, index), revision.Current[index]);
        return true;
    }

    private static bool TryGetAppearanceRevision(Node item, out (BaseItem BaseItem, ImmutableArray<int> Previous, ImmutableArray<int> Current) revision)
    {
        revision = default;
        var resref = ReadResRef(item);
        return resref != null && ItemAppearanceCatalogMigration.Revisions.TryGetValue(resref, out revision) &&
               revision.BaseItem == ReadBaseItem(item);
    }

    /// <summary>
    /// <see cref="ItemAppearanceCatalogMigration.ReadParts"/> from saved fields: a weapon part (model * 10 + color)
    /// is its saved model part, armor parts are the armor part fields, and anything else uses simple models.
    /// </summary>
    private static int[] ReadAppearanceParts(Node item, int count) =>
        Enumerable.Range(0, count).Select(index => ReadPart(item, PartLabel(count, index))).ToArray();

    private static string PartLabel(int count, int index) => count == ArmorPartLabels.Length
        ? "ArmorPart_" + ArmorPartLabels[index]
        : "ModelPart" + (index + 1);

    /// <summary>
    /// Mirrors <c>LootStatRevisionMigration.MigrateItem</c>. <paramref name="difference"/> receives how much each
    /// revised property's total changed, which an equipped item's wearer counts.
    /// </summary>
    internal static bool ReviseStats(Node item, Action<LootStatChange, int> difference = null)
    {
        var alreadyRevisedRare = ReadLocalInteger(item, RareLootStatRevisionCatalog.RevisionVariable) >= RareLootStatRevisionCatalog.CurrentRevision;
        var changed = ApplyRevision(item, LootStatRevisionCatalog.Changes, LootStatRevisionMigration.RevisionVariable, LootStatRevisionMigration.CurrentRevision,
            difference: difference);
        changed |= ApplyRevision(item, RareLootStatRevisionCatalog.Changes,
            RareLootStatRevisionCatalog.RevisionVariable, RareLootStatRevisionCatalog.CurrentRevision, difference: difference);
        if (alreadyRevisedRare)
            changed |= ApplyRevision(item, EquipmentTypeStatRevisionCatalog.Changes,
                EquipmentTypeStatRevisionCatalog.RevisionVariable, EquipmentTypeStatRevisionCatalog.CurrentRevision, difference: difference);
        else if (EquipmentTypeStatRevisionCatalog.Changes.ContainsKey(ReadResRef(item)) &&
                 ReadLocalInteger(item, EquipmentTypeStatRevisionCatalog.RevisionVariable) < EquipmentTypeStatRevisionCatalog.CurrentRevision)
        {
            // The revised rare catalog already applied the final cloak value.
            WriteLocalInteger(item, EquipmentTypeStatRevisionCatalog.RevisionVariable, EquipmentTypeStatRevisionCatalog.CurrentRevision);
            changed = true;
        }
        changed |= ApplyRevision(item, FoundryLootStatRevisionCatalog.Changes,
            FoundryLootStatRevisionCatalog.RevisionVariable, FoundryLootStatRevisionCatalog.CurrentRevision, difference: difference);
        changed |= ApplyRevision(item, ArkanianArmorStatRevisionCatalog.Changes,
            ArkanianArmorStatRevisionCatalog.RevisionVariable, ArkanianArmorStatRevisionCatalog.CurrentRevision,
            current => ReviseIceProtection(current, ArkanianArmorStatRevisionCatalog.IceResistance), difference);
        changed |= ApplyRevision(item, RetiredDefenseStatRevisionCatalog.Changes,
            RetiredDefenseStatRevisionCatalog.RevisionVariable, RetiredDefenseStatRevisionCatalog.CurrentRevision,
            ReviseRetiredDefense, difference);
        return changed;
    }

    private static bool ApplyRevision(Node item, IReadOnlyDictionary<string, ImmutableArray<LootStatChange>> catalog, string revisionVariable, int revision,
        Func<Node, IEnumerable<LootStatChange>> itemChanges = null, Action<LootStatChange, int> difference = null)
    {
        if (!catalog.TryGetValue(ReadResRef(item), out var catalogChanges) || ReadLocalInteger(item, revisionVariable) >= revision)
            return false;
        // Item-specific changes read the item before any change applies.
        var changes = itemChanges == null ? catalogChanges : catalogChanges.Concat(itemChanges(item)).ToImmutableArray();
        foreach (var change in changes)
        {
            var changedBy = ApplyChange(item, change);
            if (changedBy != 0)
                difference?.Invoke(change, changedBy);
        }
        WriteLocalInteger(item, revisionVariable, revision);
        return true;
    }

    /// <summary>Mirrors <c>LootStatRevisionMigration.ReviseIceProtection</c>.</summary>
    private static IEnumerable<LootStatChange> ReviseIceProtection(Node item, int baseResistance)
    {
        var defense = ReadTotal(item, ItemPropertyType.Defense, (int)CombatDamageType.Ice).Total;
        var resistance = ReadTotal(item, ItemPropertyType.Resistance, (int)ResistanceType.Ice).Total;
        if (defense > 0)
            yield return new LootStatChange(ItemPropertyType.Defense, (int)CombatDamageType.Ice, defense, 0);
        var missingBase = defense > 0 ? defense : resistance < baseResistance ? baseResistance : 0;
        yield return new LootStatChange(ItemPropertyType.Resistance, (int)ResistanceType.Ice, resistance, resistance + missingBase);
    }

    /// <summary>Mirrors <c>LootStatRevisionMigration.ReviseRetiredDefense</c>.</summary>
    private static IEnumerable<LootStatChange> ReviseRetiredDefense(Node item) =>
        RetiredDefenseStatRevisionCatalog.ConvertedResistanceChanges(ReadResRef(item),
            subtype => ReadTotal(item, ItemPropertyType.Resistance, subtype).Total).ToArray();

    /// <summary>
    /// Shifts one property by the blueprint difference, as <c>LootStatRevisionMigration.ApplyChange</c> does, and
    /// returns how much the item's total changed.
    /// </summary>
    private static int ApplyChange(Node item, LootStatChange change)
    {
        var (total, matches) = ReadTotal(item, change.Type, change.Subtype);
        var properties = item.Fields.SingleOrDefault(x => x.Name == "PropertiesList" && x.Type == 15);
        var revised = Math.Max(0, total - change.Previous + change.Current);
        if (revised == total && matches.Count <= 1)
            return 0;

        if (properties == null)
        {
            properties = MakeField(15, "PropertiesList", children: new List<Node>());
            item.Fields.Add(properties);
        }
        properties.Children.RemoveAll(matches.Contains);
        if (revised > 0)
            properties.Children.Add(NewProperty(change,
                change.Type == ItemPropertyType.Resistance ? Resistance.EncodeItemPropertyCostTableValue(revised) : revised));
        NumberListElements(properties);
        return revised - total;
    }

    /// <summary>Mirrors <c>LootStatRevisionMigration.ReadTotal</c>; saved property lists hold only permanent properties.</summary>
    private static (int Total, List<Node> Matches) ReadTotal(Node item, ItemPropertyType type, int subtype)
    {
        var properties = item.Fields.SingleOrDefault(x => x.Name == "PropertiesList" && x.Type == 15);
        var matches = properties?.Children.Where(property =>
            ReadInteger(property, "PropertyName") == (int)type &&
            (!HasSubtype(type) || ReadInteger(property, "Subtype") == subtype)).ToList() ?? new List<Node>();
        var total = matches.Sum(property => type == ItemPropertyType.Resistance
            ? Resistance.DecodeItemPropertyCostTableValue(ReadInteger(property, "CostValue"))
            : ReadInteger(property, "CostValue"));
        return (total, matches);
    }

    /// <summary>Mirrors <see cref="DroidWeaponSkillMigration.MigrateItem"/>.</summary>
    internal static bool AddDroidWeaponSkills(Node item)
    {
        var properties = item.Fields.SingleOrDefault(x => x.Name == "PropertiesList" && x.Type == 15);
        var droidStats = properties?.Children
            .Where(property => ReadInteger(property, "PropertyName") == (int)ItemPropertyType.DroidStat)
            .Select(property => (ReadInteger(property, "Subtype"), ReadInteger(property, "CostValue")))
            .ToList();
        if (droidStats == null || droidStats.Count == 0)
            return false;

        var missing = DroidWeaponSkillMigration.GetMissingSkills(droidStats).ToList();
        foreach (var (skill, value) in missing)
            properties.Children.Add(NewProperty(ItemPropertyType.DroidStat, (int)skill, value));
        if (missing.Count == 0)
            return false;
        NumberListElements(properties);
        return true;
    }

    internal static bool HasSubtype(ItemPropertyType type) =>
        type is ItemPropertyType.Defense or ItemPropertyType.Resistance or ItemPropertyType.RequiresSkill;

    /// <summary>The property ItemPropertyCustom(type, subtype or -1, value, -1) saves as.</summary>
    private static Node NewProperty(LootStatChange change, int value) =>
        NewProperty(change.Type, HasSubtype(change.Type) ? change.Subtype : -1, value);

    /// <summary>The property ItemPropertyCustom(type, subtype, value, -1) saves as; a -1 subtype saves as 65535.</summary>
    private static Node NewProperty(ItemPropertyType type, int subtype, int value)
    {
        if (!RevisedPropertyCostTables.TryGetValue(type, out var costTable))
            throw new InvalidOperationException($"No cost table is known for revised property type {type}.");
        if (subtype < 0)
            subtype = ushort.MaxValue;
        return new Node
        {
            Fields = new List<Field>
            {
                MakeField(2, "PropertyName", BitConverter.GetBytes((int)type)),
                MakeField(2, "Subtype", BitConverter.GetBytes(subtype)),
                MakeField(0, "CostTable", BitConverter.GetBytes((int)costTable)),
                MakeField(2, "CostValue", BitConverter.GetBytes(value)),
                MakeField(0, "Param1", BitConverter.GetBytes((int)byte.MaxValue)),
                MakeField(0, "Param1Value", BitConverter.GetBytes((int)byte.MaxValue)),
                MakeField(0, "ChanceAppear", BitConverter.GetBytes(100)),
                MakeField(0, "UsesPerDay", BitConverter.GetBytes((int)byte.MaxValue)),
                MakeField(0, "Useable", BitConverter.GetBytes(1)),
                MakeField(10, "CustomTag", StringData(string.Empty)),
            }
        };
    }

    /// <summary>
    /// <see cref="ItemDisplay.GetIconResref"/> for every root type a conversion produces. Helmets, cloaks, armor and
    /// composite weapons are not simple models, so their icon depends only on the base item; gloves and
    /// shuriken are simple models whose icon is named by model. Checked against the engine by
    /// <c>SavedDataItemSweepMatchesEngine</c>.
    /// </summary>
    internal static FrozenDictionary<BaseItem, string> RootIcons { get; } = new Dictionary<BaseItem, string>
    {
        [BaseItem.Helmet] = "ihelm",
        [BaseItem.Cloak] = "iit_cloak",
        [BaseItem.Armor] = "iit_chest",
        [BaseItem.Longsword] = "iwswls",
        [BaseItem.GreatSword] = "iwswgs",
        [BaseItem.Dagger] = "iwswdg",
        [BaseItem.ShortSpear] = "iwplss",
        [BaseItem.QuarterStaff] = "iwdbqs",
        [BaseItem.Rifle] = "iwbwxl",
        [BaseItem.Sling] = "iwbwsh",
    }.ToFrozenDictionary();

    internal static FrozenDictionary<(BaseItem BaseItem, int Model), string> SimpleModelRootIcons { get; } =
        new Dictionary<(BaseItem, int), string>
        {
            [(BaseItem.Gloves, 126)] = "iit_glove_126",
            [(BaseItem.Gloves, 176)] = "iit_glove_176",
            [(BaseItem.Shuriken, 42)] = "iwthsh_042",
        }.ToFrozenDictionary();

    private static RootListing GetRootListing(Node root)
    {
        var baseItem = ReadBaseItem(root);
        var model = ReadSimpleModel(root);
        if (!RootIcons.TryGetValue(baseItem, out var icon) && !SimpleModelRootIcons.TryGetValue((baseItem, model), out icon))
            throw new InvalidOperationException($"No saved-data icon is known for converted base item {baseItem} with model {model}.");
        var category = PlayerMarket.GetBaseItemMarketCategory(baseItem)
            ?? throw new InvalidOperationException($"Converted base item {baseItem} has no base-item market category.");
        return new RootListing(icon, category);
    }
}
