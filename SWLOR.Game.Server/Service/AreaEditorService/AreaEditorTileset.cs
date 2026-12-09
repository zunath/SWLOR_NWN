using System;
using System.Collections.Generic;
using System.Linq;
using Nwn.Authoring.Areas.Tiles;
using Nwn.Formats.Tilesets;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A parsed tileset reduced to what the in-game area editor needs: its brushes, palette entries and default tile.
    /// Building one never throws; a tileset that cannot be used reports <see cref="IsUsable"/> false.
    /// </summary>
    public sealed class AreaEditorTileset
    {
        private AreaEditorTileset()
        {
        }

        /// <summary>Lower-case resource reference of the tileset.</summary>
        public string ResRef { get; private set; } = string.Empty;

        /// <summary>Display name.</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>The parsed .set definition.</summary>
        public TilesetDefinition Definition { get; private set; } = new TilesetDefinition();

        /// <summary>Terrains the tileset can fill a whole cell with.</summary>
        public IReadOnlyList<string> Terrains { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// Crossers (roads, walls and the like) the tileset can draw on an edge. The slopes of raised
        /// ground, which some tilesets also name as a crosser, are left out: Raise and Lower make those.
        /// </summary>
        public IReadOnlyList<string> Crossers { get; private set; } = Array.Empty<string>();

        /// <summary>Feature, group and single-tile palette entries.</summary>
        public IReadOnlyList<AreaEditorPaletteEntry> Entries { get; private set; } = Array.Empty<AreaEditorPaletteEntry>();

        /// <summary>The tile whose map picture stands for each terrain: the terrain's solid tile.</summary>
        public IReadOnlyDictionary<string, int> TerrainTiles { get; private set; } = new Dictionary<string, int>();

        /// <summary>A tile whose map picture shows each crosser, a straight piece where the tileset has one.</summary>
        public IReadOnlyDictionary<string, int> CrosserTiles { get; private set; } = new Dictionary<string, int>();

        /// <summary>True when the tileset has tiles whose corners differ in height.</summary>
        public bool CanChangeHeight { get; private set; }

        /// <summary>The solid tile of the default fill terrain at height 0, or null when there is none.</summary>
        public AreaEditorTile? DefaultTile { get; private set; }

        /// <summary>True when the tileset has tiles and a default tile.</summary>
        public bool IsUsable => TileCount > 0 && DefaultTile.HasValue;

        /// <summary>Number of tiles in the tileset.</summary>
        public int TileCount => Definition?.Tiles?.Count ?? 0;

        /// <summary>Parses .set text. Malformed text yields an unusable tileset, never an exception.</summary>
        public static AreaEditorTileset Parse(string resRef, string setText, Func<int, string> resolveStrRef = null)
        {
            TilesetDefinition definition;
            try
            {
                definition = SetFileParser.Parse(setText ?? string.Empty);
            }
            catch (Exception)
            {
                definition = new TilesetDefinition();
            }

            return FromDefinition(resRef, definition, resolveStrRef);
        }

        /// <summary>Builds the editor view of an already parsed definition.</summary>
        public static AreaEditorTileset FromDefinition(string resRef, TilesetDefinition definition, Func<int, string> resolveStrRef = null)
        {
            var result = new AreaEditorTileset
            {
                ResRef = (resRef ?? string.Empty).Trim().ToLowerInvariant(),
                Definition = definition ?? new TilesetDefinition()
            };

            result.Name = ResolveName(result.ResRef, result.Definition, resolveStrRef);

            try
            {
                var def = result.Definition;
                result.Terrains = TilePainter.FillableTerrains(def).ToList();
                result.Crossers = TilePainter.PaintableCrossers(def)
                    .Where(crosser => IsOnLevelTile(def, crosser))
                    .ToList();
                result.CanChangeHeight = TilePainter.MaxCornerRise(def) > 0;

                var fill = TilePainter.DefaultFillTerrain(def);
                if (fill != null && TilePainter.FindSolidTile(def, fill) is TileCandidate solid)
                    result.DefaultTile = new AreaEditorTile(solid.TileId, 0, 0);

                Func<uint, string> adapter = null;
                if (resolveStrRef != null)
                    adapter = id => SafeResolve(resolveStrRef, (int)id);

                result.Entries = BuildEntries(def, TilePaletteBuilder.Build(def, adapter));
                result.TerrainTiles = FindTerrainTiles(def, result.Terrains);
                result.CrosserTiles = FindCrosserTiles(def, result.Crossers, fill);
            }
            catch (Exception)
            {
                result.Terrains = Array.Empty<string>();
                result.Crossers = Array.Empty<string>();
                result.TerrainTiles = new Dictionary<string, int>();
                result.CrosserTiles = new Dictionary<string, int>();
                result.CanChangeHeight = false;
                result.DefaultTile = null;
                result.Entries = Array.Empty<AreaEditorPaletteEntry>();
            }

            return result;
        }

        /// <summary>
        /// The lower-cased map picture of a tile, or empty when the tile has none or is not in the tileset.
        /// </summary>
        public string GetTileImage(int tileId)
        {
            var tiles = Definition?.Tiles;
            if (tiles == null || tileId < 0 || tileId >= tiles.Count)
                return string.Empty;

            var image = tiles[tileId].ImageMap2D;
            return string.IsNullOrWhiteSpace(image) ? string.Empty : image.Trim().ToLowerInvariant();
        }

        // Whether some level tile carries a crosser, so it can be drawn as a line. A tileset may also name
        // the slopes of its raised ground as a crosser (Slope, Ramp, Dunes): only sloping tiles carry
        // those, so they cannot be drawn across level ground. Raising and lowering the ground makes them.
        private static bool IsOnLevelTile(TilesetDefinition definition, string crosser)
        {
            foreach (var tile in definition.Tiles)
            {
                if (tile.TopLeftHeight != tile.TopRightHeight || tile.TopLeftHeight != tile.BottomLeftHeight ||
                    tile.TopLeftHeight != tile.BottomRightHeight)
                    continue;

                foreach (var edge in new[] { tile.Top, tile.Right, tile.Bottom, tile.Left })
                {
                    if (string.Equals((edge ?? string.Empty).Trim(), crosser, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        private static IReadOnlyDictionary<string, int> FindTerrainTiles(TilesetDefinition definition, IReadOnlyList<string> terrains)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var terrain in terrains)
            {
                if (TilePainter.FindSolidTile(definition, terrain) is TileCandidate solid)
                    result[terrain] = solid.TileId;
            }

            return result;
        }

        private static IReadOnlyDictionary<string, int> FindCrosserTiles(
            TilesetDefinition definition,
            IReadOnlyList<string> crossers,
            string preferredTerrain)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var crosser in crossers)
            {
                var best = -1;
                var bestScore = 0;
                for (var id = 0; id < definition.Tiles.Count; id++)
                {
                    var score = ScoreCrosserTile(definition.Tiles[id], crosser, preferredTerrain);
                    if (score <= bestScore)
                        continue;

                    best = id;
                    bestScore = score;
                }

                if (best >= 0)
                    result[crosser] = best;
            }

            return result;
        }

        // How well a tile's picture shows a crosser: a straight piece alone on plain ground scores highest.
        private static int ScoreCrosserTile(TileDefinition tile, string crosser, string preferredTerrain)
        {
            if (string.IsNullOrWhiteSpace(tile.ImageMap2D))
                return 0;

            var edges = new[] { TileEdge.North, TileEdge.East, TileEdge.South, TileEdge.West };
            var matches = new bool[4];
            var others = 0;
            var count = 0;
            for (var i = 0; i < edges.Length; i++)
            {
                var value = TileAdjacency.WorldEdgeCrosser(tile, 0, edges[i]);
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                if (string.Equals(value.Trim(), crosser, StringComparison.OrdinalIgnoreCase))
                {
                    matches[i] = true;
                    count++;
                }
                else
                {
                    others++;
                }
            }

            if (count == 0)
                return 0;

            var score = 1;
            if (count == 2 && ((matches[0] && matches[2]) || (matches[1] && matches[3])))
                score += 8;
            if (others == 0)
                score += 4;

            var corners = new[] { TileCorner.NorthEast, TileCorner.NorthWest, TileCorner.SouthWest, TileCorner.SouthEast };
            var first = TileAdjacency.WorldCornerTerrain(tile, 0, corners[0]) ?? string.Empty;
            var sameCorners = true;
            foreach (var corner in corners)
            {
                if (!string.Equals(TileAdjacency.WorldCornerTerrain(tile, 0, corner) ?? string.Empty, first, StringComparison.OrdinalIgnoreCase))
                    sameCorners = false;
            }

            if (sameCorners)
            {
                score += 2;
                if (string.Equals(first, preferredTerrain ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    score += 1;
            }

            return score;
        }

        private static string ResolveName(string resRef, TilesetDefinition definition, Func<int, string> resolveStrRef)
        {
            if (!string.IsNullOrWhiteSpace(definition.UnlocalizedName))
                return definition.UnlocalizedName.Trim();

            if (definition.DisplayName >= 0 && resolveStrRef != null)
            {
                var resolved = SafeResolve(resolveStrRef, definition.DisplayName);
                if (!string.IsNullOrWhiteSpace(resolved))
                    return resolved.Trim();
            }

            if (!string.IsNullOrWhiteSpace(definition.Name))
                return definition.Name.Trim();

            return resRef;
        }

        private static string SafeResolve(Func<int, string> resolveStrRef, int strRef)
        {
            try
            {
                return resolveStrRef(strRef);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static IReadOnlyList<AreaEditorPaletteEntry> BuildEntries(TilesetDefinition definition, TilePalette palette)
        {
            var entries = new List<AreaEditorPaletteEntry>();
            foreach (var category in palette.Categories)
            {
                AreaEditorPaletteKind kind;
                if (category.Name == TilePaletteBuilder.FeaturesCategoryName)
                    kind = AreaEditorPaletteKind.Feature;
                else if (category.Name == TilePaletteBuilder.GroupsCategoryName)
                    kind = AreaEditorPaletteKind.Group;
                else if (category.Name == TilePaletteBuilder.AllTilesCategoryName)
                    kind = AreaEditorPaletteKind.Tile;
                else
                    continue;

                foreach (var entry in category.Entries)
                {
                    if (entry.Terrain != null || entry.Crosser != null || entry.IsElevation)
                        continue;

                    entries.Add(new AreaEditorPaletteEntry
                    {
                        Label = entry.Label,
                        Kind = kind,
                        Columns = entry.Columns,
                        Rows = entry.Rows,
                        TileIds = entry.TileIds.ToArray(),
                        Icon = IconFor(definition, entry.TileIds, entry.Columns, entry.Rows)
                    });
                }
            }

            return entries;
        }

        // The picture that stands for an entry on its button. A block of tiles is known by its middle
        // (the pit of a pit room, the pillar of a pillar room), its corner being plain wall or floor,
        // so the middle tile's picture is used when it has one, and the first tile with a picture otherwise.
        private static string IconFor(TilesetDefinition definition, IReadOnlyList<int> tileIds, int columns, int rows)
        {
            var middle = (rows - 1) / 2 * columns + (columns - 1) / 2;
            if (middle >= 0 && middle < tileIds.Count)
            {
                var icon = ImageOf(definition, tileIds[middle]);
                if (icon.Length > 0)
                    return icon;
            }

            foreach (var id in tileIds)
            {
                var icon = ImageOf(definition, id);
                if (icon.Length > 0)
                    return icon;
            }

            return string.Empty;
        }

        private static string ImageOf(TilesetDefinition definition, int tileId)
        {
            if (tileId < 0 || tileId >= definition.Tiles.Count)
                return string.Empty;

            var image = definition.Tiles[tileId].ImageMap2D;
            return string.IsNullOrWhiteSpace(image) ? string.Empty : image.Trim().ToLowerInvariant();
        }
    }
}
