using System;
using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A rectangular grid of area tiles, row-major (index = row * width + col). Row 0 is the south edge,
    /// +row is north and +col is east.
    /// </summary>
    public sealed class AreaEditorGrid
    {
        private readonly AreaEditorTile[] _tiles;

        /// <summary>Creates a grid from a row-major tile array (copied). The array length must equal width * height.</summary>
        public AreaEditorGrid(int width, int height, AreaEditorTile[] tiles)
        {
            if (width < 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height < 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (tiles == null) throw new ArgumentNullException(nameof(tiles));
            if (tiles.Length != width * height)
                throw new ArgumentException("Tile count must equal width * height.", nameof(tiles));

            Width = width;
            Height = height;
            _tiles = (AreaEditorTile[])tiles.Clone();
        }

        /// <summary>Number of cells west to east.</summary>
        public int Width { get; }

        /// <summary>Number of cells south to north.</summary>
        public int Height { get; }

        /// <summary>Creates a grid with every cell set to <paramref name="tile"/>.</summary>
        public static AreaEditorGrid Filled(int width, int height, AreaEditorTile tile)
        {
            var tiles = new AreaEditorTile[width * height];
            for (var i = 0; i < tiles.Length; i++)
                tiles[i] = tile;
            return new AreaEditorGrid(width, height, tiles);
        }

        /// <summary>True when the cell is inside the grid.</summary>
        public bool Contains(int col, int row)
        {
            return col >= 0 && row >= 0 && col < Width && row < Height;
        }

        /// <summary>Reads a cell. Throws <see cref="ArgumentOutOfRangeException"/> outside the grid.</summary>
        public AreaEditorTile Get(int col, int row)
        {
            if (!Contains(col, row))
                throw new ArgumentOutOfRangeException(nameof(col), "Cell is outside the grid.");
            return _tiles[row * Width + col];
        }

        /// <summary>Writes a cell. Throws <see cref="ArgumentOutOfRangeException"/> outside the grid.</summary>
        public void Set(int col, int row, AreaEditorTile tile)
        {
            if (!Contains(col, row))
                throw new ArgumentOutOfRangeException(nameof(col), "Cell is outside the grid.");
            _tiles[row * Width + col] = tile;
        }

        /// <summary>An independent copy of this grid.</summary>
        public AreaEditorGrid Clone()
        {
            return new AreaEditorGrid(Width, Height, _tiles);
        }

        /// <summary>A copy of the row-major tile array.</summary>
        public AreaEditorTile[] ToArray()
        {
            return (AreaEditorTile[])_tiles.Clone();
        }

        /// <summary>Writes the After tile of every change into the grid.</summary>
        public void Apply(IEnumerable<AreaEditorTileChange> changes)
        {
            if (changes == null) throw new ArgumentNullException(nameof(changes));
            foreach (var change in changes)
                Set(change.Col, change.Row, change.After);
        }
    }
}
