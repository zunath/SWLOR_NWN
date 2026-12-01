using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.NWN.API.Engine;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.MigrationDefinition
{
    internal static class ObsoleteItemMigration
    {
        private const string ConstructedDroidVariable = "CONSTRUCTED_DROID";

        /// <summary>The replacement blueprint of every converted item.</summary>
        internal static IEnumerable<string> ConversionResRefs => ObsoleteItemResRefs.Conversions.Values;

        /// <summary>
        /// Creates a replacement stack, retains its droid inventory key, and detaches the retired item before saving its owner.
        /// </summary>
        public static uint ConvertItem(uint item, string replacementResRef, MigrationItemDisposal disposal)
        {
            var possessor = GetItemPossessor(item, true);
            var target = GetIsObjectValid(possessor) ? possessor : GetObjectByTag("TEMP_ITEM_STORAGE");
            var replacement = CreateItemOnObject(replacementResRef, target, GetItemStackSize(item));
            if (!GetIsObjectValid(replacement))
                throw new InvalidOperationException($"Could not create migration replacement '{replacementResRef}'.");

            try
            {
                // Droid inventories use this local to identify the separately serialized item.
                var droidItemId = GetLocalString(item, "DROID_ITEM_ID");
                if (!string.IsNullOrWhiteSpace(droidItemId))
                    SetLocalString(replacement, "DROID_ITEM_ID", droidItemId);

                disposal.Remove(item);
                return replacement;
            }
            catch
            {
                MigrationObject.DestroyTemporaryObject(replacement);
                throw;
            }
        }

        /// <summary>
        /// Sweeps live equipment, carried inventory, and serialized droid contents for retired items and historical instructions.
        /// </summary>
        public static bool RemoveObsoleteItemsFromObject(
            uint obj,
            out int removedCount,
            out int migratedDroidPerkCount)
        {
            using var disposal = new MigrationItemDisposal();
            return RemoveObsoleteItemsInPass(obj, disposal, out removedCount, out migratedDroidPerkCount);
        }

        /// <summary>
        /// Runs an object sweep using the caller-owned disposal context and reports item and droid-state changes.
        /// </summary>
        public static bool RemoveObsoleteItemsInPass(
            uint obj,
            MigrationItemDisposal disposal,
            out int removedCount,
            out int migratedDroidPerkCount)
        {
            var result = new MigrationResult(disposal);
            RemoveObsoleteItemsFromObject(obj, result);
            removedCount = result.RemovedItems;
            migratedDroidPerkCount = result.MigratedDroidPerks;

            return result.Changed;
        }

        /// <summary>
        /// Sweeps live equipment, carried inventory, and serialized droid contents for retired items and historical instructions.
        /// </summary>
        private static void RemoveObsoleteItemsFromObject(uint obj, MigrationResult result)
        {
            if (!GetIsObjectValid(obj))
                return;

            var objectType = GetObjectType(obj);

            if (objectType == ObjectType.Item)
            {
                var resref = GetResRef(obj);
                if (ObsoleteItemResRefs.TryGetConversionResRef(resref, out var replacementResRef))
                {
                    ConvertItem(obj, replacementResRef, result.Disposal);
                    result.RemovedItems++;
                    return;
                }

                if (ObsoleteItemResRefs.IsObsoleteResRef(resref))
                {
                    result.Disposal.Remove(obj);
                    result.RemovedItems++;
                    return;
                }

                RemoveObsoleteItemsFromConstructedDroid(obj, result);
            }
            else if (objectType == ObjectType.Creature)
            {
                for (var index = 0; index < NumberOfInventorySlots; index++)
                {
                    RemoveObsoleteItemsFromObject(GetItemInSlot((InventorySlot)index, obj), result);
                }
            }

            if (!GetIsObjectValid(obj) || !GetHasInventory(obj))
                return;

            // Moving a retired item out of its container changes the native
            // inventory cursor. Snapshot all entries before removing any of them.
            var inventory = new List<uint>();
            for (var item = GetFirstItemInInventory(obj); GetIsObjectValid(item); item = GetNextItemInInventory(obj))
                inventory.Add(item);

            foreach (var item in inventory)
                RemoveObsoleteItemsFromObject(item, result);
        }

        public static bool RemoveObsoleteItemsFromSerializedObject(
            string serializedObject,
            out string migratedSerializedObject,
            out bool removedRoot,
            out int removedCount)
        {
            return RemoveObsoleteItemsFromSerializedObject(
                serializedObject,
                out migratedSerializedObject,
                out removedRoot,
                out removedCount,
                out _);
        }

        /// <summary>
        /// Owns one disposal scope for a saved-object sweep and reports whether the root itself was retired.
        /// </summary>
        public static bool RemoveObsoleteItemsFromSerializedObject(
            string serializedObject,
            out string migratedSerializedObject,
            out bool removedRoot,
            out int removedCount,
            out int migratedDroidPerkCount)
        {
            using var disposal = new MigrationItemDisposal();
            return RemoveSerializedItemsInPass(serializedObject, disposal, out migratedSerializedObject,
                out removedRoot, out removedCount, out migratedDroidPerkCount);
        }

        /// <summary>
        /// Migrates a saved root or nested droid record with shared disposal capacity and guaranteed temporary-object cleanup.
        /// </summary>
        private static bool RemoveSerializedItemsInPass(
            string serializedObject,
            MigrationItemDisposal disposal,
            out string migratedSerializedObject,
            out bool removedRoot,
            out int removedCount,
            out int migratedDroidPerkCount)
        {
            var result = new MigrationResult(disposal);
            migratedSerializedObject = serializedObject;
            removedRoot = false;
            removedCount = 0;
            migratedDroidPerkCount = 0;

            if (string.IsNullOrWhiteSpace(serializedObject))
                return false;

            var obj = MigrationObject.Deserialize(serializedObject);
            if (!GetIsObjectValid(obj))
                return false;

            try
            {
                if (GetObjectType(obj) == ObjectType.Item)
                {
                    var resref = GetResRef(obj);
                    if (ObsoleteItemResRefs.TryGetConversionResRef(resref, out var replacementResRef))
                    {
                        var replacement = ConvertItem(obj, replacementResRef, result.Disposal);
                        try
                        {
                            migratedSerializedObject = MigrationObject.Serialize(replacement);
                            removedCount = 1;
                            return true;
                        }
                        finally
                        {
                            MigrationObject.DestroyTemporaryObject(replacement);
                        }
                    }

                    if (ObsoleteItemResRefs.IsObsoleteResRef(resref))
                    {
                        removedRoot = true;
                        removedCount = 1;
                        return true;
                    }
                }

                RemoveObsoleteItemsFromObject(obj, result);
                removedCount = result.RemovedItems;
                migratedDroidPerkCount = result.MigratedDroidPerks;
                if (!result.Changed)
                {
                    return false;
                }

                migratedSerializedObject = MigrationObject.Serialize(obj, serializedObject);
                return true;
            }
            finally
            {
                MigrationObject.DestroyTemporaryObject(obj);
            }
        }

        /// <summary>
        /// Removes retired serialized equipment and reconciles historical learned, active, and displayed droid instructions.
        /// </summary>
        private static void RemoveObsoleteItemsFromConstructedDroid(uint item, MigrationResult result)
        {
            var serialized = GetLocalString(item, ConstructedDroidVariable);
            if (string.IsNullOrWhiteSpace(serialized))
                return;

            var droid = JsonConvert.DeserializeObject<ConstructedDroid>(serialized);
            if (droid == null)
                return;

            var changed = false;
            changed |= RemoveObsoleteItemsFromDroidField(droid.SerializedCPU, value => droid.SerializedCPU = value, result);
            changed |= RemoveObsoleteItemsFromDroidField(droid.SerializedHead, value => droid.SerializedHead = value, result);
            changed |= RemoveObsoleteItemsFromDroidField(droid.SerializedBody, value => droid.SerializedBody = value, result);
            changed |= RemoveObsoleteItemsFromDroidField(droid.SerializedArms, value => droid.SerializedArms = value, result);
            changed |= RemoveObsoleteItemsFromDroidField(droid.SerializedLegs, value => droid.SerializedLegs = value, result);
            changed |= RemoveObsoleteItemsFromDroidDictionary(droid.EquippedItems, result);
            changed |= RemoveObsoleteItemsFromDroidDictionary(droid.Inventory, result);

            droid.ActivePerks ??= new List<DroidPerk>();
            // Numeric instructions in old controllers refer to historical perks.
            // Reused IDs must not grant unrelated replacement abilities.
            var droidStateChanged = RemoveReassignedDroidPerks(droid.ActivePerks);
            droidStateChanged |= RemoveReassignedDroidPerks(droid.LearnedPerks);
            var activeInstructionProperties = LoadDroidInstructionProperties(item);
            droidStateChanged |= MergeDroidPerks(droid.ActivePerks, activeInstructionProperties);

            var controllerStats = Droid.LoadDroidItemPropertyDetails(item);
            droidStateChanged |= DroidInstructions.Normalize(droid, controllerStats.Tier, controllerStats.AISlots);
            droidStateChanged |= SyncDroidInstructionProperties(item, droid.ActivePerks);
            changed |= droidStateChanged;

            if (!changed)
                return;

            SetLocalString(item, ConstructedDroidVariable, JsonConvert.SerializeObject(droid));
            if (droidStateChanged)
                result.MigratedDroidPerks++;
        }

        /// <summary>
        /// Replaces or clears one serialized droid component and accumulates its migration counts.
        /// </summary>
        private static bool RemoveObsoleteItemsFromDroidField(
            string serializedObject,
            Action<string> setSerializedObject,
            MigrationResult result)
        {
            if (!RemoveSerializedItemsInPass(
                    serializedObject,
                    result.Disposal,
                    out var migratedSerializedObject,
                    out var removedRoot,
                    out var serializedRemovedCount,
                    out var serializedDroidPerkCount))
                return false;

            setSerializedObject(removedRoot ? string.Empty : migratedSerializedObject);
            result.RemovedItems += serializedRemovedCount;
            result.MigratedDroidPerks += serializedDroidPerkCount;
            return true;
        }

        /// <summary>
        /// Migrates each saved droid inventory entry, removing retired roots without invalidating dictionary enumeration.
        /// </summary>
        private static bool RemoveObsoleteItemsFromDroidDictionary<TKey>(
            Dictionary<TKey, string> serializedObjects,
            MigrationResult result)
        {
            if (serializedObjects == null || serializedObjects.Count <= 0)
                return false;

            var changed = false;
            foreach (var key in serializedObjects.Keys.ToList())
            {
                if (!RemoveSerializedItemsInPass(
                        serializedObjects[key],
                        result.Disposal,
                        out var migratedSerializedObject,
                        out var removedRoot,
                        out var serializedRemovedCount,
                        out var serializedDroidPerkCount))
                    continue;

                if (removedRoot)
                    serializedObjects.Remove(key);
                else
                    serializedObjects[key] = migratedSerializedObject;

                result.RemovedItems += serializedRemovedCount;
                result.MigratedDroidPerks += serializedDroidPerkCount;
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Removes historical instructions whose numeric IDs now identify different abilities.
        /// </summary>
        internal static bool RemoveReassignedDroidPerks(List<DroidPerk> perks)
        {
            return perks?.RemoveAll(perk => perk != null &&
                LegacyPerkRefundMigration.IsReassignedLegacyPerk(perk.Perk)) > 0;
        }

        /// <summary>
        /// Reads surviving instruction properties and excludes reassigned historical IDs before normalization.
        /// </summary>
        private static List<DroidPerk> LoadDroidInstructionProperties(uint item)
        {
            var result = new List<DroidPerk>();
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) != ItemPropertyType.DroidInstruction)
                    continue;

                var perkType = (PerkType)GetItemPropertySubType(ip);
                var level = GetItemPropertyCostTableValue(ip);
                if (!LegacyPerkRefundMigration.IsReassignedLegacyPerk(perkType) &&
                    DroidInstructions.TryNormalize(new DroidPerk(perkType, level), out var normalized))
                    result.Add(normalized);
            }

            return result;
        }

        internal static bool MergeDroidPerks(List<DroidPerk> target, IEnumerable<DroidPerk> source)
        {
            var changed = false;
            var existing = target
                .Where(value => value != null)
                .Select(x => (x.Perk, x.Level))
                .ToHashSet();

            foreach (var perk in source)
            {
                if (!existing.Add((perk.Perk, perk.Level)))
                    continue;

                target.Add(new DroidPerk(perk.Perk, perk.Level));
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Makes inspection properties match normalized active instructions using immediate native property removal.
        /// </summary>
        private static bool SyncDroidInstructionProperties(uint item, IReadOnlyList<DroidPerk> activePerks)
        {
            var existingProperties = new List<ItemProperty>();
            var existingPerks = new List<DroidPerk>();

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) != ItemPropertyType.DroidInstruction)
                    continue;

                existingProperties.Add(ip);
                existingPerks.Add(new DroidPerk((PerkType)GetItemPropertySubType(ip), GetItemPropertyCostTableValue(ip)));
            }

            if (AreEqualDroidPerks(existingPerks, activePerks))
                return false;

            foreach (var ip in existingProperties)
            {
                MigrationObject.RemoveProperty(item, ip);
            }

            foreach (var perk in activePerks)
            {
                MigrationObject.AddProperty(
                    item,
                    ItemPropertyCustom(ItemPropertyType.DroidInstruction, (int)perk.Perk, perk.Level),
                    AddItemPropertyPolicy.IgnoreExisting);
            }

            return true;
        }

        /// <summary>
        /// Compares ordered instruction identities and ranks so unchanged controllers need no save.
        /// </summary>
        internal static bool AreEqualDroidPerks(IReadOnlyList<DroidPerk> left, IReadOnlyList<DroidPerk> right)
        {
            if (left.Count != right.Count)
                return false;

            for (var index = 0; index < left.Count; index++)
            {
                if (left[index].Perk != right[index].Perk ||
                    left[index].Level != right[index].Level)
                {
                    return false;
                }
            }

            return true;
        }

        private sealed class MigrationResult
        {
            public MigrationItemDisposal Disposal { get; }
            public MigrationResult(MigrationItemDisposal disposal) => Disposal = disposal;
            public int RemovedItems { get; set; }
            public int MigratedDroidPerks { get; set; }

            public bool Changed => RemovedItems > 0 || MigratedDroidPerks > 0;
        }
    }
}
