using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using AppearanceType = SWLOR.NWN.API.NWScript.Enum.AppearanceType;
using ObjectVisualTransform = SWLOR.NWN.API.NWScript.Enum.ObjectVisualTransform;
using CreaturePart = SWLOR.NWN.API.NWScript.Enum.Creature.CreaturePart;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using ItemAppearanceType = SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType;
using ItemPlugin = SWLOR.NWN.API.NWNX.ItemPlugin;
using ObjectPlugin = SWLOR.NWN.API.NWNX.ObjectPlugin;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class TintMapEngineTests
    {
        private readonly record struct NativeTintRow(string Material, string Parameter, int Type, float Value);

        [EngineTest("NPC outfit changes refresh all resolved dye channels without possession", Category = "NpcEquipmentAppearance", TimeoutSeconds = 60f)]
        public static async Task NpcOutfitChangesRefreshDyes(EngineTestContext ctx)
        {
            var npc = ctx.SpawnCreature("civilian");
            await ctx.WaitUntilAsync(() => GetIsObjectValid(GetItemInSlot(InventorySlot.Chest, npc)),
                10f, "the civilian's initial outfit");
            await ctx.DelaySecondsAsync(1f);
            ctx.Assert(!GetIsPC(npc) && !GetIsDMPossessed(npc), "The fixture is an ordinary unpossessed NPC.");
            var original = GetItemInSlot(InventorySlot.Chest, npc);

            for (var pass = 0; pass < 2; pass++)
            {
                var outfit = OBJECT_INVALID;
                var colors = Enumerable.Range(0, 6).Select(channel => 30 + pass * 50 + channel).ToArray();
                await RunAssignedAsync(ctx, npc, () =>
                {
                    outfit = CopyItem(original, npc, false);
                    ctx.Assert(GetIsObjectValid(outfit), "The replacement outfit exists.");
                    SetItemCursedFlag(outfit, false);
                    SetPlotFlag(outfit, false);
                    ItemAppearanceRefreshService.Set(outfit, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Robe, 0);
                    ItemAppearanceRefreshService.Set(outfit, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.LeftForearm, 6);
                    for (var index = 0; index < 6 * (1 + (int)AppearanceArmor.Num); index++)
                        ItemAppearanceRefreshService.Set(outfit, ItemAppearanceType.ArmorColor, index,
                            index < 6 ? colors[index] : 255);
                });
                await ctx.WaitFrameAsync();
                var oldOutfit = GetItemInSlot(InventorySlot.Chest, npc);
                await RunAssignedAsync(ctx, npc, () =>
                {
                    SetItemCursedFlag(oldOutfit, false);
                    SetPlotFlag(oldOutfit, false);
                    ClearAllActions();
                    ActionUnequipItem(oldOutfit);
                });
                await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.Chest, npc) != oldOutfit,
                    10f, "the old outfit to leave the chest slot");
                await RunAssignedAsync(ctx, npc, () => ActionEquipItem(outfit, InventorySlot.Chest));
                await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.Chest, npc) == outfit,
                    10f, "the new outfit to equip");
                await ctx.DelaySecondsAsync(0.75f);

                var rows = ReadNativeRows(ctx, npc);
                AssertNoResetRecords(ctx, rows);
                var checkedLayers = new HashSet<TintMapLayerType>();
                foreach (var selection in TintMapModelResolver.GetCurrentSelections(npc)
                             .Where(selection => selection.PaletteSource == outfit))
                {
                    foreach (var layer in selection.Material.Layers.Where(layer => !TintMapVariable.IsCreatureColorLayer(layer)))
                    {
                        var channel = (int)Enum.Parse<AppearanceArmorColor>(layer.ToString());
                        var definition = TintMapMaterialRegistryService.GetLayer(layer);
                        AssertNativeRow(ctx, rows, selection.Material.Resref.ToLowerInvariant(),
                            definition.UniformName.ToLowerInvariant(),
                            (definition.PaletteBaseRow + colors[channel] + 0.5f) / 2048f);
                        checkedLayers.Add(layer);
                    }
                }
                ctx.Assert(checkedLayers.Count >= 3, "The replacement covers multiple clothing dye channels.");
                for (var channel = 0; channel < colors.Length; channel++)
                    ctx.AssertEqual(colors[channel], GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, channel),
                        $"Pass {pass}: native dye channel {channel} stays authored");
                ctx.AssertEqual(npc, GetItemPossessor(oldOutfit), "The old outfit stays in the NPC inventory.");
                ctx.AssertEqual(npc, GetItemPossessor(outfit), "The new outfit stays owned by the NPC.");
            }
            ctx.SetResultDetail("Two real outfit replacements on an unpossessed NPC refreshed every resolved clothing palette row and retained all six native dye channels and item ownership. No manual tint refresh after equipping.");
        }

        [EngineTest("NPC helmet removal restores the head and releases the hidden flag without possession", Category = "NpcEquipmentAppearance", TimeoutSeconds = 60f)]
        public static async Task NpcHelmetRemovalRestoresHead(EngineTestContext ctx)
        {
            var npc = ctx.SpawnCreature("civilian");
            await ctx.DelaySecondsAsync(1f);
            ctx.Assert(!GetIsPC(npc) && !GetIsDMPossessed(npc), "The fixture is an ordinary unpossessed NPC.");
            var helmet = await ctx.EquipItemAsync(npc, "advent_helmet", InventorySlot.Head);
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(npc);
            var originalHead = native.m_pStats.m_nHeadVariation;
            await RunAssignedAsync(ctx, npc, () =>
            {
                SetItemCursedFlag(helmet, false);
                SetPlotFlag(helmet, false);
                ItemAppearanceRefreshService.Set(helmet, ItemAppearanceType.SimpleModel, 0, 114);
                // Establish a projected helmet as a control, independently of the equip hook.
                TintMapApply.ApplyCurrentColors(npc);
            });

            for (var pass = 0; pass < 2; pass++)
            {
                ctx.AssertEqual((ushort)1114, native.m_cAppearance.m_nHeadVariation, "The visible helmet uses its render head.");
                ctx.AssertEqual(1, GetHiddenWhenEquipped(helmet), "The separate attachment is hidden while projected.");
                await RunAssignedAsync(ctx, npc, () =>
                {
                    ClearAllActions();
                    ActionUnequipItem(helmet);
                });
                await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.Head, npc) != helmet,
                    10f, "the helmet to leave the NPC head slot");
                await ctx.DelaySecondsAsync(0.75f);
                ctx.AssertEqual(originalHead, native.m_cAppearance.m_nHeadVariation, "Unequipping restores the canonical head.");
                ctx.AssertEqual(originalHead, native.m_pStats.m_nHeadVariation, "The canonical head never changes.");
                ctx.AssertEqual(0, GetHiddenWhenEquipped(helmet), "The removed helmet's render-only hidden flag is released.");
                ctx.AssertEqual(npc, GetItemPossessor(helmet), "The removed helmet stays in the NPC inventory.");
                await RunAssignedAsync(ctx, npc, () => ActionEquipItem(helmet, InventorySlot.Head));
                await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.Head, npc) == helmet,
                    10f, "the same helmet to re-equip");
                await ctx.DelaySecondsAsync(0.75f);
                ctx.AssertEqual((ushort)1114, native.m_cAppearance.m_nHeadVariation, "Re-equipping automatically restores the helmet visual.");
                ctx.Assert(HelmetModelRendererService.IsShownByOwner(helmet), "The helmet remains visible by owner choice.");
            }
            ctx.SetResultDetail("Two real unequip/re-equip cycles on an unpossessed NPC restored its canonical head, released the removed helmet's native hidden flag, automatically restored the equipped render head, and retained item identity and ownership.");
        }

        [EngineTest("Saved and copied helmet wearers keep their head size", Category = "NpcEquipmentAppearance", TimeoutSeconds = 60f)]
        public static async Task SavedHelmetWearersKeepTheirHeadSize(EngineTestContext ctx)
        {
            const float helmetScale = 0.85f; // appearance.2da HELMET_SCALE_F, human
            var npc = ctx.SpawnCreature("civilian");
            await ctx.DelaySecondsAsync(1f);
            var helmet = await ctx.EquipItemAsync(npc, "advent_helmet", InventorySlot.Head);
            await RunAssignedAsync(ctx, npc, () =>
            {
                SetItemCursedFlag(helmet, false);
                SetPlotFlag(helmet, false);
                ItemAppearanceRefreshService.Set(helmet, ItemAppearanceType.SimpleModel, 0, 114);
                TintMapApply.ApplyCurrentColors(npc);
            });
            AssertProjectedHead(ctx, npc, helmetScale, "The original wearer");

            // The DM Creature Manager saves a live creature (ObjectPlugin.Serialize) and spawns a copy of the
            // deserialized object. Each saved generation must keep the same head, not multiply the helmet scale in.
            var current = npc;
            for (var generation = 1; generation <= 3; generation++)
                current = await SpawnSavedCopyAsync(ctx, current, npc, helmetScale, $"Saved generation {generation}");

            // A creature saved before its base head size was stored kept only the projected head transform
            // and the helmet's projection marker; it recovers the default head.
            await RunAssignedAsync(ctx, current, () =>
            {
                DeleteLocalFloat(current, "HELMET_RENDER_BASE_HEAD_SCALE");
                SetObjectVisualTransform(current, ObjectVisualTransform.Scale, helmetScale,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead);
            });
            var legacy = ObjectPlugin.Serialize(current);
            await SpawnSavedCopyAsync(ctx, current, npc, helmetScale, "A creature saved before the fix");

            // The owner hides (or the wearer unequips) the helmet of a pre-fix creature before its first refresh:
            // clearing the projection marker must not lose the recovery, either hidden or shown again.
            var hidden = OBJECT_INVALID;
            await RunAssignedAsync(ctx, npc, () =>
            {
                var saved = ObjectPlugin.Deserialize(legacy);
                ctx.Track(saved);
                hidden = CopyObject(saved, GetLocation(npc));
                HelmetModelRenderer.SetShownByOwner(GetItemInSlot(InventorySlot.Head, hidden), false);
                TintMapApply.ApplyCurrentColors(hidden);
            });
            ctx.Track(hidden);
            ctx.Assert(Math.Abs(GetObjectVisualTransform(hidden, ObjectVisualTransform.Scale,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead) - 1f) < 0.001f,
                "Hiding a pre-fix creature's helmet before its first refresh restores the default head size.");
            await RunAssignedAsync(ctx, hidden, () =>
            {
                HelmetModelRenderer.SetShownByOwner(GetItemInSlot(InventorySlot.Head, hidden), true);
                TintMapApply.ApplyCurrentColors(hidden);
            });
            AssertProjectedHead(ctx, hidden, helmetScale, "Showing the helmet again");

            var unequipped = OBJECT_INVALID;
            await RunAssignedAsync(ctx, npc, () =>
            {
                var saved = ObjectPlugin.Deserialize(legacy);
                ctx.Track(saved);
                unequipped = CopyObject(saved, GetLocation(npc));
                HelmetModelRenderer.Release(GetItemInSlot(InventorySlot.Head, unequipped));
                ctx.Assert(Math.Abs(HelmetModelRenderer.GetHeadScale(unequipped) - 1f) < 0.001f,
                    "Releasing a pre-fix creature's helmet keeps its recovered head size.");
            });
            ctx.Track(unequipped);
            ctx.SetResultDetail("Three Creature Manager save/spawn generations of a projected female human kept the head at the 0.85 helmet scale with a head size of 1; a creature saved before the fix recovered its head, also when its helmet was hidden, shown again or released before its first refresh.");
        }

        [EngineTest("Helmet head sizes survive appearance changes, player head sizes and moved helmets", Category = "NpcEquipmentAppearance", TimeoutSeconds = 60f)]
        public static async Task HelmetHeadSizeSurvivesRestoresAndAuthoritativeSizes(EngineTestContext ctx)
        {
            const float helmetScale = 0.85f; // appearance.2da HELMET_SCALE_F, human
            var npc = await SpawnProjectedCivilianAsync(ctx);

            // A projected wearer refreshed into an appearance without render heads restores its own head, and
            // switching back projects that head again rather than recovering the restored value as a save.
            var originalAppearance = GetAppearanceType(npc);
            await RunAssignedAsync(ctx, npc, () =>
            {
                SetCreatureAppearanceType(npc, AppearanceType.Gnome);
                TintMapApply.ApplyCurrentColors(npc);
            });
            ctx.Assert(Math.Abs(GetObjectVisualTransform(npc, ObjectVisualTransform.Scale,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead) - 1f) < 0.001f,
                "An appearance without render heads restores the wearer's own head size.");
            ctx.AssertEqual(0, GetLocalInt(GetItemInSlot(InventorySlot.Head, npc), "HELMET_RENDER_HEAD_HIDDEN"),
                "Restoring the head clears the projection marker.");
            await RunAssignedAsync(ctx, npc, () =>
            {
                SetCreatureAppearanceType(npc, originalAppearance);
                TintMapApply.ApplyCurrentColors(npc);
            });
            AssertProjectedHead(ctx, npc, helmetScale, "Switching back to a render-head appearance");

            // A pre-fix save whose head size is then set from authoritative data (a player's stored head size at
            // login, the editor, /headscale) before its first refresh projects that size, never a recovery of it.
            var legacy = await SerializeLegacyAsync(ctx, npc, helmetScale);
            var player = OBJECT_INVALID;
            await RunAssignedAsync(ctx, npc, () =>
            {
                var saved = ObjectPlugin.Deserialize(legacy);
                ctx.Track(saved);
                player = CopyObject(saved, GetLocation(npc));
                HelmetModelRenderer.SetHeadScale(player, 1f);
                TintMapApply.ApplyCurrentColors(player);
            });
            ctx.Track(player);
            AssertProjectedHead(ctx, player, helmetScale, "An authoritative head size of 1 set before the first refresh");
            await RunAssignedAsync(ctx, player, () =>
            {
                HelmetModelRenderer.SetHeadScale(player, 1.1f);
                TintMapApply.ApplyCurrentColors(player);
            });
            ctx.Assert(Math.Abs(GetObjectVisualTransform(player, ObjectVisualTransform.Scale,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead) - 1.1f * helmetScale) < 0.001f &&
                Math.Abs(HelmetModelRenderer.GetHeadScale(player) - 1.1f) < 0.001f,
                "A chosen head size is projected as set.");

            // A pre-fix save reads back its recovered head size before its first refresh.
            var unrefreshed = OBJECT_INVALID;
            await RunAssignedAsync(ctx, npc, () =>
            {
                var saved = ObjectPlugin.Deserialize(legacy);
                ctx.Track(saved);
                unrefreshed = CopyObject(saved, GetLocation(npc));
                ctx.Assert(Math.Abs(HelmetModelRenderer.GetHeadScale(unrefreshed) - 1f) < 0.001f,
                    "A pre-fix save reads its recovered head size before its first refresh.");
            });
            ctx.Track(unrefreshed);

            // A pre-fix save compounded 40 times (far past any fixed retry count) recovers into the head-size range.
            var manyTimes = await SerializeLegacyAsync(ctx, npc, (float)Math.Pow(helmetScale, 40));
            var compounded = OBJECT_INVALID;
            await RunAssignedAsync(ctx, npc, () =>
            {
                var saved = ObjectPlugin.Deserialize(manyTimes);
                ctx.Track(saved);
                compounded = CopyObject(saved, GetLocation(npc));
                TintMapApply.ApplyCurrentColors(compounded);
            });
            ctx.Track(compounded);
            ctx.Assert(Math.Abs(HelmetModelRenderer.GetHeadScale(compounded) - helmetScale) < 0.001f &&
                Math.Abs(GetObjectVisualTransform(compounded, ObjectVisualTransform.Scale,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead) - helmetScale * helmetScale) < 0.001f,
                "A head saved 40 times recovers to the smallest allowed head size, not a sliver.");

            // A helmet still carrying a projection marker that another creature equips says nothing about that
            // creature's head.
            var stray = OBJECT_INVALID;
            var other = ctx.SpawnCreature("civilian");
            await ctx.DelaySecondsAsync(1f);
            await RunAssignedAsync(ctx, npc, () =>
            {
                var saved = ObjectPlugin.Deserialize(legacy);
                ctx.Track(saved);
                stray = CopyObject(GetItemInSlot(InventorySlot.Head, saved), GetLocation(npc), other, bCopyLocalState: true);
            });
            ctx.Assert(GetLocalInt(stray, "HELMET_RENDER_HEAD_HIDDEN") != 0, "The moved helmet still carries its marker.");
            await RunAssignedAsync(ctx, other, () =>
            {
                SetItemCursedFlag(stray, false);
                SetPlotFlag(stray, false);
            });
            await RunAssignedAsync(ctx, other, () => ActionEquipItem(stray, InventorySlot.Head));
            await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.Head, other) == stray, 10f, "the moved helmet to equip");
            await RunAssignedAsync(ctx, other, () => TintMapApply.ApplyCurrentColors(other));
            AssertProjectedHead(ctx, other, helmetScale, "A creature equipping a helmet that kept a marker");
            ctx.SetResultDetail("An appearance switch restored and re-projected the head; an authoritative head size set on a pre-fix save before its first refresh was projected as set (1 and 1.1); a pre-fix save read its recovered size before refreshing; and a moved helmet's stale marker left its new wearer's head alone.");
        }

        private static async Task<uint> SpawnProjectedCivilianAsync(EngineTestContext ctx)
        {
            var npc = ctx.SpawnCreature("civilian");
            await ctx.DelaySecondsAsync(1f);
            var helmet = await ctx.EquipItemAsync(npc, "advent_helmet", InventorySlot.Head);
            await RunAssignedAsync(ctx, npc, () =>
            {
                SetItemCursedFlag(helmet, false);
                SetPlotFlag(helmet, false);
                ItemAppearanceRefreshService.Set(helmet, ItemAppearanceType.SimpleModel, 0, 114);
                TintMapApply.ApplyCurrentColors(npc);
            });
            AssertProjectedHead(ctx, npc, 0.85f, "The fixture wearer");
            return npc;
        }

        // A projected creature as the old code saved it: projected head transform, helmet marker, no base local.
        private static async Task<string> SerializeLegacyAsync(EngineTestContext ctx, uint projected, float helmetScale)
        {
            var legacy = string.Empty;
            await RunAssignedAsync(ctx, projected, () =>
            {
                var baseScale = GetLocalFloat(projected, "HELMET_RENDER_BASE_HEAD_SCALE");
                DeleteLocalFloat(projected, "HELMET_RENDER_BASE_HEAD_SCALE");
                SetObjectVisualTransform(projected, ObjectVisualTransform.Scale, helmetScale,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead);
                legacy = ObjectPlugin.Serialize(projected);
                SetLocalFloat(projected, "HELMET_RENDER_BASE_HEAD_SCALE", baseScale);
            });
            return legacy;
        }

        private static async Task<uint> SpawnSavedCopyAsync(EngineTestContext ctx, uint source, uint anchor,
            float helmetScale, string label)
        {
            var saved = OBJECT_INVALID;
            var copy = OBJECT_INVALID;
            await RunAssignedAsync(ctx, anchor, () =>
            {
                saved = ObjectPlugin.Deserialize(ObjectPlugin.Serialize(source));
                copy = CopyObject(saved, GetLocation(anchor));
            });
            ctx.Track(saved);
            ctx.Assert(GetIsObjectValid(copy), $"{label}: the saved creature spawns.");
            ctx.Track(copy);
            await RunAssignedAsync(ctx, copy, () => TintMapApply.ApplyCurrentColors(copy));
            AssertProjectedHead(ctx, copy, helmetScale, label);
            return copy;
        }

        private static void AssertProjectedHead(EngineTestContext ctx, uint creature, float helmetScale, string label)
        {
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(creature);
            ctx.AssertEqual((ushort)1114, native.m_cAppearance.m_nHeadVariation, $"{label}: the helmet renders through the head.");
            var rendered = GetObjectVisualTransform(creature, ObjectVisualTransform.Scale,
                nScope: ObjectVisualTransformDataScopeType.CreatureHead);
            ctx.Assert(Math.Abs(rendered - helmetScale) < 0.001f,
                $"{label}: the head carries the helmet scale once (expected {helmetScale}, was {rendered}).");
            ctx.Assert(Math.Abs(HelmetModelRenderer.GetHeadScale(creature) - 1f) < 0.001f,
                $"{label}: the creature's own head size stays 1.");
        }

        [EngineTest("Helmet model changes move between the native helmet and render heads", Category = "NpcEquipmentAppearance", TimeoutSeconds = 60f)]
        public static async Task HelmetModelChangesCrossNativeHelmet(EngineTestContext ctx)
        {
            var npc = ctx.SpawnCreature("civilian");
            await ctx.DelaySecondsAsync(1f);
            var helmet = await ctx.EquipItemAsync(npc, "advent_helmet", InventorySlot.Head);
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(npc);
            var originalHead = native.m_pStats.m_nHeadVariation;

            // Helmet 281 has no render head (helm_064 gained one), so it is the native attachment between two
            // render heads. Repeat the cycle, as the appearance editor does while scrolling.
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var model in new[] { 114, 281, 65 })
                {
                    await RunAssignedAsync(ctx, npc, () =>
                    {
                        ItemAppearanceRefreshService.Set(helmet, ItemAppearanceType.SimpleModel, 0, model);
                        EquippedItemAppearance.Refresh(npc, helmet);
                    });
                    await ctx.WaitFrameAsync();

                    var projected = model != 281;
                    ctx.AssertEqual(projected,
                        HelmetModelRendererService.RendersThroughHead(npc, TintMapModelResolver.GetCurrentSelections(npc)),
                        $"Pass {pass}: helm_{model:000} render path");
                    ctx.AssertEqual(projected ? (ushort)(HelmetModelRendererService.HeadBase + model) : originalHead,
                        native.m_cAppearance.m_nHeadVariation, $"Pass {pass}: helm_{model:000} replicated head");
                    ctx.AssertEqual(projected ? 1 : 0, GetHiddenWhenEquipped(helmet),
                        $"Pass {pass}: helm_{model:000} native attachment hidden flag");
                    ctx.AssertEqual(projected ? OBJECT_INVALID : helmet, native.m_cAppearance.m_oidHeadItem,
                        $"Pass {pass}: helm_{model:000} replicated head item");
                    ctx.Assert(HelmetModelRendererService.IsShownByOwner(helmet), "The helmet remains visible by owner choice.");
                    ctx.AssertEqual(originalHead, native.m_pStats.m_nHeadVariation, "The canonical head never changes.");
                }
            }
            ctx.SetResultDetail("Two helmet model cycles 114 -> 281 -> 65 moved between render heads and the native helm_281 attachment, kept the native hidden flag and replicated head item consistent with each render path, and left the canonical head and owner visibility unchanged.");
        }

        [EngineTest("Tint module declares the client material and mask packs", Category = "Tint")]
        public static Task ModuleDeclaresTintAssets(EngineTestContext ctx)
        {
            var module = NWNXLib.g_pAppManager.m_pServerExoApp.GetModule();
            ctx.Assert(module != null, "The running module must exist.");
            var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < module.m_pHakFiles.Count; index++)
                declared.Add(module.m_pHakFiles[index].ToString());

            // Server-side 2DA lookups still succeed when an old packed module omits these
            // packs. The client then renders converted models without their materials.
            foreach (var hak in new[] { "sw_tint_mtr", "sw_tint0", "sw_tint1", "sw_tint2" })
                ctx.Assert(declared.Contains(hak), $"The loaded module must declare {hak}.hak for clients.");
            return Task.CompletedTask;
        }

        [EngineTest("Tint Shuttle Pilot refresh installs authored helmet and chest dyes", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task ShuttlePilotRefreshInstallsAuthoredRows(EngineTestContext ctx)
        {
            var pilot = GetObjectByTag("novapilot");
            ctx.Assert(GetIsObjectValid(pilot), "The starter area's placed Shuttle Pilot must exist.");
            var helmet = GetItemInSlot(InventorySlot.Head, pilot);
            var armor = GetItemInSlot(InventorySlot.Chest, pilot);
            ctx.AssertEqual(114, GetItemAppearance(helmet, ItemAppearanceType.SimpleModel, 0), "Pilot helmet model");
            ctx.AssertEqual(249, GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Torso), "Pilot chest model");
            var originalHelmetColors = ReadArmorColors(helmet);
            var originalArmorColors = ReadArmorColors(armor);
            var nativePilot = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(pilot);
            var originalHead = nativePilot.m_pStats.m_nHeadVariation;
            await RunAssignedAsync(ctx, GetArea(pilot), () => TintMap.QueueRefresh(pilot));
            await ctx.WaitUntilAsync(() => ReadNativeRows(ctx, pilot).Any(row => row.Material == "helm_114"),
                5f, "the queued pilot tint refresh");
            var rows = ReadNativeRows(ctx, pilot);
            ctx.AssertEqual((ushort)1114, nativePilot.m_cAppearance.m_nHeadVariation,
                "Helmet114 geometry must render through the head which receives creature material rows.");
            ctx.AssertEqual(OBJECT_INVALID, nativePilot.m_cAppearance.m_oidHeadItem,
                "The separate native helmet is suppressed in the replicated appearance.");
            // Full creature updates send the worn helmet from the inventory unless it is natively hidden.
            ctx.AssertEqual(1, GetHiddenWhenEquipped(helmet), "The native helmet attachment is hidden from clients.");
            ctx.Assert(HelmetModelRendererService.IsShownByOwner(helmet), "The owner still shows the helmet.");
            // The server rebuilds the replicated equipment before every client appearance update.
            nativePilot.UpdateAppearanceForEquippedItems();
            ctx.AssertEqual(OBJECT_INVALID, nativePilot.m_cAppearance.m_oidHeadItem,
                "The native equipment refresh sent to observers keeps the helmet on its render head.");
            ctx.AssertEqual((ushort)1114, nativePilot.m_cAppearance.m_nHeadVariation,
                "The native equipment refresh keeps the render head.");
            ctx.AssertEqual(originalHead, nativePilot.m_pStats.m_nHeadVariation, "Canonical head remains unchanged.");
            ctx.AssertEqual((int)originalHead, GetCreatureBodyPart(CreaturePart.Head, pilot),
                "Appearance editing and persistence still read the canonical head through NWScript.");
            ctx.AssertEqual(helmet, GetItemInSlot(InventorySlot.Head, pilot), "Helmet remains equipped.");
            AssertNoResetRecords(ctx, rows);
            AssertNativeRow(ctx, rows, "helm_114", "rowcloth1", (704f + 135f + 0.5f) / 2048f);
            AssertNativeRow(ctx, rows, "helm_114", "rowleath1", (880f + 23f + 0.5f) / 2048f);
            AssertNativeRow(ctx, rows, "pfh0_chest249", "rowmetal1", (352f + 133f + 0.5f) / 2048f);
            AssertNativeRow(ctx, rows, "pfh0_chest249", "rowcloth1", (704f + 132f + 0.5f) / 2048f);
            ctx.Assert(originalHelmetColors.SequenceEqual(ReadArmorColors(helmet)), "Untinted helmet palette fields remain authored.");
            ctx.Assert(originalArmorColors.SequenceEqual(ReadArmorColors(armor)), "Untinted armor palette fields remain authored.");

            var selection = TintMapModelResolver.GetCurrentSelections(pilot).Single(s => s.Material.Resref == "helm_114");
            ctx.Assert(RobeModelRenderer.SupportsRgb(selection) && HelmetModelRendererService.SupportsRgb(selection),
                "Helmet RGB editing must remain available for a human wearer.");
            var color = new TintMapColor(17, 83, 209);
            var layer = TintMapLayerType.Cloth1;
            var channel = (int)AppearanceArmorColor.Cloth1;
            await RunAssignedAsync(ctx, pilot, () =>
            {
                TintMapItemColor.SetColor(pilot, selection, layer, color);
                AssertNativeRgb(ctx, helmet, "helm_114", layer, color);
                AssertNativeRgb(ctx, pilot, "helm_114", layer, color);
                ctx.AssertEqual(135,
                    GetItemAppearance(helmet, ItemAppearanceType.ArmorColor, channel), "Exact RGB must not replace the authored palette with an approximation.");
                ctx.AssertEqual(135, TintMapColorResolverService.GetStandardColorId(pilot, selection, layer), "The authored helmet baseline survives an RGB edit.");
                TintMapApply.ApplyCurrentColors(pilot);
                AssertNativeRgb(ctx, helmet, "helm_114", layer, color);
                TintMapItemColor.ResetColor(pilot, selection, layer);
                ctx.AssertEqual(135, GetItemAppearance(helmet, ItemAppearanceType.ArmorColor, channel), "Reset restores the authored helmet dye.");
                AssertNativeRow(ctx, ReadNativeRows(ctx, helmet), "helm_114", "rowcloth1", (704f + 135f + 0.5f) / 2048f);
                AssertProjectionCleared(ctx, helmet, channel);
            });
            await RunAssignedAsync(ctx, pilot, () =>
            {
                foreach (var dyeLayer in selection.Material.Layers)
                {
                    var rgb = new TintMapColor(17, 27, 203);
                    try
                    {
                        TintMapItemColor.SetGlobalItemCustomColor(pilot, new[] { selection }, dyeLayer, rgb, helmet);
                        AssertNativeRgb(ctx, pilot, "helm_114", dyeLayer, rgb);
                        AssertNativeRgb(ctx, helmet, "helm_114", dyeLayer, rgb);
                        ctx.Assert(originalHelmetColors.SequenceEqual(ReadArmorColors(helmet)), "RGB never approximates native dyes.");
                        ctx.AssertEqual((ushort)1114, nativePilot.m_cAppearance.m_nHeadVariation, "Picker retains the tintable render path.");
                    }
                    finally
                    {
                        TintMapItemColor.ResetGlobalItemCustomColor(pilot, new[] { selection }, dyeLayer);
                    }
                }
                try
                {
                    HelmetModelRenderer.SetShownByOwner(helmet, false);
                    TintMapApply.RefreshAfterColorChange(pilot);
                    ctx.AssertEqual(originalHead, nativePilot.m_cAppearance.m_nHeadVariation, "Hide helmet restores the canonical head.");
                    ctx.AssertEqual(1, GetHiddenWhenEquipped(helmet), "Rendering honors the user's hidden flag.");
                    ctx.Assert(!HelmetModelRendererService.IsShownByOwner(helmet), "The owner's hide choice is kept.");
                }
                finally
                {
                    HelmetModelRenderer.SetShownByOwner(helmet, true);
                    TintMapApply.RefreshAfterColorChange(pilot);
                }
                ctx.AssertEqual((ushort)1114, nativePilot.m_cAppearance.m_nHeadVariation, "Show helmet restores the render head.");
                ctx.AssertEqual(1, GetHiddenWhenEquipped(helmet), "Show helmet hides the native attachment again.");

                // The head path carries the native per-species helmet scale on top of the
                // creature's own head size, and restores that head size when the helmet hides.
                const float pilotHelmetScale = 0.85f; // appearance.2da HELMET_SCALE_F, human
                ctx.Assert(Math.Abs(GetObjectVisualTransform(pilot, ObjectVisualTransform.Scale,
                        nScope: ObjectVisualTransformDataScopeType.CreatureHead) - pilotHelmetScale) < 0.001f,
                    "The render head carries the female human helmet scale.");
                HelmetModelRenderer.SetHeadScale(pilot, 1.1f);
                ctx.Assert(Math.Abs(HelmetModelRenderer.GetHeadScale(pilot) - 1.1f) < 0.001f,
                    "Head size reads back as the creature's own value while projected.");
                ctx.Assert(Math.Abs(GetObjectVisualTransform(pilot, ObjectVisualTransform.Scale,
                        nScope: ObjectVisualTransformDataScopeType.CreatureHead) - 1.1f * pilotHelmetScale) < 0.001f,
                    "A head size change while projected keeps the helmet scale.");
                HelmetModelRenderer.SetShownByOwner(helmet, false);
                TintMapApply.RefreshAfterColorChange(pilot);
                ctx.Assert(Math.Abs(GetObjectVisualTransform(pilot, ObjectVisualTransform.Scale,
                        nScope: ObjectVisualTransformDataScopeType.CreatureHead) - 1.1f) < 0.001f,
                    "Hiding the helmet restores the creature's own head size.");
                HelmetModelRenderer.SetShownByOwner(helmet, true);
                HelmetModelRenderer.SetHeadScale(pilot, 1f);
                TintMapApply.RefreshAfterColorChange(pilot);

                // Head models never fall back across race: a wearer without a generated head for
                // its race keeps the native helmet (presets only) instead of rendering headless.
                var originalAppearance = GetAppearanceType(pilot);
                try
                {
                    SetCreatureAppearanceType(pilot, AppearanceType.Gnome);
                    TintMapApply.RefreshAfterColorChange(pilot);
                    ctx.AssertEqual(nativePilot.m_pStats.m_nHeadVariation, nativePilot.m_cAppearance.m_nHeadVariation,
                        "A race without generated helmet heads keeps its canonical head.");
                    ctx.AssertEqual(helmet, nativePilot.m_cAppearance.m_oidHeadItem,
                        "A race without generated helmet heads keeps the native helmet attachment.");
                    ctx.AssertEqual(0, GetHiddenWhenEquipped(helmet),
                        "The native helmet is visible to clients again where it cannot render through the head.");
                    ctx.Assert(!HelmetModelRendererService.SupportsRgb(TintMapModelResolver.GetCurrentSelections(pilot)
                            .Single(s => s.Material.Resref == "helm_114")),
                        "RGB is unavailable where the helmet cannot render through the head.");
                }
                finally
                {
                    SetCreatureAppearanceType(pilot, originalAppearance);
                    TintMapApply.RefreshAfterColorChange(pilot);
                }
                ctx.AssertEqual((ushort)1114, nativePilot.m_cAppearance.m_nHeadVariation, "Restoring the race restores the render head.");
            });
            await ctx.DelaySecondsAsync(0.5f);
            ctx.AssertEqual((ushort)1114, nativePilot.m_cAppearance.m_nHeadVariation, "Appearance projection survives native server updates.");
            ctx.Assert(originalArmorColors.SequenceEqual(ReadArmorColors(armor)), "Helmet RGB never changes armor dyes.");
            ctx.SetResultDetail("Helmet114 renders through replicated head1114, keeping its canonical head, equipped item and native dyes; exact picker RGB reaches every used layer and visibility restores the original head. Server state only; client rendering is not attached.");
        }

        [EngineTest("Tint NPC spawn installs authored hair and clothing rows", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task CreatureSpawnInstallsAuthoredRows(EngineTestContext ctx)
        {
            var civilian = await SpawnCivilianAsync(ctx);

            // Do not invoke the tint service here: this verifies the actual spawn event and its
            // delayed refresh, independently of the explicit-refresh test below.
            await ctx.WaitUntilAsync(
                () => ReadNativeRows(ctx, civilian).Any(row => row.Parameter == "rowhair") &&
                      ReadNativeRows(ctx, civilian).Any(row => row.Material == "pfh0_robe187" && row.Parameter == "rowcloth1"),
                10f,
                "the NPC spawn hook to install native hair and dress palette rows");

            var rows = AssertAuthoredRows(ctx, civilian);
            ctx.SetResultDetail($"Automatic NPC spawn installed {rows.Count} native rows; hair=31, dress cloth1=174. Server state only; no client renderer is attached.");
        }

        [EngineTest("Tint NPC full refresh preserves all rows without native duplicates", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task CompleteRefreshReplacesStaleRowsWithoutDuplicates(EngineTestContext ctx)
        {
            var civilian = await SpawnCivilianAsync(ctx);

            // Seed both obsolete custom-color transport and incorrect current rows. A complete
            // refresh must remove them, then preserve every subsequently written palette row.
            List<NativeTintRow> firstRows = null;
            await RunAssignedAsync(ctx, civilian, () =>
            {
                SetMaterialShaderUniformVec4(civilian, string.Empty, "tintHair", 1f, 0f, 0f);
                SetMaterialShaderUniformInt(civilian, string.Empty, "useCustomHair", 1);
                SetMaterialShaderUniformVec4(civilian, string.Empty, "rowHair", 0f);
                SetMaterialShaderUniformVec4(civilian, "pfh0_robe187", "rowCloth1", 0f);
                var seededRows = ReadNativeRows(ctx, civilian);
                ctx.Assert(seededRows.Any(row => row.Parameter == "usecustomhair"),
                    "The native setter must install the obsolete parameter before testing its cleanup.");
                AssertNativeRow(ctx, seededRows, string.Empty, "rowhair", 0f);
                AssertNativeRow(ctx, seededRows, "pfh0_robe187", "rowcloth1", 0f);
                TintMapApply.ApplyCurrentColors(civilian);
                firstRows = AssertAuthoredRows(ctx, civilian);
            });

            for (var repeat = 0; repeat < 5; repeat++)
            {
                await RunAssignedAsync(ctx, civilian, () =>
                {
                    TintMapApply.ApplyCurrentColors(civilian);
                    var repeatedRows = AssertAuthoredRows(ctx, civilian);
                    ctx.AssertEqual(firstRows.Count, repeatedRows.Count, "Native parameter count after repeated refresh");
                });
            }

            await ctx.WaitFrameAsync();
            AssertAuthoredRows(ctx, civilian);
            ctx.SetResultDetail($"Six complete refreshes retained {firstRows.Count} native rows with no duplicate keys or obsolete parameters; hair=31, dress cloth1=174. Server state only; client replication/rendering remain outside this test.");
        }

        [EngineTest("Tint single-material edits preserve other rows without native reset records", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task MaterialColorEditsPreserveOtherRows(EngineTestContext ctx)
        {
            var civilian = await SpawnCivilianAsync(ctx);
            List<NativeTintRow> originalRows = null;
            await RunAssignedAsync(ctx, civilian, () =>
            {
                TintMapApply.ApplyCurrentColors(civilian);
                originalRows = AssertAuthoredRows(ctx, civilian);
            });

            var dress = TintMapModelResolver.GetCurrentSelections(civilian)
                .Single(selection => selection.Material.Resref.Equals("pfh0_robe187", StringComparison.OrdinalIgnoreCase));
            var color = new TintMapColor(255, 0, 0);
            var colorId = TintMapPaletteColors.GetClosestColorId(TintMapLayerType.Cloth1, color);
            ctx.Assert(colorId != 174, "The edit must change the dress from its authored palette row.");
            var editedCoordinate = TintMapShaderColor.Encode(color);

            for (var repeat = 0; repeat < 3; repeat++)
            {
                await RunAssignedAsync(ctx, civilian, () =>
                {
                    TintMapItemColor.SetColor(civilian, dress, TintMapLayerType.Cloth1, color);
                    var editedRows = ReadNativeRows(ctx, civilian);
                    AssertNoResetRecords(ctx, editedRows);
                    ctx.AssertEqual(originalRows.Count, editedRows.Count, "Native row count after individual material edit");
                    foreach (var original in originalRows)
                    {
                        var expected = original.Material == "pfh0_robe187" && original.Parameter == "rowcloth1"
                            ? editedCoordinate
                            : original.Value;
                        AssertNativeRow(ctx, editedRows, original.Material, original.Parameter, expected);
                    }
                });

                await RunAssignedAsync(ctx, civilian, () =>
                {
                    TintMapItemColor.ResetColor(civilian, dress, TintMapLayerType.Cloth1);
                    AssertAuthoredRows(ctx, civilian);
                });
            }
            ctx.SetResultDetail($"Three dress-color edit/reset cycles preserved all {originalRows.Count} native rows with no type-zero reset records; unrelated skin, hair, tattoos and clothing stayed unchanged.");
        }

        [EngineTest("Player hair and gear tint edits preserve unrelated material overrides", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task PlayerTintEditsPreserveMaterialOverrides(EngineTestContext ctx)
        {
            var civilian = await SpawnCivilianAsync(ctx);
            var hairSelection = TintMapModelResolver.GetCurrentSelections(civilian)
                .First(selection => selection.GetPaletteSource(TintMapLayerType.Hair) == civilian &&
                                    selection.Material.Layers.Contains(TintMapLayerType.Hair));
            var hairColor = new TintMapColor(203, 41, 171);
            var hairState = TintMapVariable.GetCreatureColorStateName(TintMapLayerType.Hair);
            var hairMaterialState = TintMapVariable.GetName(hairSelection.Material.Resref, TintMapLayerType.Hair);
            var unrelatedCreatureUniform = 0.625f;
            await RunAssignedAsync(ctx, civilian, () =>
            {
                TintMapApply.ApplyCurrentColors(civilian);
                SetMaterialShaderUniformVec4(civilian, string.Empty, "textureContrast", unrelatedCreatureUniform);
                TintMapCreatureColor.SetCreatureCustomColor(
                    civilian,
                    TintMapModelResolver.GetCurrentSelections(civilian),
                    TintMapLayerType.Hair,
                    hairColor);

                ctx.AssertEqual(hairColor.ToStoredValue(), GetLocalInt(civilian, hairState),
                    "The semantic hair color remains stored on the player creature");
                ctx.AssertEqual(hairColor.ToStoredValue(), GetLocalInt(civilian, hairMaterialState),
                    "The active hair material retains the persisted custom color");
                TintMapCreatureColor.CarryStoredCreatureCustomColors(civilian);

                var rows = ReadNativeRows(ctx, civilian);
                AssertNoResetRecords(ctx, rows);
                AssertNativeRow(ctx, rows, string.Empty, "texturecontrast", unrelatedCreatureUniform);
                AssertNativeRgb(ctx, civilian, string.Empty, TintMapLayerType.Hair, hairColor);
            });

            var pilot = GetObjectByTag("novapilot");
            ctx.Assert(GetIsObjectValid(pilot), "The starter-area Shuttle Pilot must exist for the worn-gear check.");
            var helmet = GetItemInSlot(InventorySlot.Head, pilot);
            var helmetSelection = TintMapModelResolver.GetCurrentSelections(pilot)
                .Single(selection => selection.IsWornHelmet && selection.Material.Resref == "helm_114");
            const float unrelatedHelmetUniform = 0.375f;
            await RunAssignedAsync(ctx, pilot, () =>
            {
                TintMapApply.ApplyCurrentColors(pilot);
                SetMaterialShaderUniformVec4(helmet, "helm_114", "metalShine", unrelatedHelmetUniform);
                TintMapItemColor.SetColor(
                    pilot,
                    helmetSelection,
                    TintMapLayerType.Cloth1,
                    new TintMapColor(19, 88, 201));
                EquippedItemAppearance.Refresh(pilot, helmet, resetShaderOverrides: false);

                var rows = ReadNativeRows(ctx, helmet);
                AssertNoResetRecords(ctx, rows);
                AssertNativeRow(ctx, rows, "helm_114", "metalshine", unrelatedHelmetUniform);
            });

            ctx.SetResultDetail("Hair custom color storage and spawn-style restoration retained its exact RGB, while hair and worn-helmet picker edits, including the equipment appearance refresh, preserved unrelated shader uniform values without reset records.");
        }

        [EngineTest("Saved player hair and gear tints survive reload and repeated entry refreshes", Category = "Tint", TimeoutSeconds = 45f)]
        public static async Task SavedPlayerTintStateSurvivesReload(EngineTestContext ctx)
        {
            using var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var player = fixture.Creature;
            var outfit = GetItemInSlot(InventorySlot.Chest, player);
            ctx.Assert(GetIsObjectValid(outfit), "The saved player fixture must retain its equipped outfit.");
            var selections = TintMapModelResolver.GetCurrentSelections(player);
            var hairSelection = selections.First(selection =>
                selection.GetPaletteSource(TintMapLayerType.Hair) == player &&
                selection.Material.Layers.Contains(TintMapLayerType.Hair));
            var hairColor = new TintMapColor(211, 43, 167);
            var gearColor = new TintMapColor(31, 192, 86);
            const int hairPalette = 47;
            const int clothPalette = 88;
            var serialized = string.Empty;

            await RunAssignedAsync(ctx, player, () =>
            {
                SetColor(player, ColorChannel.Hair, hairPalette);
                ItemPlugin.SetItemAppearance(
                    outfit,
                    ItemAppearanceType.ArmorColor,
                    (int)AppearanceArmorColor.Cloth1,
                    clothPalette,
                    updateCreatureAppearance: true);
                TintMapCreatureColor.SetCreatureCustomColor(
                    player,
                    selections,
                    TintMapLayerType.Hair,
                    hairColor);
                TintMapItemColor.SetGlobalItemCustomColor(
                    player,
                    selections,
                    TintMapLayerType.Cloth1,
                    gearColor,
                    outfit);
                serialized = ObjectPlugin.Serialize(player);
            });

            var reloaded = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(player, () => reloaded = ObjectPlugin.Deserialize(serialized));
            ctx.Assert(GetIsObjectValid(reloaded), "The saved player export must deserialize.");
            ctx.Track(reloaded);
            ObjectPlugin.AddToArea(reloaded, ctx.Arena, GetPositionFromLocation(ctx.GetArenaLocation(0.5f, 0f)));
            await ctx.WaitFrameAsync();

            var reloadedOutfit = GetItemInSlot(InventorySlot.Chest, reloaded);
            ctx.Assert(GetIsObjectValid(reloadedOutfit), "Reload must retain the equipped outfit instance.");
            ctx.AssertEqual(hairPalette, GetColor(reloaded, ColorChannel.Hair),
                "The native hair preset is saved in the player appearance");
            ctx.AssertEqual(clothPalette,
                GetItemAppearance(reloadedOutfit, ItemAppearanceType.ArmorColor, (int)AppearanceArmorColor.Cloth1),
                "The native gear dye is saved in the item appearance");
            ctx.AssertEqual(hairColor.ToStoredValue(),
                GetLocalInt(reloaded, TintMapVariable.GetCreatureColorStateName(TintMapLayerType.Hair)),
                "The exact custom hair color is saved with the player creature");
            ctx.AssertEqual(gearColor.ToStoredValue(),
                GetLocalInt(reloadedOutfit, TintMapVariable.GetItemGlobalColorStateName(TintMapLayerType.Cloth1)),
                "The exact custom gear color is saved with the equipped item");
            await RunAssignedAsync(ctx, reloaded, () =>
                SetMaterialShaderUniformVec4(reloaded, string.Empty, "textureContrast", 0.625f));

            for (var pass = 0; pass < 2; pass++)
            {
                await RunAssignedAsync(ctx, reloaded, () =>
                {
                    // These are the same full color application and delayed spawn refresh
                    // used by module entry and player spawn after a saved character is loaded.
                    TintMapApply.ApplyCurrentColors(reloaded, resetShaderOverrides: false);
                    TintMap.QueueRefresh(reloaded, resetShaderOverrides: false);
                });
                await ctx.DelaySecondsAsync(0.5f);
            }

            await RunAssignedAsync(ctx, reloaded, () =>
            {
                var reloadedSelections = TintMapModelResolver.GetCurrentSelections(reloaded);
                var reloadedHair = reloadedSelections.First(selection =>
                    selection.GetPaletteSource(TintMapLayerType.Hair) == reloaded &&
                    selection.Material.Layers.Contains(TintMapLayerType.Hair));
                ctx.AssertEqual(hairColor, TintMapColorResolver.GetEffectiveDisplayColor(
                    reloaded, reloadedHair, TintMapLayerType.Hair), "Custom hair RGB after repeated entry refreshes");
                ctx.AssertEqual(gearColor, TintMapColorResolver.GetEffectiveDisplayColor(
                    reloaded, reloadedSelections.First(selection =>
                        selection.GetPaletteSource(TintMapLayerType.Cloth1) == reloadedOutfit &&
                        selection.Material.Layers.Contains(TintMapLayerType.Cloth1)), TintMapLayerType.Cloth1),
                    "Custom gear RGB after repeated entry refreshes");
                AssertNoResetRecords(ctx, ReadNativeRows(ctx, reloaded));
                AssertNativeRow(ctx, ReadNativeRows(ctx, reloaded), string.Empty, "texturecontrast", 0.625f);
            });

            ctx.SetResultDetail("Native hair/cloth palette IDs, exact custom RGB locals, equipped item tint state, and an unrelated material override survived object export/import and two module-entry/player-spawn-style refresh passes.");
        }

        [EngineTest("Tint Rodian bounty hunter feet and shins use authored leather dye", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task RodianEquipmentFallbacksInstallAuthoredLeatherRows(EngineTestContext ctx)
        {
            var hunter = ctx.SpawnCreature("malebh");
            await ctx.WaitUntilAsync(
                () => GetIsObjectValid(GetItemInSlot(InventorySlot.Chest, hunter)),
                10f,
                "the bounty hunter's authored outfit to be equipped");
            await ctx.WaitFrameAsync();

            await RunAssignedAsync(ctx, hunter, () =>
            {
                // The placed OOC hunter overrides the human blueprint's appearance. Match that
                // composed model while keeping its existing bountyhuntdred equipment and dyes.
                SetCreatureAppearanceType(hunter, (AppearanceType)10095);
                SetCreatureBodyPart(CreaturePart.Head, 56, hunter);
                SetColor(hunter, ColorChannel.Skin, 80);
                SetColor(hunter, ColorChannel.Hair, 20);
                SetColor(hunter, ColorChannel.Tattoo1, 53);
                SetColor(hunter, ColorChannel.Tattoo2, 68);
            });

            var expectedParts = new[]
            {
                (Part: AppearanceArmor.LeftFoot, Model: "pme0_footl247", Material: "pmh0_footl247", Number: 247),
                (Part: AppearanceArmor.RightFoot, Model: "pme0_footr247", Material: "pmh0_footr247", Number: 247),
                (Part: AppearanceArmor.LeftShin, Model: "pme0_shinl249", Material: "pmh0_shinl249", Number: 249),
                (Part: AppearanceArmor.RightShin, Model: "pme0_shinr249", Material: "pmh0_shinr249", Number: 249)
            };

            for (var repeat = 0; repeat < 2; repeat++)
            {
                await RunAssignedAsync(ctx, hunter, () =>
                {
                    ctx.AssertEqual("E", Get2DAString("appearance", "RACE", (int)GetAppearanceType(hunter)),
                        "Placed bounty hunter model race");
                    ctx.AssertEqual(0, (int)GetGender(hunter), "Placed bounty hunter model gender");
                    // The authored robe renders through its generated root; materials resolve against the base body.
                    ctx.AssertEqual(0, RobeModelRenderer.GetBasePhenotype(hunter), "Placed bounty hunter base phenotype");
                    var outfit = GetItemInSlot(InventorySlot.Chest, hunter);
                    ctx.AssertEqual("bountyhuntdred", GetResRef(outfit), "Bounty hunter outfit blueprint");
                    ctx.AssertEqual(23,
                        GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, (int)AppearanceArmorColor.Leather2),
                        "Authored bounty hunter leather2 palette index");
                    var selections = TintMapModelResolver.GetCurrentSelections(hunter);
                    foreach (var expected in expectedParts)
                    {
                        ctx.AssertEqual(expected.Number,
                            GetItemAppearance(outfit, ItemAppearanceType.ArmorModel, (int)expected.Part),
                            $"Authored {expected.Part} model");
                        var matches = selections.Where(selection =>
                                selection.ModelResref.Equals(expected.Model, StringComparison.OrdinalIgnoreCase))
                            .ToArray();
                        ctx.AssertEqual(1, matches.Length, $"Resolved tint selection for {expected.Model}");
                        var selection = matches[0];
                        ctx.AssertEqual(expected.Material, selection.Material.Resref.ToLowerInvariant(),
                            $"Canonical tint material for {expected.Model}");
                        ctx.Assert(selection.Material.Layers.SequenceEqual(new[] { TintMapLayerType.Leather2 }),
                            $"{expected.Model} must expose its authored leather2 layer.");
                        ctx.AssertEqual(outfit, selection.GetPaletteSource(TintMapLayerType.Leather2),
                            $"Equipment dye source for {expected.Model}");
                        ctx.Assert(selection.UsesItemColor(TintMapLayerType.Leather2),
                            $"{expected.Model} must read armor dyes.");
                        ctx.AssertEqual(23,
                            TintMapColorResolverService.GetStandardColorId(hunter, selection, TintMapLayerType.Leather2),
                            $"Resolved authored leather2 palette index for {expected.Model}");
                    }

                    TintMapApply.ApplyCurrentColors(hunter);
                    var rows = ReadNativeRows(ctx, hunter);
                    AssertNoResetRecords(ctx, rows);
                    foreach (var expected in expectedParts)
                        AssertNativeRow(ctx, rows, expected.Material, "rowleath2", (880f + 23f + 0.5f) / 2048f);
                    AssertNativeRow(ctx, rows, string.Empty, "rowskin", (80f + 0.5f) / 2048f);
                    AssertNativeRow(ctx, rows, string.Empty, "rowhair", (176f + 20f + 0.5f) / 2048f);
                });
            }

            ctx.SetResultDetail("Race E male base phenotype 0 (robe on its generated root) resolved both feet 247 and shins 249 to canonical human materials; two refreshes installed all four leather2=23 rows without reset records. Server state only; no client renderer is attached.");
        }

        [EngineTest("Tint native robe palette preserves authored colors and restores custom edits", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task NativeRobePalettePreservesAuthoredColorsAndResets(EngineTestContext ctx)
        {
            var civilian = await SpawnCivilianAsync(ctx);
            await RunAssignedAsync(ctx, civilian, () =>
            {
                // Large-body robes retain the native compatibility path.
                SetPhenoType((SWLOR.NWN.API.NWScript.Enum.PhenoType)2, civilian);
                var outfit = GetItemInSlot(InventorySlot.Chest, civilian);
                var originalItemColors = ReadArmorColors(outfit);
                var originalCreatureColors = new[] { ColorChannel.Skin, ColorChannel.Hair, ColorChannel.Tattoo1, ColorChannel.Tattoo2 }
                    .Select(channel => GetColor(civilian, channel)).ToArray();
                TintMapApply.ApplyCurrentColors(civilian);
                ctx.Assert(originalItemColors.SequenceEqual(ReadArmorColors(outfit)),
                    "An authored NPC with no custom tint must retain every raw armor palette field.");
                ctx.Assert(originalCreatureColors.SequenceEqual(
                        new[] { ColorChannel.Skin, ColorChannel.Hair, ColorChannel.Tattoo1, ColorChannel.Tattoo2 }
                            .Select(channel => GetColor(civilian, channel))),
                    "An authored NPC with no custom tint must retain every native creature palette field.");
                for (var channel = 0; channel < 120; channel++)
                {
                    AssertProjectionCleared(ctx, outfit, channel);
                    AssertProjectionCleared(ctx, civilian, channel);
                }

                var dress = GetCivilianDress(civilian);
                var color = new TintMapColor(255, 0, 0);
                var nativeColor = TintMapPaletteColors.GetClosestColorId(TintMapLayerType.Cloth1, color);
                var index = ArmorColorIndexCalculator.CalculatePerPart(AppearanceArmor.Robe, AppearanceArmorColor.Cloth1);
                ctx.Assert(nativeColor != 174, "The custom color must differ from the authored brown dress.");
                TintMapItemColor.SetColor(civilian, dress, TintMapLayerType.Cloth1, color);
                ctx.AssertEqual(nativeColor, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index),
                    "Custom robe cloth1 must reach the native PLT palette field");
                ctx.AssertEqual(174, TintMapColorResolverService.GetStandardColorId(civilian, dress, TintMapLayerType.Cloth1),
                    "The preset getter must retain the authored dress color beneath the projection");
                var restored = ObjectPlugin.Deserialize(ObjectPlugin.Serialize(outfit));
                ctx.Assert(GetIsObjectValid(restored), "The projected item snapshot must deserialize.");
                ctx.Track(restored);
                var restoredDress = new TintMapMaterialSelection(dress.ModelResref, dress.Material,
                    restored, civilian, true, AppearanceArmor.Robe);
                ctx.AssertEqual(nativeColor, GetItemAppearance(restored, ItemAppearanceType.ArmorColor, index),
                    "Droid-style item serialization must preserve the native projection");
                ctx.AssertEqual(174, TintMapColorResolverService.GetStandardColorId(civilian, restoredDress, TintMapLayerType.Cloth1),
                    "Droid-style item serialization must preserve the original preset baseline");
                DeleteLocalInt(restored, TintMapNativePaletteProjection.BaselineName(index));
                DeleteLocalInt(restored, TintMapNativePaletteProjection.LastAppliedName(index));
                TintMapOverrideLocals.ReplaceItemTintOverrides(outfit, restored);
                ctx.AssertEqual(174, TintMapColorResolverService.GetStandardColorId(civilian, restoredDress, TintMapLayerType.Cloth1),
                    "Equipment replacement must carry the native projection baseline with its tint locals");
                var projectedItemColors = ReadArmorColors(outfit);
                for (var channel = 0; channel < projectedItemColors.Length; channel++)
                    if (channel != index)
                        ctx.AssertEqual(originalItemColors[channel], projectedItemColors[channel],
                            $"A robe edit must not alter unrelated armor palette field {channel}");

                TintMapItemColor.ResetColor(civilian, dress, TintMapLayerType.Cloth1);
                ctx.AssertEqual(174, TintMapColorResolverService.GetStandardColorId(civilian, dress, TintMapLayerType.Cloth1),
                    "Reset restores the authored brown dress");
                ctx.AssertEqual(255, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index),
                    "Reset restores native global-color inheritance for the authored robe");
                AssertProjectionCleared(ctx, outfit, index);

                // Robe187 exposes skin, so a custom semantic skin color must also reach the
                // native creature field. Hair is on the head only and requires no native write.
                var skinColor = TintMapPaletteColors.GetClosestColorId(TintMapLayerType.Skin, color);
                ctx.Assert(skinColor != 2, "The custom skin color must differ from the authored palette.");
                TintMapCreatureColor.SetCreatureCustomColor(civilian, TintMapModelResolver.GetCurrentSelections(civilian),
                    TintMapLayerType.Skin, color);
                ctx.AssertEqual(skinColor, GetColor(civilian, ColorChannel.Skin), "Native robe skin projection");
                ctx.AssertEqual(2, TintMapColorResolverService.GetStandardColorId(civilian, dress, TintMapLayerType.Skin),
                    "Native skin projection must preserve the original preset");
                TintMapCreatureColor.SetCreatureCustomColor(civilian, TintMapModelResolver.GetCurrentSelections(civilian),
                    TintMapLayerType.Hair, color);
                ctx.AssertEqual(31, GetColor(civilian, ColorChannel.Hair),
                    "A head-only hair tint must not rewrite the native creature palette");
                TintMapCreatureColor.ResetCreatureCustomColor(civilian, TintMapLayerType.Skin);
                TintMapCreatureColor.ResetCreatureCustomColor(civilian, TintMapLayerType.Hair);
                ctx.AssertEqual(2, GetColor(civilian, ColorChannel.Skin), "Skin reset restores authored native color");
                AssertProjectionCleared(ctx, civilian, (int)TintMapLayerType.Skin);
                // Restore the normal head registration before checking all authored rows.
                SetPhenoType(SWLOR.NWN.API.NWScript.Enum.PhenoType.Normal, civilian);
                TintMapApply.ApplyCurrentColors(civilian);
                AssertAuthoredRows(ctx, civilian);
            });
            await ctx.DelaySecondsAsync(0.5f);
            await RunAssignedAsync(ctx, civilian, () =>
            {
                AssertAuthoredRows(ctx, civilian);
                ctx.AssertEqual(2, GetColor(civilian, ColorChannel.Skin),
                    "Queued refreshes must read the reset state instead of restoring an earlier custom projection");
                AssertProjectionCleared(ctx, civilian, (int)TintMapLayerType.Skin);
            });
            ctx.SetResultDetail("Native armor fields stayed unchanged without tint; custom robe cloth1 and skin reached native PLT fields, retained authored presets, and reset to brown/skin2. Head-only hair avoided a native write. No client renderer is attached.");
        }

        [EngineTest("Tint native robe palette retains external presets and per-part inheritance", Category = "Tint", TimeoutSeconds = 30f)]
        public static async Task NativeRobePaletteRetainsExternalPresetsAndInheritance(EngineTestContext ctx)
        {
            var civilian = await SpawnCivilianAsync(ctx);
            await RunAssignedAsync(ctx, civilian, () =>
            {
                SetPhenoType((SWLOR.NWN.API.NWScript.Enum.PhenoType)2, civilian);
                var outfit = GetItemInSlot(InventorySlot.Chest, civilian);
                var dress = GetCivilianDress(civilian);
                var layer = TintMapLayerType.Cloth1;
                var channel = AppearanceArmorColor.Cloth1;
                var index = ArmorColorIndexCalculator.CalculatePerPart(AppearanceArmor.Robe, channel);
                var marker = ArmorColorIndexCalculator.GetPerPartOverrideVariableName(AppearanceArmor.Robe, channel);
                var color = Enumerable.Range(1, TintMapMaterialRegistryService.PaletteColorCount - 1)
                    .Select(colorId => TintMapPaletteColors.GetColor(layer, colorId))
                    .First(candidate => TintMapPaletteColors.GetClosestColorId(layer, candidate) is not (0 or 56 or 77 or 89));
                var projected = TintMapPaletteColors.GetClosestColorId(layer, color);
                ctx.Assert(projected != 77 && projected != 89, "The custom row must differ from both external presets.");

                SetLocalInt(outfit, marker, 1);
                ItemPlugin.SetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index, 77, false);
                TintMapItemColor.SetColor(civilian, dress, layer, color);
                ctx.AssertEqual(77, TintMapColorResolverService.GetStandardColorId(civilian, dress, layer), "Explicit per-part baseline");
                // A native preset writer can change the armor while the persisted custom tint
                // remains active. The next refresh must remember that new authored baseline.
                ItemPlugin.SetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index, 89, false);
                ctx.AssertEqual(89, TintMapColorResolverService.GetStandardColorId(civilian, dress, layer), "External preset before refresh");
                TintMapApply.ApplyCurrentColors(civilian);
                ctx.AssertEqual(projected, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index),
                    "The active custom tint remains projected after an external preset edit");
                TintMapItemColor.ResetColor(civilian, dress, layer);
                ctx.AssertEqual(89, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index),
                    "Reset preserves the newer external per-part preset");
                AssertProjectionCleared(ctx, outfit, index);

                foreach (var rawInherited in new[] { 255, 0 })
                {
                    DeleteLocalInt(outfit, marker);
                    ItemPlugin.SetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index, rawInherited, false);
                    TintMapItemColor.SetColor(civilian, dress, layer, color);
                    ItemPlugin.SetItemAppearance(outfit, ItemAppearanceType.ArmorColor, (int)channel, 56, false);
                    TintMapApply.ApplyCurrentColors(civilian);
                    ctx.AssertEqual(56, TintMapColorResolverService.GetStandardColorId(civilian, dress, layer),
                        $"Raw {rawInherited} inheritance must read a later global preset edit");
                    TintMapItemColor.ResetColor(civilian, dress, layer);
                    ctx.AssertEqual(255, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index),
                        $"Reset must restore native inheritance from raw {rawInherited}");
                    ctx.AssertEqual(56, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, (int)channel),
                        "Reset must not replace an externally edited global dye");
                    AssertProjectionCleared(ctx, outfit, index);
                }

                SetLocalInt(outfit, marker, 1);
                ItemPlugin.SetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index, 0, false);
                TintMapItemColor.SetColor(civilian, dress, layer, color);
                TintMapItemColor.ResetColor(civilian, dress, layer);
                ctx.AssertEqual(0, GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, index),
                    "An explicitly selected per-part palette zero must remain zero");
                ctx.AssertEqual(0, TintMapColorResolverService.GetStandardColorId(civilian, dress, layer),
                    "The explicit zero marker must survive projection and reset");
                AssertProjectionCleared(ctx, outfit, index);
            });
            ctx.SetResultDetail("Native field tests preserved explicit per-part edits 77→89, raw255 and legacy raw0 global inheritance, later global dye56, and explicitly selected palette0 through custom edit/reset. No client renderer is attached.");
        }

        private static TintMapMaterialSelection GetCivilianDress(uint civilian) =>
            TintMapModelResolver.GetCurrentSelections(civilian)
                .Single(selection => selection.Material.Resref.Equals("pfh0_robe187", StringComparison.OrdinalIgnoreCase));

        private static int[] ReadArmorColors(uint item) => Enumerable.Range(0, 120)
            .Select(channel => GetItemAppearance(item, ItemAppearanceType.ArmorColor, channel)).ToArray();

        private static void AssertProjectionCleared(EngineTestContext ctx, uint target, int channel)
        {
            ctx.AssertEqual(0, GetLocalInt(target, TintMapNativePaletteProjection.BaselineName(channel)),
                $"Projection baseline {channel} must be absent");
            ctx.AssertEqual(0, GetLocalInt(target, TintMapNativePaletteProjection.LastAppliedName(channel)),
                $"Projection last-applied {channel} must be absent");
        }

        private static async Task RunAssignedAsync(EngineTestContext ctx, uint creature, Action action)
        {
            // NWNX schedules AssignCommand on the AI event queue; it does not invoke the closure
            // inline. Read/assert inside that closure and wait for its completion, otherwise an
            // empty table observed before the assignment runs looks like a failed native setter.
            var completed = false;
            Exception failure = null;
            AssignCommand(creature, () =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    // ClosureManager logs and swallows uncaught closure exceptions. Bring them
                    // back to the test task so a native assertion failure cannot silently pass.
                    failure = exception;
                }
                finally
                {
                    completed = true;
                }
            });
            await ctx.WaitUntilAsync(() => completed, 5f, "the assigned native tint refresh to finish");
            if (failure != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private static async Task<uint> SpawnCivilianAsync(EngineTestContext ctx)
        {
            // This is the same authored female/head121/robe187 combination as the OOC NPC.
            // Its blueprint already equips farmer_outfit002, preserving actual authored colors.
            var civilian = ctx.SpawnCreature("civilian");
            await ctx.WaitUntilAsync(
                () => GetIsObjectValid(GetItemInSlot(InventorySlot.Chest, civilian)),
                10f,
                "the civilian's authored outfit to be equipped");
            await ctx.WaitFrameAsync();

            var outfit = GetItemInSlot(InventorySlot.Chest, civilian);
            ctx.AssertEqual("farmer_outfit002", GetResRef(outfit), "Civilian outfit blueprint");
            ctx.AssertEqual(31, GetColor(civilian, ColorChannel.Hair), "Authored civilian hair palette index");
            ctx.AssertEqual(2, GetColor(civilian, ColorChannel.Skin), "Authored civilian skin palette index");
            ctx.AssertEqual(174,
                GetItemAppearance(outfit, ItemAppearanceType.ArmorColor, (int)AppearanceArmorColor.Cloth1),
                "Authored outfit cloth1 palette index");
            return civilian;
        }

        private static List<NativeTintRow> AssertAuthoredRows(EngineTestContext ctx, uint civilian)
        {
            var rows = ReadNativeRows(ctx, civilian);
            AssertNoResetRecords(ctx, rows);
            var duplicates = rows.GroupBy(row => (row.Material, row.Parameter))
                .Where(group => group.Count() != 1)
                .Select(group => $"{group.Key.Material}/{group.Key.Parameter} ({group.Count()})")
                .ToArray();
            ctx.Assert(duplicates.Length == 0, $"Native material parameters must have unique keys: {string.Join(", ", duplicates)}.");

            var expected = new Dictionary<(string Material, string Parameter), float>();
            var selections = TintMapModelResolver.GetCurrentSelections(civilian);
            foreach (var selection in selections)
            {
                foreach (var layer in selection.Material.Layers)
                {
                    var definition = TintMapMaterialRegistryService.GetLayer(layer);
                    var material = selection.Material.Resref.ToLowerInvariant();
                    var paletteId = TintMapColorResolverService.GetStandardColorId(civilian, selection, layer);
                    var uniform = definition.UniformName.ToLowerInvariant();
                    var coordinate = (definition.PaletteBaseRow + paletteId + 0.5f) / 2048f;
                    expected[(material, uniform)] = coordinate;
                    // Semantic colors also have named attachment records so replacements
                    // receive the same dye after the client's wildcard update.
                    if (TintMapVariable.IsCreatureColorLayer(layer))
                        expected[(string.Empty, uniform)] = coordinate;
                }
            }

            ctx.Assert(expected.Count > 4, "The live tint registry must resolve clothing as well as creature color layers.");
            ctx.AssertEqual(expected.Count, rows.Count, "Complete native material parameter count (including obsolete parameters)");
            foreach (var (key, coordinate) in expected)
                AssertNativeRow(ctx, rows, key.Material, key.Parameter, coordinate);

            // Independent values for the reported regression: using only production palette
            // resolution as the oracle could allow the same wrong default to pass both sides.
            AssertNativeRow(ctx, rows, string.Empty, "rowhair", (176f + 31f + 0.5f) / 2048f);
            AssertNativeRow(ctx, rows, string.Empty, "rowskin", (2f + 0.5f) / 2048f);
            AssertNativeRow(ctx, rows, "pfh0_robe187", "rowcloth1", (704f + 174f + 0.5f) / 2048f);
            AssertNativeRow(ctx, rows, "pfh0_robe187", "rowcloth2", (704f + 3f + 0.5f) / 2048f);
            return rows;
        }

        private static void AssertNoResetRecords(EngineTestContext ctx, IReadOnlyList<NativeTintRow> rows)
        {
            var resetRecords = rows.Where(row => row.Type == 0)
                .Select(row => $"{row.Material}/{row.Parameter}")
                .ToArray();
            ctx.Assert(resetRecords.Length == 0,
                $"Native type-zero records reset every client material parameter and must not remain among tint rows: {string.Join(", ", resetRecords)}.");
        }

        private static void AssertNativeRow(
            EngineTestContext ctx,
            IReadOnlyList<NativeTintRow> rows,
            string material,
            string parameter,
            float expected)
        {
            var matches = rows.Where(row => row.Material == material && row.Parameter == parameter).ToArray();
            ctx.AssertEqual(1, matches.Length, $"Native row {material}/{parameter} entry count");
            ctx.AssertEqual(2, matches[0].Type, $"Native row {material}/{parameter} float transport type");
            ctx.Assert(Math.Abs(expected - matches[0].Value) < 0.0000001f,
                $"Native row {material}/{parameter}: expected {expected:R}, got {matches[0].Value:R}.");
        }

        internal static void AssertNativeRgb(EngineTestContext ctx, uint creature, string material, TintMapLayerType layer, TintMapColor color)
        {
            var rows = ReadNativeRows(ctx, creature);
            AssertNoResetRecords(ctx, rows);
            var uniform = TintMapMaterialRegistryService.GetLayer(layer).UniformName.ToLowerInvariant();
            var matches = rows.Where(row => row.Material == material.ToLowerInvariant() && row.Parameter == uniform).ToArray();
            ctx.AssertEqual(1, matches.Length, "One atomic RGB scalar for " + material + "/" + uniform);
            ctx.AssertEqual(TintMapShaderColor.Encode(color), matches[0].Value, "All RGB bits survive native material storage");
        }

        private static List<NativeTintRow> ReadNativeRows(EngineTestContext ctx, uint civilian)
        {
            var nativeObject = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(civilian)?.AsNWSObject();
            ctx.Assert(nativeObject != null, "The tint target must have a native object.");
            var parameters = nativeObject.m_lMaterialShaderParameters;
            var rows = new List<NativeTintRow>(parameters.Count);
            for (var index = 0; index < parameters.Count; index++)
            {
                var parameter = parameters[index];
                rows.Add(new NativeTintRow(
                    ReadNativeName(parameter.m_sMaterialName),
                    ReadNativeName(parameter.m_sParamName),
                    parameter.m_nType,
                    parameter.m_fValue1));
            }
            return rows;
        }

        private static string ReadNativeName(NativeArray<byte> bytes)
        {
            var result = new StringBuilder();
            for (var index = 0; index < bytes.Length && bytes[index] != 0; index++)
                result.Append((char)bytes[index]);
            return result.ToString().ToLowerInvariant();
        }
    }
}
