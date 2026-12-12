using System;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>A rectangle of copied tiles (row-major, row 0 south) tagged with the tileset it came from.</summary>
    public sealed class AreaEditorClipboard
    {
        /// <summary>Width in cells.</summary>
        public int Width { get; set; }

        /// <summary>Height in cells.</summary>
        public int Height { get; set; }

        /// <summary>Copied tiles, row-major, row 0 south.</summary>
        public AreaEditorTile[] Tiles { get; set; }

        /// <summary>Resource reference of the tileset the tiles belong to.</summary>
        public string TilesetResRef { get; set; }

        /// <summary>Copies the rectangle between two corner cells (any order, clamped to the grid).</summary>
        public static AreaEditorClipboard Copy(AreaEditorTileset tileset, AreaEditorGrid grid, int col1, int row1, int col2, int row2)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));

            var minCol = Math.Max(0, Math.Min(col1, col2));
            var maxCol = Math.Min(grid.Width - 1, Math.Max(col1, col2));
            var minRow = Math.Max(0, Math.Min(row1, row2));
            var maxRow = Math.Min(grid.Height - 1, Math.Max(row1, row2));

            var width = Math.Max(0, maxCol - minCol + 1);
            var height = Math.Max(0, maxRow - minRow + 1);
            var tiles = new AreaEditorTile[width * height];
            for (var r = 0; r < height; r++)
            for (var c = 0; c < width; c++)
                tiles[r * width + c] = grid.Get(minCol + c, minRow + r);

            return new AreaEditorClipboard
            {
                Width = width,
                Height = height,
                Tiles = tiles,
                TilesetResRef = tileset?.ResRef ?? string.Empty
            };
        }
    }
}
