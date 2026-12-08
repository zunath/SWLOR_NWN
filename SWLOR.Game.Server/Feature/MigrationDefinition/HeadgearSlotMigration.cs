using System.Collections.Frozen;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>Repairs legacy headgear slots and reserved visor models without replacing items or revising their stats.</summary>
public static class HeadgearSlotMigration
{
    // 8382511cf changed these exact crafted resrefs from Armor to Helmet. The
    // glove corrected in that commit is deliberately outside this migration.
    public static FrozenDictionary<string, int> LegacyHeadgear { get; } =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["beaconmarkscr"] = 110, ["charm_cowl"] = 33, ["chemslingercr"] = 110,
            ["dunedeadeyecr"] = 110, ["enclavesentlcr"] = 110, ["flameweavercr"] = 110,
            ["markahungercr"] = 110, ["precision_optic"] = 110, ["quillstalkercr"] = 110,
            ["rite_crown"] = 11, ["ruptorvanecr"] = 110, ["siege_optics"] = 110,
            ["thermlancercr"] = 110,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static bool IsLegacyHeadgear(string resref, BaseItem baseItem) =>
        baseItem == BaseItem.Armor && resref != null && LegacyHeadgear.ContainsKey(resref);

    public static int GetCorrectedModel(string resref, BaseItem baseItem, int model) =>
        resref != null && LegacyHeadgear.TryGetValue(resref, out var fallback) &&
        (baseItem == BaseItem.Armor || baseItem == BaseItem.Helmet) &&
        (baseItem == BaseItem.Armor && model <= 0 || model == 223 && fallback == 110)
            ? fallback : model;

    /// <summary>Traverses equipped, carried and nested items, plus controller-backed and summoned droid inventories.</summary>
    public static bool MigrateObject(uint obj) => LootStatRevisionMigration.MigrateHeadgear(obj);

    private static bool IsPlayer(uint obj) => GetIsPC(obj) && !GetIsDM(obj) && !GetIsDMPossessed(obj);

    internal static bool ConvertItem(uint item)
    {
        var resref = GetResRef(item);
        var baseItem = GetBaseItemType(item);
        if (baseItem == BaseItem.Helmet)
        {
            var model = GetItemAppearance(item, ItemAppearanceType.SimpleModel, 0);
            var corrected = GetCorrectedModel(resref, baseItem, model);
            if (corrected == model) return false;
            ItemPlugin.SetItemAppearance(item, ItemAppearanceType.SimpleModel, 0, corrected, updateCreatureAppearance: true);
            return true;
        }
        if (!IsLegacyHeadgear(resref, baseItem)) return false;
        var owner = GetItemPossessor(item);
        var equipped = GetObjectType(owner) == ObjectType.Creature && GetItemInSlot(InventorySlot.Chest, owner) == item;
        var record = IsPlayer(owner) ? DB.Get<Player>(GetObjectUUID(owner)) : null;
        var hp = equipped ? ObjectPlugin.GetCurrentHitPoints(owner) : 0;
        var fp = equipped ? Stat.GetCurrentFP(owner, record) : 0;
        var stamina = equipped ? Stat.GetCurrentStamina(owner, record) : 0;
        try
        {
            // Native unequip fires the normal stat-removal event once, while the
            // item still has its old base and properties. Reserve space first.
            if (equipped && !PlayerEquipmentStorage.TryUnequip(owner, item, InventorySlot.Chest))
                throw new PlayerMigrationDeferredException("Free inventory space, then reconnect to complete your equipment update.");
            ItemPlugin.SetBaseItemType(item, BaseItem.Helmet);
            var model = GetItemAppearance(item, ItemAppearanceType.SimpleModel, 0);
            var corrected = GetCorrectedModel(resref, baseItem, model);
            if (corrected != model)
                ItemPlugin.SetItemAppearance(item, ItemAppearanceType.SimpleModel, 0, corrected);

            // Never swap out the player's existing helmet. A failed validation
            // leaves this same object in its reserved owned inventory location.
            if (equipped && !GetIsObjectValid(GetItemInSlot(InventorySlot.Head, owner)))
                CreaturePlugin.RunEquip(owner, item, InventorySlot.Head);
            if (equipped && (GetItemInSlot(InventorySlot.Chest, owner) == item || GetItemPossessor(item) != owner))
                throw new InvalidOperationException("Converted headgear was not retained by its owner.");
        }
        finally
        {
            if (equipped)
            {
                // Unequip/re-equip may briefly clamp a pool. Keep the prior
                // current amount, bounded by the final legitimate maximum.
                SetCurrentHitPoints(owner, Math.Min(hp, GetMaxHitPoints(owner)));
                if (record != null)
                {
                    record = DB.Get<Player>(GetObjectUUID(owner));
                    record.FP = Math.Min(fp, Stat.GetMaxFP(owner, record));
                    record.Stamina = Math.Min(stamina, Stat.GetMaxStamina(owner, record));
                    DB.Set(record);
                }
                else
                {
                    SetLocalInt(owner, "FP", Math.Min(fp, Stat.GetMaxFP(owner)));
                    SetLocalInt(owner, "STAMINA", Math.Min(stamina, Stat.GetMaxStamina(owner)));
                }
                StatRecord.RefreshCombatReadinessEquipment(owner);
            }
        }
        return true;
    }

    /// <summary>Changes only saved slot/type/model fields; UUIDs and every unrelated GFF payload stay intact.</summary>
    public static bool MigrateSerializedObject(string original, out string migrated)
    {
        migrated = original;
        // As with loot stat revision, saved NPC creatures retain authored gear.
        // Player BIC equipment must be repaired on login, with its DB record
        // loaded, so native unequip can remove the counted contribution once.
        if (string.IsNullOrWhiteSpace(original) || StoredObjectData.IsCreatureData(original)) return false;
        migrated = StoredObjectMigrations.RepairHeadgearSlots(original);
        return migrated != original;
    }

    internal static string MigrateDroid(string original, Func<string, string> migrateItem = null, bool repairHeadgear = true)
    {
        if (string.IsNullOrWhiteSpace(original)) return original;
        migrateItem ??= data => MigrateSerializedObject(data, out var migrated) ? migrated : data;
        var droid = JObject.Parse(original);
        var changed = false;
        var movedInventoryIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in new[] { "SerializedCPU", "SerializedHead", "SerializedBody", "SerializedArms", "SerializedLegs" })
        {
            var data = (string)droid[field];
            var migrated = migrateItem(data);
            if (data == migrated) continue;
            droid[field] = migrated;
            changed = true;
        }
        foreach (var field in new[] { "EquippedItems", "Inventory" })
        {
            if (droid[field] is not JObject items) continue;
            foreach (var entry in items.Properties().ToArray())
            {
                // A chest item stowed earlier in this pass is already migrated.
                if (field == "Inventory" && movedInventoryIds.Contains(entry.Name)) continue;
                // Capture the legacy root before conversion; nested gear must
                // not move its containing bag out of an equipment slot.
                var originalItem = (string)entry.Value;
                var chestHeadgear = repairHeadgear && StoredObjectMigrations.IsLegacyHeadgearRoot(originalItem);
                var correction = repairHeadgear ? StoredObjectMigrations.GetEquipmentSlotCorrection(originalItem) : null;
                var previousSlot = chestHeadgear ? InventorySlot.Chest : correction?.Previous ?? InventorySlot.Arms;
                var targetSlot = chestHeadgear ? InventorySlot.Head : correction?.Target ?? previousSlot;
                var moveSlot = targetSlot != previousSlot &&
                    (field == "EquippedItems" && (entry.Name == previousSlot.ToString() || entry.Name == ((int)previousSlot).ToString()) ||
                     field == "Inventory" && entry.Name.StartsWith(Droid.GetPendingItemRestoreKey(previousSlot, ""), StringComparison.Ordinal));
                var migrated = migrateItem(originalItem);
                if (originalItem == migrated) continue;
                if (moveSlot)
                {
                    // The pending-restore path tries the corrected slot on summon;
                    // occupied slots or validation failure leave it carried.
                    if (droid["Inventory"] is not JObject inventory)
                    {
                        inventory = new JObject();
                        droid["Inventory"] = inventory;
                    }
                    var id = StoredObjectMigrations.ReadRootString(migrated, "DROID_ITEM_ID");
                    if (string.IsNullOrWhiteSpace(id) || inventory.Property(id) != null ||
                        inventory.Property(Droid.GetPendingItemRestoreKey(targetSlot, id)) != null)
                    {
                        id = Guid.NewGuid().ToString();
                        migrated = StoredObjectMigrations.SetRootString(migrated, "DROID_ITEM_ID", id);
                    }
                    var restoreKey = Droid.GetPendingItemRestoreKey(targetSlot, id);
                    inventory[restoreKey] = migrated;
                    movedInventoryIds.Add(restoreKey);
                    entry.Remove();
                }
                else entry.Value = migrated;
                changed = true;
            }
        }
        return changed ? droid.ToString(Formatting.None) : original;
    }
}
