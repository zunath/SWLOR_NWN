using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap
{
    public sealed class TintMapItemColorCarry
    {
        public IReadOnlyDictionary<TintMapLayerType, IReadOnlyList<TintMapItemColorSource>> Sources { get; }

        public TintMapItemColorCarry(
            IReadOnlyDictionary<TintMapLayerType, IReadOnlyList<TintMapItemColorSource>> sources)
        {
            Sources = sources;
        }
    }

    public readonly record struct TintMapItemColorSource(
        string MaterialResref,
        string VariableName,
        int? StoredValue);

    public static class TintMapService
    {
        private const float RefreshDelaySeconds = 0.2f;
        private const string AreaCompatibilityRefreshVariable = "TINT_MAP_COMPAT_REFRESHED";

        private readonly record struct ItemColorCarryRevisionScope(
            TintMapLayerType Layer,
            AppearanceArmor ArmorPart);

        private sealed class PendingItemColorCarryLineage
        {
            public HashSet<uint> Items { get; } = new();
            public Dictionary<ItemColorCarryRevisionScope, int> Revisions { get; } = new();
            public int PendingCount { get; set; }
        }

        private static readonly object PendingItemColorCarryLock = new();
        private static readonly Dictionary<uint, Guid> ItemColorCarryLineages = new();
        private static readonly Dictionary<Guid, PendingItemColorCarryLineage> PendingItemColorCarries = new();

        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void OnModuleEnter()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player))
                return;

            RestorePlayerOverrides(player);
            // Restore tint locals from the player record before any queued model refresh.
            // Keep unrelated material overrides during relog restore.
            DelayCommand(1f, () => ApplyCurrentColors(player, resetShaderOverrides: false));
        }

        [NWNEventHandler(ScriptName.OnPlayerSpawn)]
        public static void OnPlayerSpawn()
        {
            QueueRefresh(OBJECT_SELF, resetShaderOverrides: false);
        }

        [NWNEventHandler(ScriptName.OnCreatureSpawnAfter)]
        [NWNEventHandler(ScriptName.OnDroidSpawn)]
        public static void OnCreatureSpawn()
        {
            QueueRefresh(OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void OnAreaEnter()
        {
            var creature = GetEnteringObject();
            if (GetObjectType(creature) != ObjectType.Creature)
                return;

            QueueRefresh(creature, resetShaderOverrides: !GetIsPC(creature));
            if (GetIsPC(creature) || GetIsDM(creature) || GetIsDMPossessed(creature))
            {
                var area = GetArea(creature);
                if (!GetIsObjectValid(area) ||
                    GetLocalInt(area, AreaCompatibilityRefreshVariable) != 0)
                {
                    return;
                }

                SetLocalInt(area, AreaCompatibilityRefreshVariable, 1);
                QueueOtherCreaturesInArea(area, creature);
                QueueWorldItemsInArea(area);
            }
        }

        [NWNEventHandler(ScriptName.OnModuleUnacquire)]
        public static void OnModuleUnacquire()
        {
            QueueItemRefresh(GetModuleItemLost());
        }

        [NWNEventHandler(ScriptName.OnModuleEquip)]
        public static void OnModuleEquip()
        {
            QueueRefresh(GetPCItemLastEquippedBy());
        }

        [NWNEventHandler(ScriptName.OnModuleUnequip)]
        public static void OnModuleUnequip()
        {
            HelmetModelRenderer.Release(GetPCItemLastUnequipped());
            QueueRefresh(GetPCItemLastUnequippedBy());
        }

        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public static void OnAppearanceItemUnequipped()
        {
            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
            if (GetIsObjectValid(item) && GetItemInSlot(InventorySlot.Head, OBJECT_SELF) != item)
                HelmetModelRenderer.Release(item);
        }

        [NWNEventHandler(ScriptName.OnItemEquipValidateBefore)]
        public static void OnAppearanceItemEquipping()
        {
            var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
            if (GetIsObjectValid(item) && GetItemInSlot(InventorySlot.Head, OBJECT_SELF) != item)
                HelmetModelRenderer.ClearStaleProjectionMarker(item);
        }

        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        public static void OnAppearanceEquipmentChanged()
        {
            var creature = OBJECT_SELF;
            // Module equipment events cover players. Native events also cover ordinary NPCs,
            // including inventory changes made by a DM without possessing the wearer.
            if (GetIsPC(creature) && !GetIsDMPossessed(creature))
                return;

            QueueRefreshAndEditor(creature, GetMaster(creature));
        }

        [NWNEventHandler(ScriptName.OnAppearanceEdit)]
        public static void OnAppearanceEdit()
        {
            ApplyCurrentColors(OBJECT_SELF);
        }

        public static void ApplyCurrentColors(uint creature, bool resetShaderOverrides = true)
        {
            if (!GetIsObjectValid(creature))
                return;

            PowerGloveFit.Apply(creature);
            HornFit.Apply(creature);
            TwinPistolEquipment.RefreshAppearance(creature);
            WeaponHandFit.Apply(creature);

            // Rebuild the complete tint state in one pass. Parameter-scoped wildcard resets are
            // not reliable for modular creatures: on the game client they can discard palette
            // rows already written for other layers, which leaves equipped clothing at row zero.
            // A complete reset also removes legacy wildcard values left by older implementations
            // before the current material-scoped values are installed.
            var selections = TintMapModelResolver.GetCurrentSelections(creature);
            var rendersRobeRgb = RobeModelRenderer.Apply(creature, selections);
            HelmetModelRenderer.Apply(creature, selections);
            NeckModelRenderer.Apply(creature);
            ShoulderModelRenderer.Apply(creature);
            PartSkinModelRenderer.Apply(creature);
            ProjectNativeRobeColors(creature, selections, rendersRobeRgb);
            ApplyEquippedHelmetColors(creature, selections, resetShaderOverrides);
            if (resetShaderOverrides)
                ResetMaterialShaderUniforms(creature);
            CloakTintRenderer.Apply(creature, selections);
            var creatureLayers = new HashSet<TintMapLayerType>();
            foreach (var selection in selections)
            {
                foreach (var layer in selection.Material.Layers)
                {
                    if (TintMapVariable.IsCreatureColorLayer(layer))
                    {
                        creatureLayers.Add(layer);
                        continue;
                    }

                    WriteMaterialColor(
                        creature,
                        selection.Material.Resref,
                        layer,
                        GetEffectiveColor(creature, selection, layer));
                }
            }

            foreach (var layer in creatureLayers)
            {
                ApplyCreatureColor(
                    creature,
                    selections,
                    layer,
                    GetEffectiveCreatureColor(creature, layer));
            }

            // Install authored material exceptions after the model-wide semantic defaults.
            // Toolset edits retire TMC_* and preserve untouched sibling TM_* colors.
            foreach (var selection in selections)
            {
                foreach (var layer in selection.Material.Layers.Where(TintMapVariable.IsCreatureColorLayer))
                {
                    var saved = GetSavedColor(selection, layer);
                    if (saved > 0)
                        WriteMaterialColor(creature, selection.Material.Resref, layer,
                            GetEffectiveColor(creature, selection, layer));
                }
            }
            ProgFxCoatRenderer.Apply(creature, selections, resetShaderOverrides);
            HeadLodColorRefresh.Update(creature, selections);
        }

        internal static IReadOnlyList<(string Material, TintMapLayerType Layer, TintMapColorSelection Color)>
            CaptureLodHeadColors(uint creature, IReadOnlyList<TintMapMaterialSelection> selections)
        {
            var colors = new List<(string, TintMapLayerType, TintMapColorSelection)>();
            foreach (var selection in selections.Where(HeadTintChannels.IsHead))
            {
                foreach (var layer in selection.Material.Layers)
                    colors.Add((selection.Material.Resref, layer, GetEffectiveColor(creature, selection, layer)));
            }
            return colors;
        }

        internal static void RefreshLodHeadColors(uint creature,
            IReadOnlyList<(string Material, TintMapLayerType Layer, TintMapColorSelection Color)> colors, int sequence)
        {
            foreach (var color in colors)
                WriteMaterialColor(creature, color.Material, color.Layer, color.Color, sequence);
        }

        private static void ProjectNativeRobeColors(uint creature, IReadOnlyList<TintMapMaterialSelection> selections,
            bool rendersRobeRgb)
        {
            // The client replays material uniforms on the body/head/attachments, but omits its
            // separate robe Gob. Tiny PLT resources carry these native palette values to the shader.
            var robes = selections.Where(selection => !rendersRobeRgb && selection.ArmorPart == AppearanceArmor.Robe).ToList();
            var creatureStateChanged = false;
            foreach (var layer in Enum.GetValues<TintMapLayerType>().Where(TintMapVariable.IsCreatureColorLayer))
            {
                var channel = GetCreatureColorChannel(layer);
                var nativeColor = GetColor(creature, channel);
                var active = robes.Any(selection => selection.Material.Layers.Contains(layer)) &&
                             TintMapColor.TryFromStoredValue(
                                 GetLocalInt(creature, GetCreatureCustomColorStateVariable(layer)), out _);
                var update = ResolveNativePaletteUpdate(creature, (int)layer, nativeColor,
                    active ? GetEffectiveCreatureColor(creature, layer).PaletteColorId : null);
                creatureStateChanged |= StoreNativePaletteUpdate(creature, (int)layer, update);
                if (update.Color != nativeColor)
                    SWLOR.NWN.API.NWScript.NWScript.SetColor(creature, channel, update.Color);
            }

            if (creatureStateChanged && Droid.IsDroid(creature))
            {
                var controller = Droid.GetControllerItem(creature);
                if (GetIsObjectValid(controller))
                {
                    var droid = Droid.LoadConstructedDroid(controller);
                    foreach (var layer in Enum.GetValues<TintMapLayerType>().Where(TintMapVariable.IsCreatureColorLayer))
                    {
                        foreach (var name in new[] { TintMapNativePaletteProjection.BaselineName((int)layer),
                                     TintMapNativePaletteProjection.LastAppliedName((int)layer) })
                        {
                            var value = GetLocalInt(creature, name);
                            if (value > 0)
                                droid.TintOverrides[name] = value;
                            else
                                droid.TintOverrides.Remove(name);
                        }
                    }
                    Droid.SaveConstructedDroid(controller, droid);
                }
            }

            var item = GetItemInSlot(InventorySlot.Chest, creature);
            if (!GetIsObjectValid(item))
                return;

            var changes = new List<(int Index, int Color)>();
            var itemStateChanged = false;
            foreach (var layer in Enum.GetValues<TintMapLayerType>().Where(layer => !TintMapVariable.IsCreatureColorLayer(layer)))
            {
                if (!TryGetArmorColorChannel(layer, out var channel))
                    continue;
                var colorIndex = ArmorColorIndexCalculator.CalculatePerPart(AppearanceArmor.Robe, channel);
                var nativeColor = GetItemAppearance(item, ItemAppearanceType.ArmorColor, colorIndex);
                var hasExplicitPreset = GetLocalInt(item,
                    ArmorColorIndexCalculator.GetPerPartOverrideVariableName(AppearanceArmor.Robe, channel)) > 0;
                var inheritedColor = ArmorColorIndexCalculator.ShouldUsePerPartColor(nativeColor, hasExplicitPreset)
                    ? nativeColor : 255;
                var selection = robes.FirstOrDefault(selection => selection.PaletteSource == item &&
                    selection.Material.Layers.Contains(layer) && GetSavedColor(selection, layer) > 0);
                var update = ResolveNativePaletteUpdate(item, colorIndex, nativeColor,
                    selection == null ? null : GetEffectiveColor(creature, selection, layer).PaletteColorId,
                    inheritedColor);
                itemStateChanged |= StoreNativePaletteUpdate(item, colorIndex, update);
                if (update.Color != nativeColor)
                    changes.Add((colorIndex, update.Color));
            }

            for (var index = 0; index < changes.Count; index++)
            {
                var change = changes[index];
                ItemPlugin.SetItemAppearance(item, ItemAppearanceType.ArmorColor, change.Index, change.Color,
                    updateCreatureAppearance: index == changes.Count - 1);
            }
            if (changes.Count > 0 && GetIsPC(creature))
            {
                // NWNX refreshes the client item without changing ownership. Its destroy packet
                // clears client quickbar references; resend only still-current server references.
                DelayCommand(RefreshDelaySeconds, () => RestoreNativePaletteQuickbar(creature, item));
            }
            if (itemStateChanged || changes.Count > 0)
                Droid.UpdateEquippedItemSnapshot(creature, item);
        }

        private static void ApplyEquippedHelmetColors(
            uint creature,
            IReadOnlyList<TintMapMaterialSelection> selections,
            bool resetShaderOverrides = true)
        {
            var helmet = GetItemInSlot(InventorySlot.Head, creature);
            if (!GetIsObjectValid(helmet))
                return;
            // The client does not replay creature rows onto its worn helmet attachment.
            // Publish the exact same effective colors on the equipped item itself.
            if (resetShaderOverrides)
                ResetMaterialShaderUniforms(helmet);
            foreach (var selection in selections.Where(selection => selection.IsWornHelmet))
            {
                foreach (var layer in selection.Material.Layers)
                    WriteMaterialColor(helmet, selection.Material.Resref, layer,
                        GetEffectiveColor(creature, selection, layer));
            }
        }

        private static void RestoreNativePaletteQuickbar(uint creature, uint item)
        {
            if (!GetIsObjectValid(creature) || !GetIsPC(creature) || !GetIsObjectValid(item))
                return;
            for (var slot = 0; slot < 36; slot++)
            {
                var entry = PlayerPlugin.GetQuickBarSlot(creature, slot);
                if (entry.Item == item || entry.SecondaryItem == item)
                    PlayerPlugin.SetQuickBarSlot(creature, slot, entry);
            }
        }

        private static TintMapNativePaletteProjection.Update ResolveNativePaletteUpdate(
            uint target, int channel, int nativeColor, int? projectedColor, int? inheritedColor = null)
        {
            return TintMapNativePaletteProjection.Resolve(nativeColor,
                GetLocalInt(target, TintMapNativePaletteProjection.BaselineName(channel)),
                GetLocalInt(target, TintMapNativePaletteProjection.LastAppliedName(channel)),
                projectedColor, inheritedColor);
        }

        private static bool StoreNativePaletteUpdate(uint target, int channel, TintMapNativePaletteProjection.Update update)
        {
            var changed = false;
            foreach (var (name, value) in new[]
                     {
                         (TintMapNativePaletteProjection.BaselineName(channel), update.Baseline),
                         (TintMapNativePaletteProjection.LastAppliedName(channel), update.LastApplied)
                     })
            {
                if (GetLocalInt(target, name) == value)
                    continue;
                changed = true;
                if (value > 0)
                    SetLocalInt(target, name, value);
                else
                    DeleteLocalInt(target, name);
            }
            return changed;
        }

        private static int GetNativePaletteBaseline(uint target, int channel, int nativeColor)
        {
            return TintMapNativePaletteProjection.GetBaseline(nativeColor,
                GetLocalInt(target, TintMapNativePaletteProjection.BaselineName(channel)),
                GetLocalInt(target, TintMapNativePaletteProjection.LastAppliedName(channel)));
        }

        public static void ApplyCurrentItemColors(uint item)
        {
            if (!GetIsObjectValid(item) ||
                GetObjectType(item) != ObjectType.Item ||
                GetIsObjectValid(GetItemPossessor(item)))
            {
                return;
            }

            ResetMaterialShaderUniforms(item);

            foreach (var selection in TintMapModelResolver.GetWorldItemSelections(item))
            {
                foreach (var layer in selection.Material.Layers)
                {
                    WriteMaterialColor(
                        item,
                        selection.Material.Resref,
                        layer,
                        GetEffectiveColor(OBJECT_INVALID, selection, layer));
                }
            }
        }

        public static void SetColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            TintMapColor color)
        {
            SetColor(creature, selection, layer, color, invalidatePendingCarry: true);
        }

        private static void SetColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            TintMapColor color,
            bool invalidatePendingCarry)
        {
            SetStoredColor(
                creature,
                selection,
                layer,
                color.ToStoredValue(),
                invalidatePendingCarry);
        }

        public static void SetPaletteColor(uint creature, TintMapMaterialSelection selection,
            TintMapLayerType layer, int colorId)
        {
            if (colorId < 0 || colorId >= TintMapMaterialRegistry.PaletteColorCount ||
                !selection.Material.Layers.Contains(layer))
                return;
            SetStoredColor(creature, selection, layer, colorId + 1, invalidatePendingCarry: true);
        }

        public static void CaptureCurrentHeadColors(uint creature)
        {
            if (!GetIsObjectValid(creature))
                return;

            var selections = TintMapModelResolver.GetCurrentSelections(creature)
                .Where(HeadTintChannels.IsHead).ToList();
            foreach (var layer in selections.SelectMany(selection => selection.Material.Layers)
                         .Where(layer => !TintMapVariable.IsCreatureColorLayer(layer)).Distinct())
            {
                var stateVariable = TintMapVariable.GetHeadColorStateName(layer);
                if (GetLocalInt(creature, stateVariable) != 0)
                    continue;

                // Carry legacy explicit material edits, leaving defaults and outfit dyes inherited.
                var colors = selections.Where(selection => selection.Material.Layers.Contains(layer))
                    .Select(selection => GetSavedColor(selection, layer, includeGlobalColor: false))
                    .Distinct().ToList();
                if (colors.Count == 1 && colors[0] > 0)
                {
                    SetLocalInt(creature, stateVariable, colors[0]);
                    SaveDroidOverrides(creature, new[] { stateVariable }, colors[0]);
                }
            }
            SavePlayerOverrides(creature);
        }

        public static void ResetHeadColorToInheritance(uint creature, TintMapLayerType layer)
        {
            if (!GetIsObjectValid(creature) || TintMapVariable.IsCreatureColorLayer(layer))
                return;

            var headMaterials = TintMapMaterialRegistry.GetHeadMaterialResrefs(layer);
            var variables = GetItemTintOverrides(creature).Keys
                .Where(name => TintMapVariable.TryParse(name, out var material, out var savedLayer) &&
                               savedLayer == layer && headMaterials.Contains(material))
                .ToList();
            foreach (var variable in variables)
                DeleteLocalInt(creature, variable);

            RemoveDroidOverrides(creature, variables);
            var state = TintMapVariable.GetHeadColorStateName(layer);
            SetLocalInt(creature, state, TintMapVariable.HeadColorInheritance);
            SaveDroidOverrides(creature, new[] { state }, TintMapVariable.HeadColorInheritance);
            SavePlayerOverrides(creature);
            ApplyCurrentColorsAndPublish(creature);
        }

        private static void SetStoredColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            int savedColor,
            bool invalidatePendingCarry)
        {
            var paletteSource = selection.GetPaletteSource(layer);
            if (invalidatePendingCarry)
                MarkPendingItemColorEdit(paletteSource, layer, selection.ArmorPart);

            var variableName = TintMapVariable.GetName(selection.Material.Resref, layer);
            var setVariables = GetEquivalentItemTintVariables(
                paletteSource,
                selection,
                layer);
            if (!setVariables.Contains(variableName, StringComparer.Ordinal))
                setVariables.Add(variableName);
            foreach (var setVariable in setVariables)
            {
                SetLocalInt(paletteSource, setVariable, savedColor);
            }

            if (HeadTintChannels.IsHead(selection) && !TintMapVariable.IsCreatureColorLayer(layer))
            {
                var stateVariable = TintMapVariable.GetHeadColorStateName(layer);
                SetLocalInt(paletteSource, stateVariable, savedColor);
                SaveDroidOverride(creature, selection, layer, stateVariable, savedColor);
                SavePlayerOverrides(creature);
            }

            SaveDroidOverride(creature, selection, layer, variableName, savedColor);
            ApplyColor(
                creature,
                selection,
                layer,
                GetEffectiveColor(creature, selection, layer));
            ApplyCurrentColorsAndPublish(creature);
        }

        public static void ResetColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            int? paletteColor = null)
        {
            var variableName = TintMapVariable.GetName(selection.Material.Resref, layer);
            var paletteSource = selection.GetPaletteSource(layer);
            MarkPendingItemColorEdit(paletteSource, layer, selection.ArmorPart);
            var resetVariables = GetEquivalentItemTintVariables(
                paletteSource,
                selection,
                layer);
            if (!resetVariables.Contains(variableName, StringComparer.Ordinal))
                resetVariables.Add(variableName);
            var savedPaletteColor = GetObjectType(paletteSource) == ObjectType.Item &&
                                    TintMapColor.TryFromStoredValue(
                                        GetLocalInt(
                                            paletteSource,
                                            TintMapVariable.GetItemGlobalColorStateName(layer)),
                                        out _)
                ? paletteColor.HasValue
                    ? paletteColor.Value + 1
                    : GetStandardColor(creature, selection, layer) + 1
                : 0;
            foreach (var resetVariable in resetVariables)
            {
                if (savedPaletteColor > 0)
                    SetLocalInt(paletteSource, resetVariable, savedPaletteColor);
                else
                    DeleteLocalInt(paletteSource, resetVariable);
            }

            SaveDroidOverride(creature, selection, layer, variableName, savedPaletteColor);
            ApplyColor(
                creature,
                selection,
                layer,
                GetEffectiveColor(creature, selection, layer));
            ApplyCurrentColorsAndPublish(creature);
        }

        /// <summary>
        /// Removes a part-specific material override so the material can inherit an active
        /// item-wide custom color. This is distinct from selecting a preset, which deliberately
        /// stores a compatibility palette value beneath an active global tint.
        /// </summary>
        public static void ResetColorToInheritance(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer)
        {
            var variableName = TintMapVariable.GetName(selection.Material.Resref, layer);
            var paletteSource = selection.GetPaletteSource(layer);
            MarkPendingItemColorEdit(paletteSource, layer, selection.ArmorPart);
            var resetVariables = GetEquivalentItemTintVariables(
                paletteSource,
                selection,
                layer);
            if (!resetVariables.Contains(variableName, StringComparer.Ordinal))
                resetVariables.Add(variableName);
            foreach (var resetVariable in resetVariables)
            {
                DeleteLocalInt(paletteSource, resetVariable);
            }

            SaveDroidOverride(creature, selection, layer, variableName, 0);
            ApplyColor(
                creature,
                selection,
                layer,
                GetEffectiveColor(creature, selection, layer));
            ApplyCurrentColorsAndPublish(creature);
        }

        public static void SetGlobalItemCustomColor(
            uint creature,
            IReadOnlyList<TintMapMaterialSelection> selections,
            TintMapLayerType layer,
            TintMapColor color,
            uint item = OBJECT_INVALID)
        {
            if (selections == null || TintMapVariable.IsCreatureColorLayer(layer))
                return;

            var itemSelections = selections
                .Where(selection =>
                    selection.Material.Layers.Contains(layer) &&
                    GetIsObjectValid(selection.GetPaletteSource(layer)) &&
                    GetObjectType(selection.GetPaletteSource(layer)) == ObjectType.Item)
                .ToList();
            if (!GetIsObjectValid(item) && itemSelections.Count > 0)
                item = itemSelections[0].GetPaletteSource(layer);
            if (!GetIsObjectValid(item) || GetObjectType(item) != ObjectType.Item)
                return;

            itemSelections = itemSelections
                .Where(selection => selection.GetPaletteSource(layer) == item)
                .ToList();
            MarkPendingItemColorEdit(item, layer, AppearanceArmor.Invalid);
            var stateVariable = TintMapVariable.GetItemGlobalColorStateName(layer);
            var inheritanceStateVariable = TintMapVariable.GetItemGlobalInheritanceStateName(layer);
            var hasPreviousGlobalColor = TintMapColor.TryFromStoredValue(
                GetLocalInt(item, stateVariable),
                out var previousGlobalColor);
            if (!hasPreviousGlobalColor)
            {
                hasPreviousGlobalColor = TryInferLegacyGlobalItemCustomColor(
                    item,
                    itemSelections,
                    layer,
                    out previousGlobalColor);
            }

            // Items created before inheritance intent was persisted copied the old global RGB
            // into every inheriting TM_* entry. Normalize that representation once. From this
            // point forward, absence of a material value means inheritance and an explicit TM_*
            // remains independent even when its RGB happens to equal the global value.
            if (hasPreviousGlobalColor && GetLocalInt(item, inheritanceStateVariable) == 0)
            {
                foreach (var legacyVariable in GetItemTintOverrides(item)
                             .Where(entry =>
                                 TintMapVariable.TryGetLayer(entry.Key, out var variableLayer) &&
                                 variableLayer == layer &&
                                 TintMapColor.TryFromStoredValue(entry.Value, out var legacyColor) &&
                                 legacyColor == previousGlobalColor)
                             .Select(entry => entry.Key)
                             .ToList())
                {
                    DeleteLocalInt(item, legacyVariable);
                }
            }

            SetLocalInt(
                item,
                stateVariable,
                color.ToStoredValue());
            SetLocalInt(item, inheritanceStateVariable, 1);
            foreach (var selection in itemSelections)
            {
                var savedSelectionColor = GetSavedColor(selection, layer, includeGlobalColor: false);
                var hasExplicitPresetColor = HasExplicitItemPresetColor(
                    selection,
                    layer,
                    savedSelectionColor);
                if (!hasExplicitPresetColor && savedSelectionColor <= 0)
                {
                    ApplyColor(
                        creature,
                        selection,
                        layer,
                        new TintMapColorSelection(GetStandardColor(creature, selection, layer), color));
                }
            }

            // The global marker is meaningful state even when every active material has an
            // independent override and the loop does not update a material.
            Droid.UpdateEquippedItemSnapshot(creature, item);
            ApplyCurrentColorsAndPublish(creature);
        }

        public static void ResetGlobalItemCustomColor(
            uint creature,
            IReadOnlyList<TintMapMaterialSelection> selections,
            TintMapLayerType layer)
        {
            if (selections == null || TintMapVariable.IsCreatureColorLayer(layer))
                return;

            var itemSelections = selections
                .Where(selection =>
                    selection.Material.Layers.Contains(layer) &&
                    GetIsObjectValid(selection.GetPaletteSource(layer)) &&
                    GetObjectType(selection.GetPaletteSource(layer)) == ObjectType.Item)
                .ToList();
            if (itemSelections.Count == 0)
                return;

            var item = itemSelections[0].GetPaletteSource(layer);
            itemSelections = itemSelections
                .Where(selection => selection.GetPaletteSource(layer) == item)
                .ToList();
            ResetGlobalItemCustomColor(creature, item, itemSelections, layer);
            ApplyCurrentColorsAndPublish(creature);
        }

        private static void ResetGlobalItemCustomColor(
            uint creature,
            uint item,
            IReadOnlyList<TintMapMaterialSelection> itemSelections,
            TintMapLayerType layer)
        {
            MarkPendingItemColorEdit(item, layer, AppearanceArmor.Invalid);
            var stateVariable = TintMapVariable.GetItemGlobalColorStateName(layer);
            var inheritanceStateVariable = TintMapVariable.GetItemGlobalInheritanceStateName(layer);
            var usesExplicitInheritance = GetLocalInt(item, inheritanceStateVariable) != 0;
            var hasGlobalColor = TintMapColor.TryFromStoredValue(
                GetLocalInt(item, stateVariable),
                out var globalColor);

            // Compatibility for items authored before the explicit global-intent marker existed:
            // only a complete, uniform set can safely be interpreted as a global custom color.
            if (!hasGlobalColor)
                hasGlobalColor = TryInferLegacyGlobalItemCustomColor(
                    item,
                    itemSelections,
                    layer,
                    out globalColor);

            DeleteLocalInt(item, stateVariable);
            DeleteLocalInt(item, inheritanceStateVariable);
            // Persist removal of the marker even when there is no inferred global color, or
            // when no active material still matches it closely enough to be reset below.
            Droid.UpdateEquippedItemSnapshot(creature, item);
            if (!hasGlobalColor)
                return;

            if (usesExplicitInheritance)
            {
                foreach (var selection in itemSelections)
                {
                    ApplyColor(
                        creature,
                        selection,
                        layer,
                        GetEffectiveColor(creature, selection, layer));
                }

                return;
            }

            var resetSelections = itemSelections
                .Where(selection =>
                    TryGetCustomColor(selection, layer, out var color) &&
                    color == globalColor)
                .ToList();
            var resetVariables = GetItemTintOverrides(item)
                .Where(entry =>
                    TintMapVariable.TryParse(
                        entry.Key,
                        out _,
                        out var variableLayer) &&
                    variableLayer == layer &&
                    TintMapColor.TryFromStoredValue(entry.Value, out var color) &&
                    color == globalColor)
                .Select(entry => entry.Key)
                .ToList();
            foreach (var resetVariable in resetVariables)
            {
                DeleteLocalInt(item, resetVariable);
            }

            foreach (var selection in resetSelections)
            {
                ResetColor(creature, selection, layer);
            }

            Droid.UpdateEquippedItemSnapshot(creature, item);
        }

        private static bool TryInferLegacyGlobalItemCustomColor(
            uint item,
            IReadOnlyList<TintMapMaterialSelection> itemSelections,
            TintMapLayerType layer,
            out TintMapColor globalColor)
        {
            globalColor = default;
            if (itemSelections.Select(selection => (selection.ArmorPart, selection.WeaponPart))
                    .Distinct().Take(2).Count() < 2)
            {
                // Empty sets, one part, and multiple profiles of the same robe cannot
                // distinguish an independently authored part color from global intent.
                return false;
            }

            var customColors = itemSelections
                .Select(selection =>
                {
                    var savedColor = GetLocalInt(
                        selection.GetPaletteSource(layer),
                        TintMapVariable.GetName(selection.Material.Resref, layer));
                    return TintMapColor.TryFromStoredValue(savedColor, out var color)
                        ? (TintMapColor?)color
                        : null;
                })
                .ToList();
            var distinctColors = customColors
                .Where(color => color.HasValue)
                .Select(color => color!.Value)
                .Distinct()
                .ToList();
            if (!customColors.All(color => color.HasValue) || distinctColors.Count != 1)
                return false;

            globalColor = distinctColors[0];
            return true;
        }

        /// <summary>
        /// Clears persisted tint state when the selected armor part no longer exposes the chosen
        /// channel. There is no material selection for the normal reset path in that case, but the
        /// user's preset click still replaces the old custom color.
        /// </summary>
        public static void ResetInactiveItemCustomColor(
            uint creature,
            uint item,
            TintMapLayerType layer,
            AppearanceArmor armorPart)
        {
            if (!GetIsObjectValid(item) ||
                GetObjectType(item) != ObjectType.Item ||
                TintMapVariable.IsCreatureColorLayer(layer))
            {
                return;
            }

            if (armorPart == AppearanceArmor.Invalid)
            {
                ResetGlobalItemCustomColor(
                    creature,
                    item,
                    Array.Empty<TintMapMaterialSelection>(),
                    layer);
                ApplyCurrentColorsAndPublish(creature);
                return;
            }

            MarkPendingItemColorEdit(item, layer, armorPart);
            foreach (var variableName in GetItemTintOverrides(item).Keys)
            {
                if (!TintMapVariable.TryParse(
                        variableName,
                        out var materialResref,
                        out var variableLayer) ||
                    variableLayer != layer ||
                    !TintMapMaterialRegistry.IsEquipmentMaterialExclusiveToArmorPart(
                        materialResref,
                        layer,
                        armorPart))
                {
                    continue;
                }

                DeleteLocalInt(item, variableName);
            }

            if (TryGetArmorColorChannel(layer, out var colorChannel))
            {
                DeleteLocalInt(
                    item,
                    ArmorColorIndexCalculator.GetPerPartOverrideVariableName(
                        armorPart,
                        colorChannel));
            }

            Droid.UpdateEquippedItemSnapshot(creature, item);
            ApplyCurrentColorsAndPublish(creature);
        }

        public static bool TryGetCustomColor(
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            out TintMapColor color)
        {
            var savedColor = GetSavedColor(selection, layer);
            return TintMapColor.TryFromStoredValue(savedColor, out color);
        }

        private static bool HasExplicitItemPresetColor(
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            int savedColor)
        {
            // TM_* values in the legacy 1-176 format are explicit per-material presets. They are
            // also written by ResetColor when a part opts out of an active global RGB tint.
            if (savedColor > 0 && savedColor <= TintMapMaterialRegistry.PaletteColorCount)
                return true;

            if (selection.ArmorPart == AppearanceArmor.Invalid ||
                !TryGetArmorColorChannel(layer, out var colorChannel))
            {
                return false;
            }

            var item = selection.GetPaletteSource(layer);
            return GetIsObjectValid(item) &&
                   GetObjectType(item) == ObjectType.Item &&
                   GetLocalInt(
                       item,
                       ArmorColorIndexCalculator.GetPerPartOverrideVariableName(
                           selection.ArmorPart,
                           colorChannel)) > 0;
        }

        private static bool TryGetArmorColorChannel(
            TintMapLayerType layer,
            out AppearanceArmorColor colorChannel)
        {
            colorChannel = layer switch
            {
                TintMapLayerType.Metal1 => AppearanceArmorColor.Metal1,
                TintMapLayerType.Metal2 => AppearanceArmorColor.Metal2,
                TintMapLayerType.Cloth1 => AppearanceArmorColor.Cloth1,
                TintMapLayerType.Cloth2 => AppearanceArmorColor.Cloth2,
                TintMapLayerType.Leather1 => AppearanceArmorColor.Leather1,
                TintMapLayerType.Leather2 => AppearanceArmorColor.Leather2,
                _ => AppearanceArmorColor.NumColors
            };
            return colorChannel != AppearanceArmorColor.NumColors;
        }

        public static void CarryStoredCreatureCustomColors(uint creature)
        {
            if (!GetIsObjectValid(creature))
                return;

            var colors = new Dictionary<TintMapLayerType, TintMapColor>();
            foreach (var layer in Enum.GetValues<TintMapLayerType>())
            {
                if (!TintMapVariable.IsCreatureColorLayer(layer) ||
                    !TintMapColor.TryFromStoredValue(
                        GetLocalInt(creature, GetCreatureCustomColorStateVariable(layer)),
                        out var color))
                {
                    continue;
                }

                colors[layer] = color;
            }

            ApplyCreatureCustomColors(creature, colors);
        }

        public static void ResetCreatureCustomColor(uint creature, TintMapLayerType layer)
        {
            if (!GetIsObjectValid(creature) || !TintMapVariable.IsCreatureColorLayer(layer))
                return;

            var variableNames = GetCreatureCustomColorVariables(creature)
                .Where(variableName =>
                    TintMapVariable.TryGetLayer(variableName, out var variableLayer) &&
                    variableLayer == layer)
                .ToList();
            variableNames.Add(GetCreatureCustomColorStateVariable(layer));
            foreach (var variableName in variableNames)
            {
                DeleteLocalInt(creature, variableName);
            }

            RemoveDroidOverrides(creature, variableNames);
            SavePlayerOverrides(creature);
            ApplyCurrentColorsAndPublish(creature);
        }

        public static void SetCreatureCustomColor(
            uint creature,
            IReadOnlyList<TintMapMaterialSelection> selections,
            TintMapLayerType layer,
            TintMapColor color)
        {
            if (!GetIsObjectValid(creature) ||
                selections == null ||
                !TintMapVariable.IsCreatureColorLayer(layer))
            {
                return;
            }

            var savedColor = color.ToStoredValue();
            var stateVariable = GetCreatureCustomColorStateVariable(layer);
            SetLocalInt(creature, stateVariable, savedColor);
            var variableNames = GetCreatureCustomColorVariables(creature)
                .Where(variableName =>
                    TintMapVariable.TryGetLayer(variableName, out var variableLayer) &&
                    variableLayer == layer)
                .ToHashSet(StringComparer.Ordinal);

            // The NUI can remain open while an equipment or body-part replacement completes.
            // Persist every currently rendered semantic material so model swaps and droid
            // snapshots retain the edit. ApplyCurrentColors publishes the semantic layer through
            // the model-wide material target without rebuilding the creature appearance.
            var currentSelections = TintMapModelResolver.GetCurrentSelections(creature);
            foreach (var selection in selections.Concat(currentSelections))
            {
                if (selection.GetPaletteSource(layer) != creature ||
                    !selection.Material.Layers.Contains(layer))
                {
                    continue;
                }

                var variableName = TintMapVariable.GetName(selection.Material.Resref, layer);
                variableNames.Add(variableName);
            }

            foreach (var variableName in variableNames)
            {
                SetLocalInt(creature, variableName, savedColor);
            }

            SaveDroidOverrides(
                creature,
                variableNames.Concat(new[] { stateVariable }).ToList(),
                savedColor);
            SavePlayerOverrides(creature);

            // Creature colors are semantic across the whole modular model: every registered
            // material whose tint mask uses this layer must receive the same value. The enabled
            // material-name-null tweak publishes one authoritative model-wide row.
            RefreshAfterColorChange(creature);
        }

        public static void RefreshAfterColorChange(uint creature)
        {
            if (!GetIsObjectValid(creature))
                return;

            ApplyCurrentColorsAndPublish(creature);

            // Native palette changes and RGB-driven phenotype changes can replace client meshes
            // after the immediate update. Read current state again rather than replaying the edit's
            // captured color or materials, so a newer edit or part change always wins.
            DelayCommand(RefreshDelaySeconds, () =>
            {
                if (!GetIsObjectValid(creature))
                    return;

                ApplyCurrentColorsAndPublish(creature);
            });
        }

        private static void ApplyCreatureCustomColors(
            uint creature,
            IReadOnlyDictionary<TintMapLayerType, TintMapColor> colors)
        {
            if (colors.Count == 0)
                return;

            var selections = TintMapModelResolver.GetCurrentSelections(creature);
            foreach (var (layer, color) in colors)
            {
                SetCreatureCustomColor(creature, selections, layer, color);
            }
        }

        public static void RestoreDroidOverrides(
            uint droid,
            IReadOnlyDictionary<string, int> tintOverrides)
        {
            if (!GetIsObjectValid(droid) || tintOverrides == null)
                return;

            foreach (var (variableName, savedColor) in tintOverrides)
            {
                if (string.IsNullOrWhiteSpace(variableName) ||
                    savedColor <= 0 && !(savedColor == TintMapVariable.HeadColorInheritance &&
                                         TintMapVariable.IsHeadColorStateName(variableName)))
                    continue;

                SetLocalInt(droid, variableName, savedColor);
            }
        }

        public static void ReplaceItemTintOverrides(uint sourceItem, uint targetItem)
        {
            if (!GetIsObjectValid(sourceItem) || !GetIsObjectValid(targetItem))
                return;

            var sourceOverrides = GetItemTintOverrides(sourceItem);
            var targetOverrides = GetItemTintOverrides(targetItem);

            foreach (var variableName in targetOverrides.Keys)
            {
                DeleteLocalInt(targetItem, variableName);
            }

            foreach (var (variableName, savedColor) in sourceOverrides)
            {
                SetLocalInt(targetItem, variableName, savedColor);
            }
        }

        public static TintMapItemColorCarry CaptureItemCustomColors(
            uint item,
            IReadOnlyList<TintMapMaterialSelection> selections)
        {
            var sources = new Dictionary<
                TintMapLayerType,
                IReadOnlyList<TintMapItemColorSource>>();
            if (!GetIsObjectValid(item) || selections == null)
                return new TintMapItemColorCarry(sources);

            foreach (var layer in Enum.GetValues<TintMapLayerType>())
            {
                if (TintMapVariable.IsCreatureColorLayer(layer))
                    continue;

                var layerSelections = selections
                    .Where(selection =>
                        selection.GetPaletteSource(layer) == item &&
                        selection.Material.Layers.Contains(layer))
                    .GroupBy(
                        selection => TintMapVariable.GetName(selection.Material.Resref, layer),
                        StringComparer.Ordinal)
                    .Select(group => group.First())
                    .ToList();
                var layerSources = layerSelections
                    .Select(selection =>
                    {
                        var variableName = TintMapVariable.GetName(
                            selection.Material.Resref,
                            layer);
                        var savedColor = GetSavedColor(selection, layer, includeGlobalColor: false);
                        var storedValue = TintMapColor.TryFromStoredValue(savedColor, out _) ||
                                          savedColor > 0 &&
                                          savedColor <= TintMapMaterialRegistry.PaletteColorCount
                            ? savedColor
                            : (int?)null;
                        return new TintMapItemColorSource(
                            selection.Material.Resref,
                            variableName,
                            storedValue);
                    })
                    .ToList();
                if (!layerSources.Any(source => source.StoredValue.HasValue))
                    continue;

                // Retain every source slot, including preset slots. The slot positions let the
                // delayed replacement map a partial custom tint only to its corresponding new
                // material, while the custom variable names remain available for stale cleanup
                // even when the layer contains several different colors.
                sources[layer] = layerSources;
            }

            return new TintMapItemColorCarry(sources);
        }

        private static (Guid Lineage, IReadOnlyDictionary<ItemColorCarryRevisionScope, int> Revisions)
            RegisterPendingItemColorCarry(
                uint sourceItem,
                uint replacementItem,
                AppearanceArmor armorPart,
                IEnumerable<TintMapLayerType> layers)
        {
            lock (PendingItemColorCarryLock)
            {
                if (!ItemColorCarryLineages.TryGetValue(sourceItem, out var lineage) ||
                    !PendingItemColorCarries.TryGetValue(lineage, out var state))
                {
                    lineage = Guid.NewGuid();
                    state = new PendingItemColorCarryLineage();
                    PendingItemColorCarries[lineage] = state;
                }

                ItemColorCarryLineages[replacementItem] = lineage;
                state.Items.Add(replacementItem);
                state.PendingCount++;
                var revisions = layers
                    .Distinct()
                    .SelectMany(layer => new[]
                    {
                        new ItemColorCarryRevisionScope(layer, armorPart),
                        new ItemColorCarryRevisionScope(layer, AppearanceArmor.Invalid)
                    })
                    .Distinct()
                    .ToDictionary(
                        scope => scope,
                        scope => state.Revisions.GetValueOrDefault(scope));
                return (lineage, revisions);
            }
        }

        public static void LinkPendingItemColorCarryReplacement(uint sourceItem, uint replacementItem)
        {
            lock (PendingItemColorCarryLock)
            {
                if (!ItemColorCarryLineages.TryGetValue(sourceItem, out var lineage) ||
                    !PendingItemColorCarries.TryGetValue(lineage, out var state))
                {
                    return;
                }

                ItemColorCarryLineages[replacementItem] = lineage;
                state.Items.Add(replacementItem);
            }
        }

        private static bool BelongsToItemColorCarryLineage(uint item, Guid lineage)
        {
            lock (PendingItemColorCarryLock)
            {
                return ItemColorCarryLineages.TryGetValue(item, out var itemLineage) &&
                       itemLineage == lineage;
            }
        }

        private static bool PendingItemColorCarryLayerIsCurrent(
            Guid lineage,
            TintMapLayerType layer,
            AppearanceArmor armorPart,
            IReadOnlyDictionary<ItemColorCarryRevisionScope, int> capturedRevisions)
        {
            var scope = new ItemColorCarryRevisionScope(layer, armorPart);
            var globalScope = new ItemColorCarryRevisionScope(
                layer,
                AppearanceArmor.Invalid);
            lock (PendingItemColorCarryLock)
            {
                return PendingItemColorCarries.TryGetValue(lineage, out var state) &&
                       state.Revisions.GetValueOrDefault(scope) ==
                       capturedRevisions.GetValueOrDefault(scope) &&
                       state.Revisions.GetValueOrDefault(globalScope) ==
                       capturedRevisions.GetValueOrDefault(globalScope);
            }
        }

        private static void MarkPendingItemColorEdit(
            uint item,
            TintMapLayerType layer,
            AppearanceArmor armorPart)
        {
            lock (PendingItemColorCarryLock)
            {
                if (!ItemColorCarryLineages.TryGetValue(item, out var lineage) ||
                    !PendingItemColorCarries.TryGetValue(lineage, out var state))
                {
                    return;
                }

                var scope = new ItemColorCarryRevisionScope(layer, armorPart);
                state.Revisions[scope] = state.Revisions.GetValueOrDefault(scope) + 1;
            }
        }

        private static void CompletePendingItemColorCarry(Guid lineage)
        {
            lock (PendingItemColorCarryLock)
            {
                if (!PendingItemColorCarries.TryGetValue(lineage, out var state))
                    return;

                state.PendingCount--;
                if (state.PendingCount > 0)
                    return;

                foreach (var item in state.Items)
                {
                    if (ItemColorCarryLineages.TryGetValue(item, out var itemLineage) &&
                        itemLineage == lineage)
                    {
                        ItemColorCarryLineages.Remove(item);
                    }
                }

                PendingItemColorCarries.Remove(lineage);
            }
        }

        public static void QueueItemCustomColorCarry(
            uint creature,
            uint sourceItem,
            uint item,
            uint player,
            InventorySlot slot,
            AppearanceArmor armorPart,
            TintMapItemColorCarry carry,
            bool applyImmediately = false)
        {
            if (!GetIsObjectValid(creature) || !GetIsObjectValid(item))
                return;

            // A rapid second model selection can capture no colors because the first delayed carry
            // has not populated its intermediate material yet. It must still link the newest copy
            // into that pending lineage so the original carry can follow the destroyed intermediate.
            LinkPendingItemColorCarryReplacement(sourceItem, item);
            if (carry == null)
                return;

            var registration = RegisterPendingItemColorCarry(
                sourceItem,
                item,
                armorPart,
                carry.Sources.Keys);
            void ApplyCarry()
            {
                try
                {
                    if (!GetIsObjectValid(creature))
                        return;

                    var slottedItem = GetItemInSlot(slot, creature);
                    uint targetItem;
                    if (GetIsObjectValid(item) && slottedItem == item)
                    {
                        targetItem = item;
                    }
                    else if (!GetIsObjectValid(item) &&
                             GetIsObjectValid(slottedItem) &&
                             BelongsToItemColorCarryLineage(slottedItem, registration.Lineage))
                    {
                        // Rapid model clicks destroy the intermediate copy. Only follow its slot
                        // when the equipped item is a registered descendant of that replacement;
                        // an ordinary equipment change must never redirect colors to another item.
                        targetItem = slottedItem;
                    }
                    else
                    {
                        return;
                    }

                    var itemSelections = TintMapModelResolver.GetCurrentSelections(creature)
                        .Where(selection => selection.PaletteSource == targetItem)
                        .ToList();
                    var selections = itemSelections
                        .Where(selection => selection.ArmorPart == armorPart)
                        .ToList();
                    var removedStaleVariables = false;
                    foreach (var (layer, sourceEntries) in carry.Sources)
                    {
                        // A preset/custom edit made after the model click is newer intent. Skip only
                        // that layer so unrelated queued colors can still migrate and clean up.
                        if (!PendingItemColorCarryLayerIsCurrent(
                                registration.Lineage,
                                layer,
                                armorPart,
                                registration.Revisions))
                        {
                            continue;
                        }

                        var destinations = selections
                            .Where(selection =>
                                selection.GetPaletteSource(layer) == targetItem &&
                                selection.Material.Layers.Contains(layer))
                            .GroupBy(
                                selection => TintMapVariable.GetName(selection.Material.Resref, layer),
                                StringComparer.Ordinal)
                            .Select(group => group.First())
                            .ToList();

                        var destinationVariables = destinations
                            .Select(selection => TintMapVariable.GetName(selection.Material.Resref, layer))
                            .ToHashSet(StringComparer.Ordinal);
                        var activeVariables = itemSelections
                            .Where(selection =>
                                selection.GetPaletteSource(layer) == targetItem &&
                                selection.Material.Layers.Contains(layer))
                            .Select(selection => TintMapVariable.GetName(selection.Material.Resref, layer))
                            .ToHashSet(StringComparer.Ordinal);
                        var sourceVariables = sourceEntries
                            .Select(source => source.VariableName)
                            .ToHashSet(StringComparer.Ordinal);
                        var replacedSources = sourceEntries
                            .Where(source => !destinationVariables.Contains(source.VariableName))
                            .ToList();
                        var replacementDestinations = destinations
                            .Where(selection => !sourceVariables.Contains(TintMapVariable.GetName(
                                selection.Material.Resref,
                                layer)))
                            .ToList();
                        var unmatchedSources = replacedSources.ToList();
                        var unmatchedDestinations = replacementDestinations.ToList();
                        foreach (var destination in replacementDestinations)
                        {
                            var equivalentSources = unmatchedSources
                                .Where(source => AreEquipmentMaterialsEquivalent(
                                    source.MaterialResref,
                                    destination,
                                    layer))
                                .ToList();
                            if (equivalentSources.Count != 1)
                                continue;

                            var source = equivalentSources[0];
                            CarryStoredItemColor(creature, destination, layer, source);
                            unmatchedSources.Remove(source);
                            unmatchedDestinations.Remove(destination);
                        }

                        // Preserve positional carry only after material identity has consumed
                        // every unambiguous pair. A count-changing replacement can still safely
                        // carry one remaining explicit value to one remaining destination.
                        if (unmatchedSources.Count == unmatchedDestinations.Count)
                        {
                            for (var index = 0; index < unmatchedDestinations.Count; index++)
                            {
                                CarryStoredItemColor(
                                    creature,
                                    unmatchedDestinations[index],
                                    layer,
                                    unmatchedSources[index]);
                            }
                        }
                        else
                        {
                            var storedSources = unmatchedSources
                                .Where(source => source.StoredValue.HasValue)
                                .ToList();
                            if (storedSources.Count == 1 && unmatchedDestinations.Count == 1)
                            {
                                CarryStoredItemColor(
                                    creature,
                                    unmatchedDestinations[0],
                                    layer,
                                    storedSources[0]);
                            }
                        }

                        foreach (var variableName in sourceEntries
                                     .Where(source => source.StoredValue.HasValue)
                                     .Select(source => source.VariableName))
                        {
                            if (destinationVariables.Contains(variableName) ||
                                activeVariables.Contains(variableName))
                            {
                                continue;
                            }

                            DeleteLocalInt(targetItem, variableName);
                            removedStaleVariables = true;
                        }
                    }

                    if (removedStaleVariables && Droid.IsDroid(creature))
                        Droid.UpdateEquippedItemSnapshot(creature, targetItem);

                    ApplyCurrentColors(creature);
                    if (GetIsObjectValid(player))
                        Gui.PublishRefreshEvent(player, new AppearanceChangedRefreshEvent());
                }
                finally
                {
                    CompletePendingItemColorCarry(registration.Lineage);
                }
            }

            if (applyImmediately)
                ApplyCarry();
            else
                DelayCommand(RefreshDelaySeconds, ApplyCarry);
        }

        private static void CarryStoredItemColor(
            uint creature,
            TintMapMaterialSelection destination,
            TintMapLayerType layer,
            TintMapItemColorSource source)
        {
            if (!source.StoredValue.HasValue)
                return;

            SetStoredColor(
                creature,
                destination,
                layer,
                source.StoredValue.Value,
                invalidatePendingCarry: false);
        }

        public static void QueueRefresh(uint creature, bool resetShaderOverrides = true)
        {
            if (!GetIsObjectValid(creature))
                return;

            DelayCommand(RefreshDelaySeconds, () =>
            {
                if (!GetIsObjectValid(creature))
                    return;

                // Ordinary equips can transfer a robe to a body without its model.
                // Recover before resolving dyes, then replicate the cosmetic field
                // change without invoking another equipment lifecycle.
                var armor = GetItemInSlot(InventorySlot.Chest, creature);
                var recoveredRobe = GetIsObjectValid(armor) &&
                    RobeAppearance.RemoveUnavailableRobe(creature, armor);
                var recoveredNeck = GetIsObjectValid(armor) &&
                    NeckAppearance.RemoveUnavailableNeck(creature, armor);
                var recoveredParts = GetIsObjectValid(armor) &&
                    ArmorPartAppearance.RemoveUnavailableParts(creature, armor);
                CarryStoredEquipmentCustomColors(creature);
                CarryStoredCreatureCustomColors(creature);
                if (recoveredRobe || recoveredNeck || recoveredParts)
                    EquippedItemAppearance.Refresh(creature, armor, resetShaderOverrides);
                else
                    ApplyCurrentColors(creature, resetShaderOverrides);
            });
        }

        public static void QueueItemRefresh(uint item)
        {
            if (!GetIsObjectValid(item))
                return;

            DelayCommand(RefreshDelaySeconds, () => ApplyCurrentItemColors(item));
        }

        public static void QueueRefreshAndEditor(uint creature, uint player)
        {
            QueueRefresh(creature);
            if (!GetIsObjectValid(player))
                return;

            DelayCommand(
                RefreshDelaySeconds,
                () => Gui.PublishRefreshEvent(player, new AppearanceChangedRefreshEvent()));
        }

        private static void QueueWorldItemsInArea(uint area)
        {
            if (!GetIsObjectValid(area))
                return;

            for (var item = GetFirstObjectInArea(area, ObjectType.Item);
                 GetIsObjectValid(item);
                 item = GetNextObjectInArea(area, ObjectType.Item))
            {
                QueueItemRefresh(item);
            }
        }

        private static void QueueOtherCreaturesInArea(uint area, uint enteringCreature)
        {
            if (!GetIsObjectValid(area))
                return;

            // Placed creatures can finish their spawn scripts before the managed server has
            // registered the tint-map hooks. Refresh every creature when a player first makes the
            // area visible so those static NPCs do not retain the generated MTR's row-zero defaults.
            for (var creature = GetFirstObjectInArea(area, ObjectType.Creature);
                 GetIsObjectValid(creature);
                 creature = GetNextObjectInArea(area, ObjectType.Creature))
            {
                if (creature != enteringCreature)
                    QueueRefresh(creature, resetShaderOverrides: !GetIsPC(creature));
            }
        }

        public static TintMapColorSelection GetEffectiveColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer)
        {
            var savedColor = GetSavedColor(selection, layer);

            if (savedColor == 0 && TintMapVariable.IsCreatureColorLayer(layer))
                return GetEffectiveCreatureColor(creature, layer);

            if (savedColor == 0 && HeadTintDefaults.TryGetColor(selection, layer, out var authoredColor))
                return authoredColor;

            var storedRgb = savedColor;
            if (savedColor == 0 && HeadTintChannels.IsHead(selection))
            {
                var armor = GetItemInSlot(InventorySlot.Chest, creature);
                if (GetIsObjectValid(armor))
                    storedRgb = GetLocalInt(armor, TintMapVariable.GetItemGlobalColorStateName(layer));
            }

            if (TintMapColor.TryFromStoredValue(storedRgb, out var customColor))
            {
                return new TintMapColorSelection(
                    TintMapPaletteColors.GetClosestColorId(layer, customColor),
                    customColor);
            }

            // Values 1-176 are the palette-index format used by the original tint-map branch.
            var paletteColor = savedColor > 0 && savedColor <= TintMapMaterialRegistry.PaletteColorCount
                ? savedColor - 1
                : GetStandardColor(creature, selection, layer);
            return new TintMapColorSelection(paletteColor, null);
        }

        private static TintMapColorSelection GetEffectiveCreatureColor(
            uint creature,
            TintMapLayerType layer)
        {
            if (TintMapColor.TryFromStoredValue(
                    GetLocalInt(creature, GetCreatureCustomColorStateVariable(layer)),
                    out var globalColor))
            {
                return new TintMapColorSelection(
                    TintMapPaletteColors.GetClosestColorId(layer, globalColor),
                    globalColor);
            }

            return new TintMapColorSelection(GetCreatureStandardColor(creature, layer), null);
        }

        public static TintMapColor GetEffectiveDisplayColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer)
        {
            var effectiveColor = GetEffectiveColor(creature, selection, layer);
            return effectiveColor.CustomColor ??
                   TintMapPaletteColors.GetColor(layer, effectiveColor.PaletteColorId);
        }

        private static int GetSavedColor(
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            bool includeGlobalColor = true)
        {
            var paletteSource = selection.GetPaletteSource(layer);
            if (includeGlobalColor && HeadTintChannels.IsHead(selection) &&
                !TintMapVariable.IsCreatureColorLayer(layer))
            {
                var headColor = GetLocalInt(paletteSource, TintMapVariable.GetHeadColorStateName(layer));
                if (headColor > 0)
                    return headColor;
                // The character export may predate the player's saved inheritance reset.
                if (headColor == TintMapVariable.HeadColorInheritance)
                    return 0;
            }

            var savedColor = GetLocalInt(
                paletteSource,
                TintMapVariable.GetName(selection.Material.Resref, layer));
            if (savedColor > 0)
                return savedColor;

            // A worn cloak renders the texture selected by cloakmodel.2da, while its dropped
            // ground model retains the appearance-number material. Read the worn material's
            // same semantic layer so dropping the item does not discard its visible tint.
            if (!string.IsNullOrWhiteSpace(selection.OverrideModelResref))
            {
                foreach (var material in TintMapMaterialRegistry.GetMaterials(selection.OverrideModelResref))
                {
                    if (!material.Layers.Contains(layer))
                        continue;

                    savedColor = GetLocalInt(
                        paletteSource,
                        TintMapVariable.GetName(material.Resref, layer));
                    if (savedColor > 0)
                        return savedColor;
                }

                // A race or gender-specific worn cloak can use a generated material resref that is
                // unrelated to the generic cloakmodel material. Match its semantic material slot and
                // accept the fallback only when it identifies one unambiguous stored color.
                var overrideMaterials = TintMapMaterialRegistry
                    .GetMaterials(selection.OverrideModelResref)
                    .Where(material => material.Layers.Contains(layer))
                    .ToList();
                var equivalentColors = GetItemTintOverrides(paletteSource)
                    .Where(entry =>
                        TintMapVariable.TryParse(
                            entry.Key,
                            out var materialResref,
                            out var variableLayer) &&
                        variableLayer == layer &&
                        overrideMaterials.Any(material =>
                            TintMapMaterialRegistry.AreEquipmentMaterialSlotsEquivalent(
                                materialResref,
                                selection.OverrideModelResref,
                                material.Resref,
                                layer)))
                    .Select(entry => entry.Value)
                    .Where(value => value > 0)
                    .Distinct()
                    .ToList();
                if (equivalentColors.Count == 1)
                    return equivalentColors[0];
            }

            if (includeGlobalColor &&
                !TintMapVariable.IsCreatureColorLayer(layer) &&
                GetObjectType(paletteSource) == ObjectType.Item &&
                !HasExplicitItemPresetColor(selection, layer, 0))
            {
                var globalColor = GetLocalInt(
                    paletteSource,
                    TintMapVariable.GetItemGlobalColorStateName(layer));
                if (TintMapColor.TryFromStoredValue(globalColor, out _))
                    return globalColor;
            }

            return 0;
        }

        private static int GetStandardColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer)
        {
            var paletteSource = selection.PaletteSource;
            var usesItemColor = selection.UsesItemColor(layer);
            // Keep head overrides on the creature, but preserve NWN's outfit-dye
            // fallback until the player explicitly chooses a head color.
            if (HeadTintChannels.IsHead(selection) && !TintMapVariable.IsCreatureColorLayer(layer))
            {
                if (HeadTintDefaults.TryGetColor(selection, layer, out var authoredColor))
                    return authoredColor.PaletteColorId;

                var armor = GetItemInSlot(InventorySlot.Chest, creature);
                if (GetIsObjectValid(armor))
                {
                    paletteSource = armor;
                    usesItemColor = true;
                }
            }

            if (usesItemColor)
            {
                if (selection.WeaponPart != AppearanceWeapon.Invalid)
                {
                    return Math.Clamp(
                        GetItemAppearance(
                            paletteSource,
                            ItemAppearanceType.WeaponColor,
                            (int)selection.WeaponPart),
                        0,
                        TintMapMaterialRegistry.PaletteColorCount - 1);
                }

                var itemColor = layer switch
                {
                    TintMapLayerType.Metal1 => AppearanceArmorColor.Metal1,
                    TintMapLayerType.Metal2 => AppearanceArmorColor.Metal2,
                    TintMapLayerType.Cloth1 => AppearanceArmorColor.Cloth1,
                    TintMapLayerType.Cloth2 => AppearanceArmorColor.Cloth2,
                    TintMapLayerType.Leather1 => AppearanceArmorColor.Leather1,
                    TintMapLayerType.Leather2 => AppearanceArmorColor.Leather2,
                    _ => AppearanceArmorColor.NumColors
                };

                if (itemColor != AppearanceArmorColor.NumColors)
                {
                    var colorIndex = (int)itemColor;
                    if (selection.ArmorPart != AppearanceArmor.Invalid)
                    {
                        var perPartIndex = ArmorColorIndexCalculator.CalculatePerPart(
                            selection.ArmorPart,
                            itemColor);
                        var perPartColor = GetItemAppearance(
                            paletteSource,
                            ItemAppearanceType.ArmorColor,
                            perPartIndex);
                        if (selection.ArmorPart == AppearanceArmor.Robe)
                            perPartColor = GetNativePaletteBaseline(paletteSource, perPartIndex, perPartColor);
                        var hasExplicitOverride = GetLocalInt(
                            paletteSource,
                            ArmorColorIndexCalculator.GetPerPartOverrideVariableName(
                                selection.ArmorPart,
                                itemColor)) > 0;

                        if (ArmorColorIndexCalculator.ShouldUsePerPartColor(
                                perPartColor,
                                hasExplicitOverride))
                        {
                            return Math.Clamp(perPartColor, 0, TintMapMaterialRegistry.PaletteColorCount - 1);
                        }
                    }

                    return Math.Clamp(
                        GetItemAppearance(paletteSource, ItemAppearanceType.ArmorColor, colorIndex),
                        0,
                        TintMapMaterialRegistry.PaletteColorCount - 1);
                }
            }

            return GetCreatureStandardColor(creature, layer);
        }

        private static int GetCreatureStandardColor(uint creature, TintMapLayerType layer)
        {
            var creatureColor = GetCreatureColorChannel(layer);

            return (int)creatureColor >= 0 && GetObjectType(creature) == ObjectType.Creature
                ? Math.Clamp(GetNativePaletteBaseline(creature, (int)layer, GetColor(creature, creatureColor)),
                    0, TintMapMaterialRegistry.PaletteColorCount - 1)
                : 0;
        }

        private static ColorChannel GetCreatureColorChannel(TintMapLayerType layer)
        {
            return layer switch
            {
                TintMapLayerType.Skin => ColorChannel.Skin,
                TintMapLayerType.Hair => ColorChannel.Hair,
                TintMapLayerType.Tattoo1 => ColorChannel.Tattoo1,
                TintMapLayerType.Tattoo2 => ColorChannel.Tattoo2,
                _ => (ColorChannel)(-1)
            };
        }

        public static int GetStandardColorId(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer)
        {
            return GetStandardColor(creature, selection, layer);
        }

        private static void ApplyColor(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            TintMapColorSelection color)
        {
            WriteMaterialColor(creature, selection.Material.Resref, layer, color);
        }

        private static void ApplyCreatureColor(
            uint creature,
            IReadOnlyList<TintMapMaterialSelection> selections,
            TintMapLayerType layer,
            TintMapColorSelection color)
        {
            var materialResrefs = selections
                .Where(selection =>
                    selection.GetPaletteSource(layer) == creature &&
                    selection.Material.Layers.Contains(layer))
                .Select(selection => selection.Material.Resref)
                .Where(materialResref => !string.IsNullOrWhiteSpace(materialResref))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (materialResrefs.Count == 0)
            {
                return;
            }

            // The material-name-null tweak expands this one semantic row across every composed
            // child mesh. This is the same model-wide update used by the known-good PLT tinter.
            WriteMaterialColor(creature, string.Empty, layer, color);

            // Keep explicit records for the resolved attachments as well. Equipment changes
            // can replace a child mesh after the blanket update has been applied. Its material
            // must have the same semantic color when the client installs that replacement.
            // Write these after the wildcard: the native tweak removes matching named rows
            // when it receives a wildcard. Authored exceptions are applied by the caller last.
            foreach (var materialResref in materialResrefs)
            {
                WriteMaterialColor(creature, materialResref, layer, color);
            }
        }

        private static void ApplyCurrentColorsAndPublish(uint creature)
        {
            // Individual picker edits update only the tint rows. A full NWNX reset also
            // clears unrelated shader overrides on the creature and worn attachments.
            ApplyCurrentColors(creature, resetShaderOverrides: false);
            NWNXLib.g_pAppManager.m_pServerExoApp.SetForceUpdate();
        }

        private static void WriteMaterialColor(
            uint creature,
            string materialResref,
            TintMapLayerType layer,
            TintMapColorSelection color,
            int refreshSequence = 0)
        {
            // Complete refreshes clear legacy parameters once, then only write rows. The native
            // material-name-null tweak replaces existing matching rows without needing a reset.
            // A scoped reset leaves a type-zero record which restores every material parameter
            // on the client, discarding other colors written earlier in that update.
            var layerDefinition = TintMapMaterialRegistry.GetLayer(layer);
            var shaderColor = color.CustomColor.HasValue
                ? TintMapShaderColor.Encode(color.CustomColor.Value)
                : TintMapMaterialRegistry.GetPaletteCoordinate(layer, color.PaletteColorId);

            // Preserve the proven scalar MTR transport. RGB occupies a separate lossless
            // range; palette rows and the native robe fallback retain their existing values.
            // The scalar MTR ignores Y; changing it replays the same color on a newly loaded LOD.
            SetMaterialShaderUniformVec4(
                creature,
                materialResref,
                layerDefinition.UniformName,
                shaderColor,
                refreshSequence);
        }

        private static Dictionary<string, int> GetItemTintOverrides(uint item)
        {
            var tintOverrides = new Dictionary<string, int>(StringComparer.Ordinal);
            var variableCount = ObjectPlugin.GetLocalVariableCount(item);
            for (var index = 0; index < variableCount; index++)
            {
                var variable = ObjectPlugin.GetLocalVariable(item, index);
                if (variable.Type != LocalVariableType.Int ||
                    (!variable.Key.StartsWith(TintMapVariable.Prefix, StringComparison.Ordinal) &&
                     !TintMapVariable.IsItemGlobalColorStateName(variable.Key) &&
                     !TintMapVariable.IsItemGlobalInheritanceStateName(variable.Key) &&
                     !TintMapNativePaletteProjection.IsStateName(variable.Key) &&
                     !ArmorColorIndexCalculator.IsPerPartOverrideVariableName(variable.Key)))
                {
                    continue;
                }

                tintOverrides[variable.Key] = GetLocalInt(item, variable.Key);
            }

            return tintOverrides;
        }

        private static List<string> GetEquivalentItemTintVariables(
            uint item,
            TintMapMaterialSelection selection,
            TintMapLayerType layer)
        {
            if (!GetIsObjectValid(item) ||
                GetObjectType(item) != ObjectType.Item ||
                TintMapVariable.IsCreatureColorLayer(layer))
            {
                return new List<string>();
            }

            var variables = GetItemTintOverrides(item).Keys
                .Where(variableName =>
                    TintMapVariable.TryParse(
                        variableName,
                        out var materialResref,
                        out var variableLayer) &&
                    variableLayer == layer &&
                    AreEquipmentMaterialsEquivalent(materialResref, selection, layer))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (selection.ArmorPart == AppearanceArmor.Robe)
            {
                // The robe's retained render profiles share one native palette slot. Install an
                // edit on every current profile even if that alias had no previous custom local.
                variables.AddRange(TintMapMaterialRegistry.GetMaterials(selection.ModelResref)
                    .Where(material => material.Layers.Contains(layer))
                    .Select(material => TintMapVariable.GetName(material.Resref, layer)));
            }
            return variables.Distinct(StringComparer.Ordinal).ToList();
        }

        private static bool AreEquipmentMaterialsEquivalent(
            string sourceMaterialResref,
            TintMapMaterialSelection destination,
            TintMapLayerType layer)
        {
            return TintMapMaterialRegistry.AreEquipmentMaterialSlotsEquivalent(
                sourceMaterialResref,
                destination.ModelResref,
                destination.Material.Resref,
                layer);
        }

        private static void CarryStoredEquipmentCustomColors(uint creature)
        {
            var selections = TintMapModelResolver.GetCurrentSelections(creature);
            foreach (var itemSelections in selections
                         .Where(selection =>
                             selection.PaletteSource != creature &&
                             GetIsObjectValid(selection.PaletteSource))
                         .GroupBy(selection => selection.PaletteSource))
            {
                var item = itemSelections.Key;
                var storedColors = new List<(
                    string MaterialResref,
                    TintMapLayerType Layer,
                    int StoredValue)>();
                foreach (var (variableName, savedColor) in GetItemTintOverrides(item))
                {
                    if (!TintMapVariable.TryParse(
                            variableName,
                            out var materialResref,
                            out var layer) ||
                        TintMapVariable.IsCreatureColorLayer(layer) ||
                        !TintMapColor.TryFromStoredValue(savedColor, out _) &&
                        (savedColor <= 0 ||
                         savedColor > TintMapMaterialRegistry.PaletteColorCount))
                    {
                        continue;
                    }

                    storedColors.Add((materialResref, layer, savedColor));
                }

                foreach (var selection in itemSelections)
                {
                    foreach (var layer in selection.Material.Layers.Where(layer =>
                                 !TintMapVariable.IsCreatureColorLayer(layer) &&
                                 selection.GetPaletteSource(layer) == item))
                    {
                        var destinationVariable = TintMapVariable.GetName(
                            selection.Material.Resref,
                            layer);
                        var destinationColor = GetLocalInt(item, destinationVariable);
                        if (TintMapColor.TryFromStoredValue(destinationColor, out _) ||
                            destinationColor > 0 &&
                            destinationColor <= TintMapMaterialRegistry.PaletteColorCount)
                        {
                            continue;
                        }

                        if (HasExplicitItemPresetColor(selection, layer, destinationColor))
                        {
                            // A per-part palette marker is an explicit opt-out from the item-wide
                            // RGB tint, including while the part's former material is inactive.
                            continue;
                        }

                        var matchingColors = storedColors
                            .Where(stored =>
                                stored.Layer == layer &&
                                AreEquipmentMaterialsEquivalent(
                                    stored.MaterialResref,
                                    selection,
                                    layer))
                            .Select(stored => stored.StoredValue)
                            .Distinct()
                            .ToList();
                        if (matchingColors.Count == 1)
                        {
                            SetStoredColor(
                                creature,
                                selection,
                                layer,
                                matchingColors[0],
                                invalidatePendingCarry: false);
                            continue;
                        }

                        if (TintMapColor.TryFromStoredValue(
                                GetLocalInt(
                                    item,
                                    TintMapVariable.GetItemGlobalColorStateName(layer)),
                                out _))
                        {
                            // The missing TM_* value is the durable inheritance signal. The
                            // following ApplyCurrentColors pass resolves it through TMG_*.
                            continue;
                        }
                    }
                }
            }
        }

        private static IReadOnlyList<string> GetCreatureCustomColorVariables(uint creature)
        {
            var variableNames = new List<string>();
            var variableCount = ObjectPlugin.GetLocalVariableCount(creature);
            for (var index = 0; index < variableCount; index++)
            {
                var variable = ObjectPlugin.GetLocalVariable(creature, index);
                if (variable.Type != LocalVariableType.Int ||
                    !TintMapVariable.TryGetLayer(variable.Key, out var layer) ||
                    !TintMapVariable.IsCreatureColorLayer(layer))
                {
                    continue;
                }

                variableNames.Add(variable.Key);
            }

            return variableNames;
        }

        private static string GetCreatureCustomColorStateVariable(TintMapLayerType layer)
        {
            return TintMapVariable.GetCreatureColorStateName(layer);
        }

        private static IEnumerable<string> GetCreatureTintSnapshotVariables(uint creature)
        {
            return GetCreatureCustomColorVariables(creature).Concat(
                Enum.GetValues<TintMapLayerType>()
                    .Where(TintMapVariable.IsCreatureColorLayer)
                    .Select(GetCreatureCustomColorStateVariable)).Concat(
                Enum.GetValues<TintMapLayerType>()
                    .Where(layer => !TintMapVariable.IsCreatureColorLayer(layer))
                    .Select(TintMapVariable.GetHeadColorStateName));
        }

        private static void SavePlayerOverrides(uint creature)
        {
            if (!GetIsPC(creature) || GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var player = DB.Get<Entity.Player>(GetObjectUUID(creature));
            if (player == null)
                return;

            var colors = GetCreatureTintSnapshotVariables(creature)
                .Select(name => new KeyValuePair<string, int>(name, GetLocalInt(creature, name)))
                .Where(entry => entry.Value > 0 ||
                    entry.Value == TintMapVariable.HeadColorInheritance && TintMapVariable.IsHeadColorStateName(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
            if (UpdatePlayerTintOverrides(player, colors))
                DB.Set(player);
        }

        private static bool UpdatePlayerTintOverrides(
            Entity.Player player, IReadOnlyDictionary<string, int> colors)
        {
            if (player.CreatureTintOverrides != null &&
                player.CreatureTintOverrides.Count == colors.Count &&
                colors.All(entry => player.CreatureTintOverrides.TryGetValue(entry.Key, out var saved) &&
                                    saved == entry.Value))
                return false;

            player.CreatureTintOverrides = new Dictionary<string, int>(colors, StringComparer.Ordinal);
            return true;
        }

        private static void RestorePlayerOverrides(uint creature)
        {
            if (!GetIsPC(creature) || GetIsDM(creature) || GetIsDMPossessed(creature))
                return;

            var player = DB.Get<Entity.Player>(GetObjectUUID(creature));
            if (player?.CreatureTintOverrides == null)
                return;

            // A saved clear must win over stale locals from an older character export.
            foreach (var name in GetCreatureTintSnapshotVariables(creature).ToList())
                DeleteLocalInt(creature, name);
            foreach (var (name, value) in player.CreatureTintOverrides)
            {
                var isHeadState = TintMapVariable.IsHeadColorStateName(name);
                if (value <= 0 && (!isHeadState || value != TintMapVariable.HeadColorInheritance))
                    continue;

                if (isHeadState || TintMapVariable.IsCreatureColorStateName(name) ||
                    TintMapVariable.TryGetLayer(name, out var layer) && TintMapVariable.IsCreatureColorLayer(layer))
                    SetLocalInt(creature, name, value);
            }
        }

        private static void RemoveDroidOverrides(uint creature, IReadOnlyList<string> variableNames)
        {
            if (variableNames.Count == 0 || !Droid.IsDroid(creature))
                return;

            var controller = Droid.GetControllerItem(creature);
            if (!GetIsObjectValid(controller))
                return;

            var constructedDroid = Droid.LoadConstructedDroid(controller);
            var changed = false;
            foreach (var variableName in variableNames)
            {
                changed |= constructedDroid.TintOverrides.Remove(variableName);
            }

            if (changed)
                Droid.SaveConstructedDroid(controller, constructedDroid);
        }

        private static void SaveDroidOverrides(
            uint creature,
            IReadOnlyList<string> variableNames,
            int savedColor)
        {
            if (variableNames.Count == 0 || !Droid.IsDroid(creature))
                return;

            var controller = Droid.GetControllerItem(creature);
            if (!GetIsObjectValid(controller))
                return;

            var constructedDroid = Droid.LoadConstructedDroid(controller);
            foreach (var variableName in variableNames)
            {
                constructedDroid.TintOverrides[variableName] = savedColor;
            }

            Droid.SaveConstructedDroid(controller, constructedDroid);
        }

        private static void SaveDroidOverride(
            uint creature,
            TintMapMaterialSelection selection,
            TintMapLayerType layer,
            string variableName,
            int savedColor)
        {
            if (!Droid.IsDroid(creature))
                return;

            var paletteSource = selection.GetPaletteSource(layer);
            if (paletteSource != creature)
            {
                Droid.UpdateEquippedItemSnapshot(creature, paletteSource);
                return;
            }

            var controller = Droid.GetControllerItem(creature);
            if (!GetIsObjectValid(controller))
                return;

            var constructedDroid = Droid.LoadConstructedDroid(controller);
            if (savedColor > 0)
                constructedDroid.TintOverrides[variableName] = savedColor;
            else
                constructedDroid.TintOverrides.Remove(variableName);

            Droid.SaveConstructedDroid(controller, constructedDroid);
        }
    }
}
