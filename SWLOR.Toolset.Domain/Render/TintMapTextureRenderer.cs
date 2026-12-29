using System.Runtime.CompilerServices;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using Nwn.Preview.Dds;
using Nwn.Formats.Mtr;
using Nwn.Formats.TwoDa;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.Toolset.Domain.GameData.Resources;

namespace SWLOR.Toolset.Domain.Render
{
    /// <summary>
    /// Applies the tint-map material shader's color step on the CPU for thumbnails. Lighting,
    /// normals, and specularity remain the thumbnail renderer's responsibility.
    /// </summary>
    public static class TintMapTextureRenderer
    {
        private const string TintShader = "fs_plt_tinter";
        private const string NormalMappedTintShader = "fs_plt_tinter_nm";
        private const string HairTintShader = "fs_plt_hair_nm";
        private const string CloakTintShader = "fs_cloaktint";
        private const string AuthoredMaskTintShader = "fs_rv_kotor223";
        private const int MaxCachedCloakTiles = 32;
        private static readonly ConditionalWeakTable<ResourceIndex, CloakTileCache> CloakTiles = new();

        public static bool IsTintMapMaterial(MtrDocument? material)
        {
            return material != null &&
                   (HasAuthoredMask(material) ||
                    material.RawShaderBindings.Values.Any(shader =>
                       shader?.Equals(TintShader, StringComparison.OrdinalIgnoreCase) == true ||
                       shader?.Equals(NormalMappedTintShader, StringComparison.OrdinalIgnoreCase) == true ||
                       shader?.Equals(CloakTintShader, StringComparison.OrdinalIgnoreCase) == true ||
                       shader?.Equals(HairTintShader, StringComparison.OrdinalIgnoreCase) == true));
        }

        /// <summary>
        /// The one color a layer is drawn with: a custom RGB stored value, or else a palette index.
        /// Selections that return the same value draw the same pixels.
        /// </summary>
        public static int SelectDrawnColor(
            int savedValue,
            IReadOnlyDictionary<int, int>? layerColorIndices,
            int layerValue)
        {
            if (TintMapColor.TryFromStoredValue(savedValue, out _))
                return savedValue;

            var paletteIndex = savedValue > 0 && savedValue <= TintMapMaterialRegistry.PaletteColorCount
                ? savedValue - 1
                : layerColorIndices != null && layerColorIndices.TryGetValue(layerValue, out var standardIndex)
                    ? standardIndex
                    : 0;
            return Math.Clamp(paletteIndex, 0, TintMapMaterialRegistry.PaletteColorCount - 1);
        }

        /// <summary>
        /// Whether only Cloth 1 takes dyes and every other layer shows the texture0 artwork
        /// (helmet 223's hood and mask).
        /// </summary>
        public static bool HasAuthoredMask(MtrDocument? material)
        {
            return material != null &&
                   material.RawShaderBindings.Values.Any(shader =>
                       shader?.Equals(AuthoredMaskTintShader, StringComparison.OrdinalIgnoreCase) == true);
        }

        public static TextureImage? LoadTintMap(ResourceIndex resourceIndex, MtrDocument material, string? textureName = null)
        {
            if (!material.RawShaderBindings.Values.Any(shader =>
                    shader?.Equals(CloakTintShader, StringComparison.OrdinalIgnoreCase) == true))
            {
                var mapName = MaterialResolver.GetTexture(material, 7);
                return string.IsNullOrWhiteSpace(mapName)
                    ? null
                    : TextureLoader.Load(resourceIndex, mapName, standardDdsRowOrder: DdsStoredRowOrder.BottomUp);
            }

            // Composed cloak bitmaps carry cloakmodel.TEXTURE while geometry/materials are shared.
            if (textureName == null || !int.TryParse(textureName.Split('_').Last(), out var texture) ||
                !resourceIndex.TryLookup(new ResourceIdentity("cloaktint", ResourceIdentity.TypeFromExtension("2da")), out var handle))
                return null;
            var table = TwoDaReader.Read(handle.GetBytes(), TwoDaReadOptions.EngineCompatible);
            if (texture < 0 || texture >= table.Rows.Count || !int.TryParse(table.GetValue(texture, "INDEX"), out var index) || index < 0 || index >= 128)
                return null;
            var atlasName = MaterialResolver.GetTexture(material, 6 + index / 32);
            if (string.IsNullOrWhiteSpace(atlasName))
                return null;
            var tiles = CloakTiles.GetValue(resourceIndex, resources =>
            {
                var cache = new CloakTileCache(MaxCachedCloakTiles);
                resources.ResourcesReloaded += cache.Clear;
                return cache;
            });
            return tiles.GetOrLoad(atlasName + "|" + index, () => LoadCloakTile(resourceIndex, atlasName, index));
        }

        private static TextureImage? LoadCloakTile(ResourceIndex resourceIndex, string atlasName, int index)
        {
            var atlas = TextureLoader.Load(resourceIndex, atlasName, standardDdsRowOrder: DdsStoredRowOrder.BottomUp);
            if (atlas == null || atlas.Width != 2048 || atlas.Height != 4096)
                return null;
            var pixels = new byte[512 * 512 * 4];
            var x = index % 4 * 512;
            // TextureLoader presents DDS rows top-first; shader atlas indices start at the bottom.
            var y = (7 - index % 32 / 4) * 512;
            for (var row = 0; row < 512; row++)
                Array.Copy(atlas.Pixels, ((y + row) * atlas.Width + x) * 4, pixels, row * 512 * 4, 512 * 4);
            return new TextureImage { Width = 512, Height = 512, Pixels = pixels, SourceFormat = atlas.SourceFormat };
        }

        public static TextureImage? Render(
            ResourceIndex resourceIndex,
            string materialName,
            MtrDocument material,
            IReadOnlyDictionary<int, int>? layerColorIndices,
            IReadOnlyDictionary<string, int>? overrides,
            AppearanceArmor armorPart = AppearanceArmor.Invalid,
            string? textureName = null,
            bool keepReflectionCoverage = false)
        {
            if (!IsTintMapMaterial(material))
                return null;

            var tintMapName = MaterialResolver.GetTexture(material, 7);
            var paletteName = MaterialResolver.GetTexture(material, 10);
            if (string.IsNullOrWhiteSpace(tintMapName) || string.IsNullOrWhiteSpace(paletteName))
                return null;

            var tintMap = LoadTintMap(resourceIndex, material, textureName);
            var palette = TextureLoader.Load(resourceIndex, paletteName);
            if (tintMap == null || palette == null || palette.Width <= 0 || palette.Height <= 0)
                return null;

            var alphaSource = MaterialResolver.GetAlphaSource(material);
            var alphaTexture = alphaSource is { } source
                ? TextureLoader.Load(
                    resourceIndex,
                    source.TextureName,
                    standardDdsRowOrder: DdsStoredRowOrder.BottomUp)
                : null;

            TextureImage? artwork = null;
            if (HasAuthoredMask(material))
            {
                var artworkName = MaterialResolver.GetTexture(material, 0);
                artwork = string.IsNullOrWhiteSpace(artworkName)
                    ? null
                    : TextureLoader.Load(resourceIndex, artworkName);
                if (artwork == null || artwork.Width <= 0 || artwork.Height <= 0)
                    return null;
            }

            // The color selection depends only on the layer, so resolve each layer once rather than
            // repeating the nearest-swatch search and custom shading for every pixel.
            // Each layer reads one row of RGBA shades: its palette row, or the custom color's shading of it.
            var layerRows = new (byte[] Pixels, int Start)[10];
            for (var layerValue = 0; layerValue < layerRows.Length; layerValue++)
            {
                var tintLayer = (TintMapLayerType)layerValue;
                var savedValue = TintMapOverrides.GetMaterialColor(
                    overrides,
                    materialName,
                    tintLayer,
                    armorPart);

                var drawnColor = SelectDrawnColor(savedValue, layerColorIndices, layerValue);
                var isCustom = TintMapColor.TryFromStoredValue(drawnColor, out var customColor);
                var paletteIndex = isCustom
                    // Custom RGB is shaded with its nearest palette swatch's row, like the tint shaders.
                    ? TintMapPaletteColors.GetClosestColorId(tintLayer, customColor)
                    : drawnColor;
                paletteIndex = Math.Clamp(paletteIndex, 0, TintMapMaterialRegistry.PaletteColorCount - 1);
                var definition = TintMapMaterialRegistry.GetLayer(tintLayer);
                var imageRow = PaletteImageRow(palette, definition.PaletteBaseRow + paletteIndex);
                // Custom RGB takes the tint shaders' shading of its swatch's row (TintRgbShading).
                layerRows[layerValue] = isCustom
                    ? (TintRgbShading.ShadeRow(
                        customColor,
                        palette,
                        imageRow,
                        PaletteImageRow(palette, definition.PaletteBaseRow)), 0)
                    : (palette.Pixels, imageRow * palette.Width * 4);
            }

            var output = new byte[checked(tintMap.Width * tintMap.Height * 4)];
            for (var pixel = 0; pixel < tintMap.Width * tintMap.Height; pixel++)
            {
                var offset = pixel * 4;
                var shade = tintMap.Pixels[offset];
                var layer = (TintMapLayerType)Math.Clamp(
                    tintMap.Pixels[offset + 1] * 10 / byte.MaxValue,
                    0,
                    9);
                var (row, rowStart) = layerRows[(int)layer];
                var sourceOffset = rowStart + shade * (palette.Width - 1) / 255 * 4;
                if (artwork != null && layer != TintMapLayerType.Cloth1)
                {
                    row = artwork.Pixels;
                    sourceOffset = (pixel / tintMap.Width * artwork.Height / tintMap.Height * artwork.Width +
                                    pixel % tintMap.Width * artwork.Width / tintMap.Width) * 4;
                }
                output[offset] = row[sourceOffset];
                output[offset + 1] = row[sourceOffset + 1];
                output[offset + 2] = row[sourceOffset + 2];
                output[offset + 3] = SampleAlpha(
                    alphaTexture,
                    alphaSource,
                    pixel % tintMap.Width,
                    pixel / tintMap.Width,
                    tintMap.Width,
                    tintMap.Height);
                // An authored mask reflects by its artwork's alpha, which no other preview reads.
                if (keepReflectionCoverage && row == artwork?.Pixels)
                    output[offset + 3] = row[sourceOffset + 3];
            }

            return new TextureImage
            {
                Width = tintMap.Width,
                Height = tintMap.Height,
                Pixels = output,
                SourceFormat = tintMap.SourceFormat,
                AlphaCutoff = alphaSource?.ByteCutoff ?? TextureImage.DefaultAlphaCutoff
            };
        }

        /// <summary>
        /// Tint palette coordinates are authored from the bottom of the texture because NWN shaders
        /// use OpenGL texture coordinates. TextureLoader exposes decoded images top-first, so convert
        /// the shader row before indexing the CPU image.
        /// </summary>
        internal static int PaletteImageRow(TextureImage palette, int shaderRow) =>
            palette.Height - 1 - Math.Clamp(shaderRow, 0, palette.Height - 1);

        private static byte SampleAlpha(
            TextureImage? texture,
            MtrAlphaSource? source,
            int x,
            int y,
            int targetWidth,
            int targetHeight)
        {
            if (texture == null || source == null || texture.Width <= 0 || texture.Height <= 0)
                return 255;

            var sourceX = Math.Clamp(x * texture.Width / Math.Max(targetWidth, 1), 0, texture.Width - 1);
            var sourceY = Math.Clamp(y * texture.Height / Math.Max(targetHeight, 1), 0, texture.Height - 1);
            var offset = (sourceY * texture.Width + sourceX) * 4;
            return texture.Pixels[offset + (source.Value.UsesRedChannel ? 0 : 3)];
        }
    }
}
