using System;
using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>Pure conversions between world coordinates and grid cells, vertices and edges.</summary>
    public static class AreaEditorTileMath
    {
        /// <summary>Side length of one tile in game units.</summary>
        public const float TileSize = 10f;

        /// <summary>The cell containing the point, clamped into the grid.</summary>
        public static (int Col, int Row) CellAt(float x, float y, int width, int height)
        {
            var col = (int)Math.Floor(x / TileSize);
            var row = (int)Math.Floor(y / TileSize);
            return (Clamp(col, 0, Math.Max(0, width - 1)), Clamp(row, 0, Math.Max(0, height - 1)));
        }

        /// <summary>The grid vertex nearest the point (vertex (c,r) is the south-west corner of cell (c,r)), clamped to 0..width / 0..height.</summary>
        public static (int Col, int Row) NearestVertex(float x, float y, int width, int height)
        {
            var col = (int)Math.Round(x / TileSize, MidpointRounding.AwayFromZero);
            var row = (int)Math.Round(y / TileSize, MidpointRounding.AwayFromZero);
            return (Clamp(col, 0, width), Clamp(row, 0, height));
        }

        /// <summary>
        /// The grid line nearest the point within its cell. A vertical edge (x = EdgeColumn) lies between cells
        /// (EdgeColumn-1, EdgeRow) and (EdgeColumn, EdgeRow); a horizontal edge (y = EdgeRow) lies between
        /// (EdgeColumn, EdgeRow-1) and (EdgeColumn, EdgeRow). Ties prefer west, east, south, then north.
        /// </summary>
        public static (int EdgeColumn, int EdgeRow, bool Vertical) NearestEdge(float x, float y, int width, int height)
        {
            var (col, row) = CellAt(x, y, width, height);
            var fx = Clamp01(x / TileSize - col);
            var fy = Clamp01(y / TileSize - row);

            var best = fx;
            var result = (EdgeColumn: col, EdgeRow: row, Vertical: true);

            if (1f - fx < best)
            {
                best = 1f - fx;
                result = (col + 1, row, true);
            }

            if (fy < best)
            {
                best = fy;
                result = (col, row, false);
            }

            if (1f - fy < best)
            {
                result = (col, row + 1, false);
            }

            return result;
        }

        /// <summary>The four vertices of a cell: south-west, south-east, north-west, north-east.</summary>
        public static IReadOnlyList<(int Col, int Row)> CellCornerVertices(int col, int row)
        {
            return new[]
            {
                (col, row),
                (col + 1, row),
                (col, row + 1),
                (col + 1, row + 1)
            };
        }

        private static int Clamp(int value, int min, int max)
        {
            return value < min ? min : value > max ? max : value;
        }

        private static float Clamp01(float value)
        {
            return value < 0f ? 0f : value > 1f ? 1f : value;
        }
    }
}
