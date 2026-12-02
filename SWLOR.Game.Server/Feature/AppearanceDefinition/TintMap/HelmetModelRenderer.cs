using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NWN.Native.API;
using SWLOR.NWN.API.NWScript.Enum;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using ObjectVisualTransform = SWLOR.NWN.API.NWScript.Enum.ObjectVisualTransform;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap
{
    public static class HelmetModelRenderer
    {
        /// <summary>
        /// Each tintable helmet helm_NNN is also published as head (HeadBase + NNN).
        /// The range is reserved: authored heads stay below it.
        /// </summary>
        public const ushort HeadBase = 1000;
        private const string HelmetPrefix = "helm_";

        /// <summary>
        /// Marks a helmet whose native hidden flag was set only because it renders through
        /// the head. The owner still shows it; this flag is not the player's choice.
        /// </summary>
        private const string RenderHeadHiddenVariable = "HELMET_RENDER_HEAD_HIDDEN";

        /// <summary>
        /// Returns the render head for a worn, visible helmet on a parts-based body, or the
        /// canonical head otherwise. Only tintable helmets reach this as worn-helmet selections,
        /// so every helmet that resolves here has generated head geometry.
        /// </summary>
        public static ushort ResolveHead(string model, ushort originalHead, bool visible, bool partsAppearance)
        {
            if (!visible || !partsAppearance || model == null ||
                model.Length != HelmetPrefix.Length + 3 ||
                !model.StartsWith(HelmetPrefix, StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(model.AsSpan(HelmetPrefix.Length), out var id) || id < 1)
                return originalHead;

            return (ushort)(HeadBase + id);
        }

        public static bool IsRenderedHead(ushort head) => head > HeadBase && head < HeadBase + 1000;

        /// <summary>
        /// Whether the owner shows this helmet. Use this instead of GetHiddenWhenEquipped,
        /// which is also set while the helmet renders through the head.
        /// </summary>
        public static bool IsShownByOwner(uint helmet) =>
            GetHiddenWhenEquipped(helmet) == 0 || GetLocalInt(helmet, RenderHeadHiddenVariable) != 0;

        /// <summary>
        /// Applies the owner's show/hide choice. Every writer of a helmet's hidden flag other
        /// than the render-head projection must go through here.
        /// </summary>
        public static void SetShownByOwner(uint helmet, bool shown)
        {
            DeleteLocalInt(helmet, RenderHeadHiddenVariable);
            SetHiddenWhenEquipped(helmet, !shown);
        }

        /// <summary>
        /// Restores the native flag of a helmet that leaves the head slot while it renders
        /// through the head.
        /// </summary>
        public static void Release(uint helmet)
        {
            if (GetLocalInt(helmet, RenderHeadHiddenVariable) == 0)
                return;
            DeleteLocalInt(helmet, RenderHeadHiddenVariable);
            SetHiddenWhenEquipped(helmet, false);
        }

        /// <summary>
        /// The phenotype-0 head resource the client loads for a render head. Missing phenotypes
        /// fall back to 0 (phenotype.2da DefaultPhenoType), but head models never fall back across
        /// race or gender, so a missing resource would render the wearer headless.
        /// </summary>
        public static string GetHeadModel(char gender, string race, ushort head) =>
            $"p{gender}{race.ToLowerInvariant()}0_head{head}";

        /// <summary>
        /// Exact RGB on a worn helmet needs its generated head for the wearer's race and gender.
        /// Other wearers keep the native helmet attachment, which supports preset colors only.
        /// </summary>
        public static bool SupportsRgb(TintMapMaterialSelection selection) =>
            !selection.IsWornHelmet || HasRenderHead(selection.CreaturePaletteSource, selection.ModelResref);

        private static bool HasRenderHead(uint creature, string helmetModel)
        {
            var head = ResolveHead(helmetModel, 0, true, true);
            if (head == 0)
                return false;

            var appearance = (int)GetAppearanceType(creature);
            if (!Get2DAString("appearance", "MODELTYPE", appearance).StartsWith("P", StringComparison.OrdinalIgnoreCase))
                return false;

            var race = Get2DAString("appearance", "RACE", appearance);
            if (string.IsNullOrWhiteSpace(race) || race.Length != 1)
                return false;

            var gender = GetGender(creature) == Gender.Female ? 'f' : 'm';
            return ModelResource.Exists(GetHeadModel(gender, race, head));
        }

        /// <summary>
        /// Whether Apply renders the worn helmet through the head rather than as the native
        /// helmet attachment.
        /// </summary>
        public static bool RendersThroughHead(uint creature, IReadOnlyList<TintMapMaterialSelection> selections)
        {
            var helmet = selections.FirstOrDefault(selection => selection.IsWornHelmet);
            return helmet != null && IsShownByOwner(helmet.PaletteSource) &&
                   HasRenderHead(creature, helmet.ModelResref);
        }

        public static void Apply(uint creature, IReadOnlyList<TintMapMaterialSelection> selections)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var nativeCreature = server.GetCreatureByGameObjectID(creature);
            if (nativeCreature?.m_pStats == null)
                return;

            var helmet = selections.FirstOrDefault(selection => selection.IsWornHelmet);
            var visible = RendersThroughHead(creature, selections);
            var parts = Get2DAString("appearance", "MODELTYPE", (int)GetAppearanceType(creature))
                .StartsWith("P", StringComparison.OrdinalIgnoreCase);
            var originalHead = nativeCreature.m_pStats.m_nHeadVariation;
            var head = ResolveHead(helmet?.ModelResref, originalHead, visible, parts);
            var appearance = nativeCreature.m_cAppearance;
            if (head == originalHead)
            {
                var worn = GetItemInSlot(InventorySlot.Head, creature);
                RestoreHeadScale(creature, worn);
                Release(worn);
                // Leave unsupported appearances entirely native. Restore only an appearance
                // that we previously projected; this also honors the native hidden-item flag.
                if (!IsRenderedHead(appearance.m_nHeadVariation))
                    return;
                nativeCreature.UpdateAppearanceForEquippedItems();
                appearance.m_nHeadVariation = originalHead;
                server.SetForceUpdate();
                return;
            }

            // The native helmet slot scales the helmet per species and gender; a head does not.
            ProjectHeadScale(creature, helmet.PaletteSource);

            // Full creature updates send the worn helmet from the inventory unless the item is
            // natively hidden, and the client never replays material rows onto that attachment.
            // Hiding it natively also keeps it out of the owner's own view and the native
            // equipment refresh.
            if (GetHiddenWhenEquipped(helmet.PaletteSource) == 0)
            {
                SetLocalInt(helmet.PaletteSource, RenderHeadHiddenVariable, 1);
                SetHiddenWhenEquipped(helmet.PaletteSource, true);
            }
            if (appearance.m_nHeadVariation == head && appearance.m_oidHeadItem == OBJECT_INVALID)
                return;

            // The client skips its separate helmet when replaying creature material rows.
            // Render the same compiled geometry as its head instead. Stats, the equipped item
            // and dyes stay native.
            appearance.m_nHeadVariation = head;
            appearance.m_oidHeadItem = OBJECT_INVALID;
            server.SetForceUpdate();
        }

        /// <summary>
        /// The creature's own head scale (for example a player's chosen head size). While a
        /// helmet renders through the head, the applied head transform also carries the
        /// helmet scale, so callers must read and write head size through these methods.
        /// </summary>
        public static float GetHeadScale(uint creature)
        {
            var baseScale = GetLocalFloat(creature, BaseHeadScaleVariable);
            if (baseScale > 0f)
                return baseScale;

            return GetRenderedHeadScale(creature);
        }

        public static void SetHeadScale(uint creature, float scale)
        {
            if (GetLocalFloat(creature, BaseHeadScaleVariable) > 0f && scale > 0f)
            {
                SetLocalFloat(creature, BaseHeadScaleVariable, scale);
                ProjectHeadScale(creature, OBJECT_INVALID);
                return;
            }

            SetObjectVisualTransform(creature, ObjectVisualTransform.Scale, scale,
                nScope: ObjectVisualTransformDataScopeType.CreatureHead);
        }

        /// <summary>
        /// The creature's own head scale while a helmet renders through its head. The head transform is saved
        /// with the creature (character files, the DM Creature Manager, copies), so the base travels with it
        /// as a local: a saved or copied creature would otherwise read its projected head as its own head size
        /// and multiply it by the helmet scale again on every spawn, until the head is huge or tiny.
        /// </summary>
        private const string BaseHeadScaleVariable = "HELMET_RENDER_BASE_HEAD_SCALE";

        private static float GetRenderedHeadScale(uint creature)
        {
            var scale = GetObjectVisualTransform(creature, ObjectVisualTransform.Scale,
                nScope: ObjectVisualTransformDataScopeType.CreatureHead);
            return scale <= 0f ? 1f : scale;
        }

        private static void ProjectHeadScale(uint creature, uint helmet)
        {
            var helmetScale = GetHelmetScale(creature);
            var baseScale = GetLocalFloat(creature, BaseHeadScaleVariable);
            if (baseScale <= 0f)
            {
                baseScale = GetRenderedHeadScale(creature);
                if (GetLocalInt(helmet, RenderHeadHiddenVariable) != 0)
                    baseScale = RecoverSavedHeadScale(baseScale, helmetScale);
                SetLocalFloat(creature, BaseHeadScaleVariable, baseScale);
            }

            var rendered = baseScale * helmetScale;
            var current = GetObjectVisualTransform(creature, ObjectVisualTransform.Scale,
                nScope: ObjectVisualTransformDataScopeType.CreatureHead);
            if (Math.Abs(current - rendered) > 0.0001f)
                SetObjectVisualTransform(creature, ObjectVisualTransform.Scale, rendered,
                    nScope: ObjectVisualTransformDataScopeType.CreatureHead);
        }

        private static void RestoreHeadScale(uint creature, uint helmet)
        {
            var baseScale = GetLocalFloat(creature, BaseHeadScaleVariable);
            if (baseScale <= 0f)
            {
                if (GetLocalInt(helmet, RenderHeadHiddenVariable) == 0)
                    return;
                baseScale = RecoverSavedHeadScale(GetRenderedHeadScale(creature), GetHelmetScale(creature));
            }

            DeleteLocalFloat(creature, BaseHeadScaleVariable);
            SetObjectVisualTransform(creature, ObjectVisualTransform.Scale, baseScale,
                nScope: ObjectVisualTransformDataScopeType.CreatureHead);
        }

        /// <summary>
        /// The head size of a creature saved while its helmet rendered through the head, before the base head
        /// size was saved with it (its helmet still carries the projection's hidden marker). The saved head
        /// carries the helmet scale once per spawn and save since the helmet was put on; a whole power of the
        /// helmet scale is a default head (every compounded DM creature in the 2026-11-19 production data but
        /// two), and anything else is a chosen head size saved with one helmet scale on it.
        /// </summary>
        public static float RecoverSavedHeadScale(float savedScale, float helmetScale)
        {
            if (savedScale <= 0f || helmetScale <= 0f || Math.Abs(helmetScale - 1f) < 0.0001f)
                return savedScale <= 0f ? 1f : savedScale;

            var power = helmetScale;
            for (var spawns = 1; spawns <= 16; spawns++, power *= helmetScale)
            {
                if (Math.Abs(savedScale / power - 1f) < 0.0005f)
                    return 1f;
            }

            return savedScale / helmetScale;
        }

        /// <summary>appearance.2da HELMET_SCALE_M/F: the native helmet slot's per-species scale.</summary>
        private static float GetHelmetScale(uint creature)
        {
            var column = GetGender(creature) == Gender.Female ? "HELMET_SCALE_F" : "HELMET_SCALE_M";
            var value = Get2DAString("appearance", column, (int)GetAppearanceType(creature));
            return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) && scale > 0f
                ? scale
                : 1f;
        }
    }
}
