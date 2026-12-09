using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Companions
{
    public class TintMapMaterialRegistryService : ITintMapMaterialRegistryService
    {
        public const int PaletteColorCount = 176;
        public const int PaletteTextureHeight = 2048;
        public const int CustomColorReferenceIntensity = 128;

        // Built once and never written again, so it needs no service and the toolset reads it without a container.
        // The material tables read from the 2DAs are runtime state and live in TintMapState.
        private static readonly FrozenDictionary<TintMapLayerType, TintMapLayerDefinition> LayerDefinitions =
            new Dictionary<TintMapLayerType, TintMapLayerDefinition>
        {
            { TintMapLayerType.Skin, new TintMapLayerDefinition("Skin", "rowSkin", "tintSkin", "useCustomSkin", "gui_pal_skin", 0) },
            { TintMapLayerType.Hair, new TintMapLayerDefinition("Hair", "rowHair", "tintHair", "useCustomHair", "gui_pal_hair01", 176) },
            { TintMapLayerType.Metal1, new TintMapLayerDefinition("Metal 1", "rowMetal1", "tintMetal1", "useCustomMetal1", "gui_pal_armor01", 352) },
            { TintMapLayerType.Metal2, new TintMapLayerDefinition("Metal 2", "rowMetal2", "tintMetal2", "useCustomMetal2", "gui_pal_armor01", 528) },
            { TintMapLayerType.Cloth1, new TintMapLayerDefinition("Cloth 1", "rowCloth1", "tintCloth1", "useCustomCloth1", "gui_pal_tattoo", 704) },
            { TintMapLayerType.Cloth2, new TintMapLayerDefinition("Cloth 2", "rowCloth2", "tintCloth2", "useCustomCloth2", "gui_pal_tattoo", 704) },
            { TintMapLayerType.Leather1, new TintMapLayerDefinition("Leather 1", "rowLeath1", "tintLeath1", "useCustomLeath1", "gui_pal_tattoo", 880) },
            { TintMapLayerType.Leather2, new TintMapLayerDefinition("Leather 2", "rowLeath2", "tintLeath2", "useCustomLeath2", "gui_pal_tattoo", 880) },
            { TintMapLayerType.Tattoo1, new TintMapLayerDefinition("Tattoo 1", "rowTat1", "tintTat1", "useCustomTat1", "gui_pal_tattoo", 1056) },
            { TintMapLayerType.Tattoo2, new TintMapLayerDefinition("Tattoo 2", "rowTat2", "tintTat2", "useCustomTat2", "gui_pal_tattoo", 1056) }
        }.ToFrozenDictionary();


        private readonly ITintMapStateService _tintMapState;

        public TintMapMaterialRegistryService(ITintMapStateService tintMapState)
        {
            _tintMapState = tintMapState;
        }

        public IReadOnlyList<TintMapMaterialDefinition> GetMaterials(string modelResref) =>
            _tintMapState.GetMaterials(modelResref);

        public bool AreEquipmentMaterialSlotsEquivalent(
            string sourceMaterialResref,
            string destinationModelResref,
            string destinationMaterialResref,
            TintMapLayerType layer)
        {
            return _tintMapState.AreEquipmentMaterialSlotsEquivalent(
                sourceMaterialResref,
                destinationModelResref,
                destinationMaterialResref,
                layer);
        }

        public IReadOnlyList<string> GetEquivalentEquipmentMaterialResrefs(
            string sourceModelResref,
            string sourceMaterialResref,
            TintMapLayerType layer)
        {
            return _tintMapState.GetEquivalentEquipmentMaterialResrefs(
                sourceModelResref,
                sourceMaterialResref,
                layer);
        }

        public bool IsEquipmentMaterialExclusiveToArmorPart(
            string materialResref,
            TintMapLayerType layer,
            SWLOR.NWN.API.NWScript.Enum.Item.AppearanceArmor armorPart)
        {
            return _tintMapState.IsEquipmentMaterialExclusiveToArmorPart(
                materialResref,
                layer,
                armorPart);
        }

        public static TintMapLayerDefinition GetLayer(TintMapLayerType layer)
        {
            if (!LayerDefinitions.TryGetValue(layer, out var definition))
                throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown tint map layer.");

            return definition;
        }

        public static float GetPaletteCoordinate(TintMapLayerType layer, int colorId)
        {
            if (colorId < 0 || colorId >= PaletteColorCount)
                throw new ArgumentOutOfRangeException(nameof(colorId));

            var definition = GetLayer(layer);
            return (definition.PaletteBaseRow + colorId + 0.5f) / PaletteTextureHeight;
        }

    }
}
