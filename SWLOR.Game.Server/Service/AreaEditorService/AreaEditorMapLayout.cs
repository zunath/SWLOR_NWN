using System.Globalization;
using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Builds the Area Editor's map: one coloured square per tile, drawn by a single NUI element.
    /// Each square's colour is its own bind, so a tile change resends one colour, not the layout.
    /// The area's south edge is drawn at the bottom.
    /// </summary>
    public static class AreaEditorMapLayout
    {
        /// <summary>Prefix of the colour bind of each tile; the tile's index (row * width + col) follows.</summary>
        public const string CellBindPrefix = "AreaMapCell";

        /// <summary>The widest the drawn map may be, in pixels.</summary>
        public const int MaxMapPixels = 512;

        private const int MinCellPixels = 8;
        private const int MaxCellPixels = 28;

        /// <summary>
        /// The side of one tile on the map, in pixels: as large as fits, within sensible bounds.
        /// </summary>
        public static int GetCellPixels(int width, int height)
        {
            var largest = Math.Max(1, Math.Max(width, height));
            return Math.Clamp(MaxMapPixels / largest, MinCellPixels, MaxCellPixels);
        }

        /// <summary>
        /// The name of the colour bind for one tile.
        /// </summary>
        public static string GetCellBindName(int index)
        {
            return CellBindPrefix + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Converts a click on the map element to a position in the area, in game units from its south-west corner.
        /// </summary>
        public static (float X, float Y) ToAreaPosition(float mouseX, float mouseY, int height, int cellPixels)
        {
            var x = mouseX / cellPixels * AreaEditorTileMath.TileSize;
            var y = (height * cellPixels - mouseY) / cellPixels * AreaEditorTileMath.TileSize;
            return (x, y);
        }

        /// <summary>
        /// Builds the layout placed in the map window's content group.
        /// </summary>
        /// <param name="elementId">The id of the drawing element; mouse events are registered against it.</param>
        /// <param name="width">Area width in tiles.</param>
        /// <param name="height">Area height in tiles.</param>
        /// <param name="cellPixels">The side of one tile, in pixels.</param>
        public static string Build(string elementId, int width, int height, int cellPixels)
        {
            var json = new StringBuilder(width * height * 180 + 512);
            // The drawing element must sit inside a row; directly under a column it draws nothing.
            json.Append("{\"type\":\"col\",\"label\":null,\"value\":null,\"children\":[")
                .Append("{\"type\":\"row\",\"label\":null,\"value\":null,\"children\":[")
                .Append("{\"type\":\"spacer\",\"label\":null,\"value\":null,\"id\":\"").Append(elementId).Append('"')
                .Append(",\"width\":").Append(Number(width * cellPixels))
                .Append(",\"height\":").Append(Number(height * cellPixels))
                .Append(",\"draw_list_scissor\":true,\"draw_list\":[");

            // A one pixel gap between squares draws the tile grid.
            const float Gap = 0.5f;
            for (var row = 0; row < height; row++)
            {
                for (var col = 0; col < width; col++)
                {
                    var left = col * cellPixels + Gap;
                    var top = (height - 1 - row) * cellPixels + Gap;
                    var right = (col + 1) * cellPixels - Gap;
                    var bottom = (height - row) * cellPixels - Gap;

                    if (row > 0 || col > 0) json.Append(',');
                    json.Append("{\"type\":0,\"enabled\":true,\"color\":{\"bind\":\"")
                        .Append(GetCellBindName(row * width + col))
                        .Append("\"},\"fill\":true,\"line_thickness\":1.0,\"order\":1,\"render\":0,\"points\":[")
                        .Append(Number(left)).Append(',').Append(Number(top)).Append(',')
                        .Append(Number(right)).Append(',').Append(Number(top)).Append(',')
                        .Append(Number(right)).Append(',').Append(Number(bottom)).Append(',')
                        .Append(Number(left)).Append(',').Append(Number(bottom))
                        .Append("]}");
                }
            }

            json.Append("]}]}]}");
            return json.ToString();
        }

        private static string Number(float value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
