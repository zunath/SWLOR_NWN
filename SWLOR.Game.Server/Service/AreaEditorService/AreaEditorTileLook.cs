using System;
using Nwn.Authoring.Areas.Tiles;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// How one placed tile is drawn. The game client cannot turn an image, so a turned tile shows its own
    /// map image only when the turn changes neither what the tile is made of nor how the image looks;
    /// otherwise it is drawn from the image's colours.
    /// </summary>
    public readonly struct AreaEditorTileLook
    {
        private AreaEditorTileLook(
            AreaEditorTileLookKind kind,
            string image,
            AreaEditorTilePicture picture,
            int orientation,
            (byte R, byte G, byte B) color)
        {
            Kind = kind;
            Image = image;
            Picture = picture;
            Orientation = orientation;
            Color = color;
        }

        /// <summary>How the tile is drawn.</summary>
        public AreaEditorTileLookKind Kind { get; }

        /// <summary>The map image to show, for <see cref="AreaEditorTileLookKind.Image"/>.</summary>
        public string Image { get; }

        /// <summary>The colours to draw from, for <see cref="AreaEditorTileLookKind.Mosaic"/>.</summary>
        public AreaEditorTilePicture Picture { get; }

        /// <summary>Quarter turns, counter-clockwise.</summary>
        public int Orientation { get; }

        /// <summary>The colour to fill with, for <see cref="AreaEditorTileLookKind.Flat"/>.</summary>
        public (byte R, byte G, byte B) Color { get; }

        /// <summary>
        /// Chooses how a placed tile is drawn.
        /// </summary>
        /// <param name="tileset">The tileset of the tile's area.</param>
        /// <param name="tile">The placed tile. Its height is not part of the look.</param>
        /// <param name="getPicture">Returns the colours of a map image, or null when it cannot be read.</param>
        public static AreaEditorTileLook For(
            AreaEditorTileset tileset,
            AreaEditorTile tile,
            Func<string, AreaEditorTilePicture> getPicture)
        {
            var orientation = tile.Orientation & 3;
            var image = tileset?.GetTileImage(tile.TileId) ?? string.Empty;
            if (image.Length == 0)
                return Flat(tileset, tile, orientation);

            if (orientation == 0)
                return new AreaEditorTileLook(AreaEditorTileLookKind.Image, image, null, orientation, default);

            var picture = getPicture?.Invoke(image);
            if (picture == null)
                return Flat(tileset, tile, orientation);

            return KeepsItsLayout(tileset, tile.TileId, orientation) && picture.LooksSameTurned(orientation)
                ? new AreaEditorTileLook(AreaEditorTileLookKind.Image, image, null, orientation, default)
                : new AreaEditorTileLook(AreaEditorTileLookKind.Mosaic, image, picture, orientation, default);
        }

        // True when the turned tile has the same terrain and height at every corner and the same road,
        // stream or wall at every edge as it has unturned. The colours alone cannot be trusted with this:
        // a dirt road over grass is faint enough to pass for plain grass, and would be drawn running the wrong way.
        private static bool KeepsItsLayout(AreaEditorTileset tileset, int tileId, int orientation)
        {
            var tiles = tileset?.Definition?.Tiles;
            if (tiles == null || tileId < 0 || tileId >= tiles.Count)
                return false;

            var definition = tiles[tileId];
            foreach (var corner in Corners)
            {
                if (!SameName(
                        TileAdjacency.WorldCornerTerrain(definition, orientation, corner),
                        TileAdjacency.WorldCornerTerrain(definition, 0, corner)))
                    return false;
                if (TileAdjacency.WorldCornerHeight(definition, orientation, corner) !=
                    TileAdjacency.WorldCornerHeight(definition, 0, corner))
                    return false;
            }

            foreach (var edge in Edges)
            {
                if (!SameName(
                        TileAdjacency.WorldEdgeCrosser(definition, orientation, edge),
                        TileAdjacency.WorldEdgeCrosser(definition, 0, edge)))
                    return false;
            }

            return true;
        }

        private static bool SameName(string first, string second)
        {
            return string.Equals((first ?? string.Empty).Trim(), (second ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static readonly TileCorner[] Corners =
            { TileCorner.NorthEast, TileCorner.NorthWest, TileCorner.SouthWest, TileCorner.SouthEast };

        private static readonly TileEdge[] Edges = { TileEdge.North, TileEdge.East, TileEdge.South, TileEdge.West };

        private static AreaEditorTileLook Flat(AreaEditorTileset tileset, AreaEditorTile tile, int orientation)
        {
            // Height is drawn separately, so the colour is the tile's colour at ground level.
            var color = AreaEditorMapColors.GetCellColor(tileset, new AreaEditorTile(tile.TileId, orientation, 0));
            return new AreaEditorTileLook(AreaEditorTileLookKind.Flat, string.Empty, null, orientation, color);
        }
    }
}
