using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Representative RGB values sampled from the midtone column of plt_palette.tga.
    /// These keep the custom picker synchronized with the engine's preset palettes.
    /// </summary>
    public static class TintMapPaletteColors
    {
        private static readonly ImmutableArray<byte> Skin = ImmutableArray.Create(Convert.FromBase64String(
            "zp96woxntXpWlWhPe1hFYEU3SDQpMiQczqt7todWfWBGSToqzZB5tWdUeE1ERi4oraObkIN7Zl5aPDg1j6e5b4ydU2VuMTtAwrF8qpBYeWdIRTwqMDM+ISEmDxASAQEBtrd8m5dbcW1IQUAri72caqJ6U3RbMEM1pKSkhYWFYGBgODg4VTsxSCsgVDBTRx9GLjJQHSBAM1BaIThJRF42NVEkXFQ1UEckyMjIAAAA/7UB459igICAAAAA5eXlHBwcmkpSg2dhtYoviINcZJpKbn1nZU2Xbmd9jkiQfmZ/r4lpjYB0TZt7ZX50QFx/YWt5X2c1bG9ZhY6/foKVgHdkgHdke25pbFo83Uc32T4kqCIVcxML/Nd05bI+soApa04ioj5XjzdNaik6VCAtq1tDoEs4hy0mdx8dYIlSWH1IQmIvPVElpqiDjo9gdHY9bG4xU1VCTU47QkAvOjgouJt7podrg15Mb0g5raaGnJJ0eWxVZVdCgnlydGlkV0xIRzo418Wvrpd+h2tMeFo4QkdVO0BOLzRCKC06PleiN02PKTlqIC1UdrS8ZKmsRoeBNHNs0GLHvVO6jDaZcyOEgq7HUomogcO4UKSZjMF9XaNPx76BqJ9Rx6eBqIBRuHNrkExEmmGCczpbx42DkR6IzdLmUFt/5uH4GR4HnKCIMUM6PS9FMTZDUE8kRjEueFo4cmEg"));

        private static readonly ImmutableArray<byte> Hair = ImmutableArray.Create(Convert.FromBase64String(
            "w4Yrq3QgkVwVhk0Mw1Yrq0cgkTUVhicM9OS57tmq58+c38GF2bF3uZBZhV5FUzUm/////v7+7OzssLCweoaaU2aCLj5REx8skV3oMgCjnX7QLxdlXX7oADGjfpHQFy9lXbjoAHajfrPQF1BlcNKlE3VDhcGlIlg9e+hdLqMAj9B+LWUX0ehdk6MAw9B+XWUX6K9do1YA0K9+ZUAX6GpdowQA0IV+ZRoX5eXlAAAA/7QA6baHgICAAAAA5eXlHBwcmkpSg2dhtYoviINcZJpKbn1nZU2Xbmd9jkiQfmZ/r4lpjYB0TZt7ZX50QFx/YWt5X2c1bG9ZhY6/foKVgHdkgHdke25pbFo83Uc32T4kqCIVcxML/Nd05bI+soApa04ioj5XjzdNaik6VCAtq1tDoEs4hy0mdx8dYIlSWH1IQmIvPVElpqiDjo9gdHY9bG4xU1VCTU47QkAvOjgouJt7podrg15Mb0g5raaGnJJ0eWxVZVdCgnlydGlkV0xIRzo418Wvrpd+h2tMeFo4QkdVO0BOLzRCKC06PleiN02PKTlqIC1UdrS8ZKmsRoeBNHNs0GLHvVO6jDaZcyOEgq7HUomogcO4UKSZjMF9XaNPx76BqJ9Rx6eBqIBRuHNrkExEmmGCczpbx42DkR6IzdLmUFt/5uH4GR4HnKCIMUM6PS9FMTZDUE8kRjEueFo4cmEg"));

        private static readonly ImmutableArray<byte> Metal1 = ImmutableArray.Create(Convert.FromBase64String(
            "zc3NbGxsPDs7AAAAysrKpaWlbm5uRUVF/70d/8QIyI0AjmIA5sV1tZg6gmQeRzEA/4kd/4oIyF8AjkEA5qt1tXs6gk0eRyAA/0EdjhQA5od1RwoApUjUUxtzuIrQKQ05XF7AJylmlJXGFBYzVaTGI1ZqkbjJEis1SNRKHHMbitCLDTkNodRIVXMbt9CKDTkNDABSAAAvbGxsbGxsMzMzNDQ0bGxsbGxszc3NAAAA/70d5qt1gICAAAAA////AAAAmkpSg2dhtYoviINcZJpKbn1nZU2Xbmd9jkiQfmZ/r4lpjYB0TZt7ZX50QFx/YWt5X2c1bG9ZhY6/foKVgHdkgHdke25pbFo83Uc32T4kqCIVcxML/Nd05bI+soApa04ioj5XjzdNaik6VCAtq1tDoEs4hy0mdx8dYIlSWH1IQmIvPVElpqiDjo9gdHY9bG4xU1VCTU47QkAvOjgouJt7podrg15Mb0g5raaGnJJ0eWxVZVdCgnlydGlkV0xIRzo418Wvrpd+h2tMeFo4QkdVO0BOLzRCKC06PleiN02PKTlqIC1UdrS8ZKmsRoeBNHNs0GLHvVO6jDaZcyOEgq7HUomogcO4UKSZjMF9XaNPx76BqJ9Rx6eBqIBRuHNrkExEmmGCczpbx42DkR6IzdLmUFt/5uH4GR4HnKCIMUM6PS9FMTZDUE8kRjEueFo4cmEg"));

        // Native modular bodies, helmets and appendages select pal_armor01 for both metal layers.
        private static readonly ImmutableArray<byte> Metal2 = Metal1;

        private static readonly ImmutableArray<byte> Organic = ImmutableArray.Create(Convert.FromBase64String(
            "7NvGyKiFnnVIjGM006yCwpVtmmVJf0s3xbyRs6d7i3lWcl9Dk4R6hHNrYFBMTj47kZVEhYM3a2AjVkkYwcLDfYKFT1VYJSouWGmZKjhiVaLXI22hU9G5I5mEZM1PNJch2MVUoZAi2JNUoWAi12NXoTEkr0uGdB9Qj0ulWB5pdVuhQyxofYKFJSouKjhiI22hI5mENJchoZAioWAioTEkdB9QWB5pQyxo5eXlAAAA/7QA6baHgICAAAAA////AAAAmkpSg2dhtYoviINcZJpKbn1nZU2Xbmd9jkiQfmZ/r4lpjYB0TZt7ZX50QFx/YWt5X2c1bG9ZhY6/foKVgHdkgHdke25pbFo83Uc32T4kqCIVcxML/Nd05bI+soApa04ioj5XjzdNaik6VCAtq1tDoEs4hy0mdx8dYIlSWH1IQmIvPVElpqiDjo9gdHY9bG4xU1VCTU47QkAvOjgouJt7podrg15Mb0g5raaGnJJ0eWxVZVdCgnlydGlkV0xIRzo418Wvrpd+h2tMeFo4QkdVO0BOLzRCKC06PleiN02PKTlqIC1UdrS8ZKmsRoeBNHNs0GLHvVO6jDaZcyOEgq7HUomogcO4UKSZjMF9XaNPx76BqJ9Rx6eBqIBRuHNrkExEmmGCczpbx42DkR6IzdLmUFt/5uH4GR4HnKCIMUM6PS9FMTZDUE8kRjEueFo4cmEg"));

        private static readonly FrozenDictionary<TintMapLayerType, ImmutableArray<byte>> Colors =
            new Dictionary<TintMapLayerType, ImmutableArray<byte>>
            {
                [TintMapLayerType.Skin] = Skin,
                [TintMapLayerType.Hair] = Hair,
                [TintMapLayerType.Metal1] = Metal1,
                [TintMapLayerType.Metal2] = Metal2,
                [TintMapLayerType.Cloth1] = Organic,
                [TintMapLayerType.Cloth2] = Organic,
                [TintMapLayerType.Leather1] = Organic,
                [TintMapLayerType.Leather2] = Organic,
                [TintMapLayerType.Tattoo1] = Organic,
                [TintMapLayerType.Tattoo2] = Organic
            }.ToFrozenDictionary();

        public static TintMapColor GetColor(TintMapLayerType layer, int colorId)
        {
            if (!Colors.TryGetValue(layer, out var colors))
                throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown tint map layer.");
            if (colorId < 0 || colorId >= TintMapMaterialRegistry.PaletteColorCount)
                throw new ArgumentOutOfRangeException(nameof(colorId));

            var offset = colorId * 3;
            return new TintMapColor(colors[offset], colors[offset + 1], colors[offset + 2]);
        }

        /// <summary>
        /// The rust swatch (color 175 of every palette) interleaves two ramps, so its shade
        /// alternates at every step and renders as a rusted texture. Custom colors never resolve
        /// to it; it stays a preset. Matches PALETTE_TEXTURED_COLORS in the haks'
        /// GenerateTintMapAssets.py, which keeps it out of the shaders' RGB swatch lookup.
        /// </summary>
        public const int TexturedColorId = 175;

        /// <summary>
        /// The metal palette's effect rows 48-55 are not ramps of their midtone: 50-53 rise through
        /// copper to a grey midtone, 51 and 53-55 jump between bands, and 48 and 49 cycle through a
        /// rainbow under a dark blue midtone. Custom metal colors never resolve to them; they stay
        /// presets. Matches PALETTE_METAL_EFFECT_COLORS in the haks' GenerateTintMapAssets.py.
        /// </summary>
        public const int FirstMetalEffectColorId = 48;

        /// <inheritdoc cref="FirstMetalEffectColorId"/>
        public const int LastMetalEffectColorId = 55;

        /// <summary>
        /// Whether custom colors on the layer never borrow the palette row: the rust swatch on every
        /// layer and the effect rows on the metal layers.
        /// </summary>
        public static bool IsTexturedColor(TintMapLayerType layer, int colorId) =>
            colorId == TexturedColorId ||
            (layer is TintMapLayerType.Metal1 or TintMapLayerType.Metal2 &&
             colorId is >= FirstMetalEffectColorId and <= LastMetalEffectColorId);

        /// <summary>
        /// Resolves an arbitrary picker color to the closest smooth row in the layer's PLT palette:
        /// the row the game shades the custom color with, and its nearest-preset projection.
        /// Textured rows (<see cref="IsTexturedColor"/>) are never chosen.
        /// </summary>
        public static int GetClosestColorId(TintMapLayerType layer, TintMapColor color)
        {
            if (!Colors.TryGetValue(layer, out var colors))
                throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown tint map layer.");

            var closestColorId = 0;
            var closestDistance = int.MaxValue;
            for (var colorId = 0; colorId < TintMapMaterialRegistry.PaletteColorCount; colorId++)
            {
                if (IsTexturedColor(layer, colorId))
                    continue;

                var offset = colorId * 3;
                var redDifference = color.Red - colors[offset];
                var greenDifference = color.Green - colors[offset + 1];
                var blueDifference = color.Blue - colors[offset + 2];
                var distance = redDifference * redDifference +
                               greenDifference * greenDifference +
                               blueDifference * blueDifference;
                if (distance >= closestDistance)
                    continue;

                closestColorId = colorId;
                closestDistance = distance;
                if (distance == 0)
                    break;
            }

            return closestColorId;
        }
    }
}
