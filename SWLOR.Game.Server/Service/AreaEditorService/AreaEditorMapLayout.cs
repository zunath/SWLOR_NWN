using System.Globalization;
using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Builds the Area Editor's map: every tile drawn with its own map picture. The map is a list with one
    /// row per row of tiles, the north row first. The row template holds the drawing items of one row of
    /// tiles, and every item reads its value for a row from an array bind, so a tile change resends
    /// a few arrays (see <see cref="AreaEditorMapContent"/>), never the layout.
    /// </summary>
    public static class AreaEditorMapLayout
    {
        /// <summary>Bind: the number of rows of tiles.</summary>
        public const string RowCountBind = "AreaMapRows";

        /// <summary>The widest the drawn map may be, in pixels.</summary>
        public const int MaxMapPixels = 512;

        /// <summary>The most colour blocks a map's layout holds: turned tiles are drawn coarser on a larger area.</summary>
        public const int MaxBlocks = 4096;

        /// <summary>
        /// The most corners (vertices) the map's own drawing may use at once. The game client draws all of
        /// its windows from one buffer of about 16,000 corners; past that, whatever is drawn last is left
        /// out, in this window or in another. A filled shape or a line takes <see cref="ShapeVertices"/>,
        /// an image or a letter <see cref="ImageVertices"/>.
        /// </summary>
        public const int MaxVertices = 8192;

        /// <summary>Corners a filled shape or a line takes in the client's drawing buffer.</summary>
        public const int ShapeVertices = 8;

        /// <summary>Corners an image or a letter takes in the client's drawing buffer.</summary>
        public const int ImageVertices = 4;

        /// <summary>Bind: per row, whether it is the last row, which draws the lines between the columns.</summary>
        public const string LastRowBind = "AreaMapLast";

        /// <summary>A height label needs a tile at least this large to be readable.</summary>
        public const int MinLabelCellPixels = 20;

        private const int MinCellPixels = 8;
        private const int MaxCellPixels = 64;
        private const int MinBlockPixels = 4;
        private const float LabelWidth = 22f;
        private const float LabelHeight = 15f;

        /// <summary>Bind: per row, the colour laid under the blocks of the tile in a column: the colour most of a turned tile has.</summary>
        public static string BackgroundBind(int column)
        {
            return "AreaMapG" + column.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The number of grid lines drawn: one over each row, one under the last, and one at each side of every column.</summary>
        public static int GetLineCount(int width, int height)
        {
            return height + 1 + width + 1;
        }

        /// <summary>Bind: per row, the colour of one block of the tile in a column. Blocks count row by row from the north-west.</summary>
        public static string BlockBind(int column, int block)
        {
            return "AreaMapB" + column.ToString(CultureInfo.InvariantCulture) + "_" + block.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bind: per row, the map image of the tile in a column.</summary>
        public static string ImageBind(int column)
        {
            return "AreaMapI" + column.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bind: per row, whether the tile in a column is shown with its map image.</summary>
        public static string ImageShownBind(int column)
        {
            return "AreaMapE" + column.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bind: per row, the colour laid over the tile in a column: lighter the higher it is raised.</summary>
        public static string ShadeBind(int column)
        {
            return "AreaMapS" + column.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bind: per row, the height label of the tile in a column.</summary>
        public static string LabelBind(int column)
        {
            return "AreaMapT" + column.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Bind: per row, whether the tile in a column has a height label.</summary>
        public static string LabelShownBind(int column)
        {
            return "AreaMapP" + column.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The side of one tile on the map, in pixels: as large as fits, within sensible bounds,
        /// and a whole number of colour blocks.
        /// </summary>
        public static int GetCellPixels(int width, int height)
        {
            var largest = Math.Max(1, Math.Max(width, height));
            var cell = Math.Clamp(MaxMapPixels / largest, MinCellPixels, MaxCellPixels);
            return cell - cell % GetBlocks(width, height, cell);
        }

        /// <summary>
        /// Colour blocks per side of a turned tile: the finest that keeps the whole map within
        /// <see cref="MaxBlocks"/> and each block large enough to see.
        /// </summary>
        public static int GetBlocks(int width, int height, int cellPixels)
        {
            var cells = Math.Max(1, width) * Math.Max(1, height);
            foreach (var blocks in new[] { 8, 4, 2 })
            {
                if (cells * blocks * blocks <= MaxBlocks && cellPixels / blocks >= MinBlockPixels)
                    return blocks;
            }

            return 1;
        }

        /// <summary>
        /// Converts a click on the map's list to a position in the area, in game units from its south-west corner.
        /// A click on the list's edge counts as a click on the nearest tile.
        /// </summary>
        /// <param name="mouseX">Pixels from the list's left edge.</param>
        /// <param name="mouseY">Pixels from the list's top edge.</param>
        /// <param name="width">Area width in tiles.</param>
        /// <param name="height">Area height in tiles.</param>
        /// <param name="cellPixels">The side of one tile, in pixels.</param>
        public static (float X, float Y) ToAreaPosition(float mouseX, float mouseY, int width, int height, int cellPixels)
        {
            var fromLeft = Math.Clamp(mouseX - AreaEditorDrawing.ListInset, 0f, width * cellPixels);
            var fromTop = Math.Clamp(mouseY - AreaEditorDrawing.ListInset, 0f, height * cellPixels);
            var x = fromLeft / cellPixels * AreaEditorTileMath.TileSize;
            var y = (height * cellPixels - fromTop) / cellPixels * AreaEditorTileMath.TileSize;
            return (x, y);
        }

        /// <summary>
        /// Builds the layout placed in the map window's content group.
        /// </summary>
        /// <param name="listId">The id of the list; mouse events are registered against it.</param>
        /// <param name="width">Area width in tiles.</param>
        /// <param name="height">Area height in tiles.</param>
        /// <param name="cellPixels">The side of one tile, in pixels.</param>
        public static string Build(string listId, int width, int height, int cellPixels)
        {
            var mapWidth = width * cellPixels;
            var blocks = GetBlocks(width, height, cellPixels);
            var blockPixels = cellPixels / (float)blocks;
            var json = new StringBuilder(65536);
            AreaEditorDrawing.BeginRows(json, listId, mapWidth, cellPixels, height, RowCountBind);

            for (var column = 0; column < width; column++)
            {
                var left = column * cellPixels;
                AreaEditorDrawing.AppendRowRect(json, BackgroundBind(column), left, 0, cellPixels, cellPixels);
                for (var blockRow = 0; blockRow < blocks; blockRow++)
                {
                    for (var blockColumn = 0; blockColumn < blocks; blockColumn++)
                    {
                        AreaEditorDrawing.AppendRowRect(
                            json,
                            BlockBind(column, blockRow * blocks + blockColumn),
                            left + blockColumn * blockPixels,
                            blockRow * blockPixels,
                            blockPixels,
                            blockPixels);
                    }
                }

                AreaEditorDrawing.AppendRowImage(json, ImageShownBind(column), ImageBind(column), left, 0, cellPixels, cellPixels);
                AreaEditorDrawing.AppendRowRect(json, ShadeBind(column), left, 0, cellPixels, cellPixels);
                if (cellPixels < MinLabelCellPixels)
                    continue;

                // The level is written on a dark patch so it reads over any picture.
                AreaEditorDrawing.AppendRowPatch(
                    json, LabelShownBind(column), AreaEditorDrawing.Color(0, 0, 0, 170), left + 1, 1, LabelWidth, LabelHeight);
                AreaEditorDrawing.AppendRowText(
                    json, LabelBind(column), left + 3, 0, LabelWidth, LabelHeight, AreaEditorDrawing.Color(255, 255, 255));
            }

            // The tile grid, drawn over the pictures. Every row draws its top edge. The last row draws the
            // bottom edge and the lines between the columns, up over the rows above it: one line a column
            // for the whole map, and nothing is drawn after it.
            var line = AreaEditorDrawing.Color(0, 0, 0, 110);
            var mapTop = -(height - 1) * cellPixels;
            AreaEditorDrawing.AppendLine(json, 0, 0, mapWidth, 0, 1f, line);
            AreaEditorDrawing.AppendRowLine(json, LastRowBind, 0, cellPixels, mapWidth, cellPixels, 1f, line);
            for (var column = 0; column <= width; column++)
                AreaEditorDrawing.AppendRowLine(json, LastRowBind, column * cellPixels, mapTop, column * cellPixels, cellPixels, 1f, line);

            AreaEditorDrawing.EndRows(json, mapWidth);
            return json.ToString();
        }
    }
}
