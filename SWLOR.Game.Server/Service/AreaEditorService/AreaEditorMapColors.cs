using System;
using System.Collections.Generic;
using System.Text;
using Nwn.Authoring.Areas.Tiles;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>Schematic minimap colours for terrains and placed tiles.</summary>
    public static class AreaEditorMapColors
    {
        private const double CrosserBlend = 0.55;
        private const double LightenPerLevel = 0.12;
        private const int MaxLevels = 4;

        private static readonly (string[] Keywords, (byte R, byte G, byte B) Color)[] KeywordTable =
        {
            (new[] { "lava", "magma" }, ((byte)220, (byte)80, (byte)20)),
            (new[] { "snow", "ice" }, ((byte)235, (byte)240, (byte)248)),
            (new[] { "swamp" }, ((byte)60, (byte)100, (byte)110)),
            (new[] { "water", "sea", "lake", "river", "stream" }, ((byte)45, (byte)95, (byte)180)),
            (new[] { "sand", "desert", "dune", "beach" }, ((byte)210, (byte)190, (byte)130)),
            (new[] { "tree", "forest", "jungle" }, ((byte)30, (byte)90, (byte)40)),
            (new[] { "road", "path", "street", "cobble", "pavement" }, ((byte)150, (byte)140, (byte)125)),
            (new[] { "grass", "field", "meadow", "garden" }, ((byte)90, (byte)160, (byte)70)),
            (new[] { "dirt", "mud", "earth" }, ((byte)125, (byte)90, (byte)55)),
            (new[] { "rock", "stone", "cliff", "mountain", "cave" }, ((byte)130, (byte)130, (byte)135)),
            (new[] { "wall", "solid", "void", "pit", "chasm", "black" }, ((byte)25, (byte)25, (byte)30)),
            (new[] { "floor", "corridor", "room", "metal", "deck", "plate" }, ((byte)165, (byte)175, (byte)190))
        };

        /// <summary>The minimap colour of a placed tile: its corner terrains averaged, tinted by edge crossers, lightened by height.</summary>
        public static (byte R, byte G, byte B) GetCellColor(AreaEditorTileset tileset, AreaEditorTile tile)
        {
            var tiles = tileset?.Definition?.Tiles;
            if (tiles == null || tile.TileId < 0 || tile.TileId >= tiles.Count)
                return (40, 40, 40);

            var definition = tiles[tile.TileId];
            var corners = new[] { TileCorner.NorthEast, TileCorner.NorthWest, TileCorner.SouthWest, TileCorner.SouthEast };

            double r = 0, g = 0, b = 0;
            foreach (var corner in corners)
            {
                var color = GetTerrainColor(TileAdjacency.WorldCornerTerrain(definition, tile.Orientation, corner));
                r += color.R;
                g += color.G;
                b += color.B;
            }

            r /= 4;
            g /= 4;
            b /= 4;

            double cr = 0, cg = 0, cb = 0;
            var crossers = 0;
            foreach (var edge in new[] { TileEdge.North, TileEdge.East, TileEdge.South, TileEdge.West })
            {
                var crosser = TileAdjacency.WorldEdgeCrosser(definition, tile.Orientation, edge);
                if (string.IsNullOrWhiteSpace(crosser))
                    continue;

                var color = GetTerrainColor(crosser);
                cr += color.R;
                cg += color.G;
                cb += color.B;
                crossers++;
            }

            if (crossers > 0)
            {
                r += (cr / crossers - r) * CrosserBlend;
                g += (cg / crossers - g) * CrosserBlend;
                b += (cb / crossers - b) * CrosserBlend;
            }

            var levels = Math.Max(0, Math.Min(MaxLevels, tile.Height));
            var lighten = levels * LightenPerLevel;
            r += (255 - r) * lighten;
            g += (255 - g) * lighten;
            b += (255 - b) * lighten;

            return (ToByte(r), ToByte(g), ToByte(b));
        }

        /// <summary>A colour for a terrain or crosser name: keyword match first, otherwise a stable colour derived from the name.</summary>
        public static (byte R, byte G, byte B) GetTerrainColor(string name)
        {
            var lower = (name ?? string.Empty).Trim().ToLowerInvariant();
            var tokens = Tokenize(lower);

            foreach (var (keywords, color) in KeywordTable)
            {
                foreach (var keyword in keywords)
                {
                    foreach (var token in tokens)
                    {
                        if (token.StartsWith(keyword, StringComparison.Ordinal))
                            return color;
                    }
                }
            }

            return HashColor(lower);
        }

        private static List<string> Tokenize(string lower)
        {
            var tokens = new List<string>();
            var current = new StringBuilder();
            foreach (var c in lower)
            {
                if (c >= 'a' && c <= 'z')
                {
                    current.Append(c);
                }
                else if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }

            if (current.Length > 0)
                tokens.Add(current.ToString());
            return tokens;
        }

        private static (byte R, byte G, byte B) HashColor(string lower)
        {
            // FNV-1a, 32-bit: stable across processes, unlike string.GetHashCode.
            uint hash = 2166136261;
            foreach (var value in Encoding.UTF8.GetBytes(lower))
            {
                hash ^= value;
                hash *= 16777619;
            }

            var hue = (hash % 360u) / 60.0;
            const double saturation = 0.5;
            const double brightness = 0.6;
            var chroma = brightness * saturation;
            var x = chroma * (1 - Math.Abs(hue % 2 - 1));
            var m = brightness - chroma;

            double r, g, b;
            switch ((int)hue)
            {
                case 0: r = chroma; g = x; b = 0; break;
                case 1: r = x; g = chroma; b = 0; break;
                case 2: r = 0; g = chroma; b = x; break;
                case 3: r = 0; g = x; b = chroma; break;
                case 4: r = x; g = 0; b = chroma; break;
                default: r = chroma; g = 0; b = x; break;
            }

            return (ToByte((r + m) * 255), ToByte((g + m) * 255), ToByte((b + m) * 255));
        }

        private static byte ToByte(double value)
        {
            return (byte)Math.Max(0, Math.Min(255, (int)Math.Round(value)));
        }
    }
}
