using System.Globalization;
using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Writes the JSON of NUI drawing items. The Area Editor's picture layouts hold hundreds of items,
    /// so they are written as text in one pass instead of being built value by value through the script API.
    /// A value is either literal JSON or a bind made with <see cref="Bind"/>.
    /// </summary>
    public static class AreaEditorDrawing
    {
        /// <summary>
        /// Pixels the client leaves between two rows of a list. Rows are made this much shorter than the
        /// distance between them, and what a row draws runs over the gap. A row takes no clicks in the gap,
        /// so clicks are read from the list itself.
        /// </summary>
        public const float RowGap = 4f;

        /// <summary>Pixels the client leaves between the edge of a list and its rows, on every side.</summary>
        public const float ListInset = 4f;

        /// <summary>JSON of a colour that draws nothing.</summary>
        public const string Clear = "{\"r\":0,\"g\":0,\"b\":0,\"a\":0}";

        /// <summary>JSON that reads a value from a named bind.</summary>
        public static string Bind(string name)
        {
            return "{\"bind\":\"" + name + "\"}";
        }

        /// <summary>JSON of a colour.</summary>
        public static string Color(byte red, byte green, byte blue, byte alpha = 255)
        {
            return "{\"r\":" + red.ToString(CultureInfo.InvariantCulture) +
                   ",\"g\":" + green.ToString(CultureInfo.InvariantCulture) +
                   ",\"b\":" + blue.ToString(CultureInfo.InvariantCulture) +
                   ",\"a\":" + alpha.ToString(CultureInfo.InvariantCulture) + "}";
        }

        /// <summary>JSON of a number, always with a decimal point.</summary>
        public static string Number(float value)
        {
            return value.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>A straight line.</summary>
        public static void AppendLine(StringBuilder json, float fromX, float fromY, float toX, float toY, float thickness, string color)
        {
            AppendSeparator(json);
            json.Append("{\"type\":6,\"enabled\":true,\"color\":").Append(color)
                .Append(",\"fill\":null,\"line_thickness\":").Append(Number(thickness))
                .Append(",\"order\":1,\"render\":0,\"a\":{\"x\":").Append(Number(fromX)).Append(",\"y\":").Append(Number(fromY))
                .Append("},\"b\":{\"x\":").Append(Number(toX)).Append(",\"y\":").Append(Number(toY))
                .Append("}}");
        }

        /// <summary>
        /// A straight line of a list row, drawn only on the rows its bind marks.
        /// </summary>
        /// <param name="shown">Name of the bind holding, per row, whether the line is drawn.</param>
        public static void AppendRowLine(
            StringBuilder json, string shown, float fromX, float fromY, float toX, float toY, float thickness, string color)
        {
            AppendSeparator(json);
            json.Append("{\"type\":6,\"enabled\":").Append(Bind(shown)).Append(",\"color\":").Append(color)
                .Append(",\"fill\":null,\"line_thickness\":").Append(Number(thickness))
                .Append(",\"order\":1,\"render\":0,\"arrayBinds\":true,\"a\":{\"x\":").Append(Number(fromX)).Append(",\"y\":").Append(Number(fromY))
                .Append("},\"b\":{\"x\":").Append(Number(toX)).Append(",\"y\":").Append(Number(toY))
                .Append("}}");
        }

        /// <summary>
        /// Opens a column holding one row holding a list whose every row is one drawing element.
        /// Inside a list row a drawing item marked as array-bound reads each bound value from an array,
        /// by row number: one item of the row template draws something different on every row.
        /// Outside a list such an item draws a single entry, so pictures that change are always built from rows.
        /// </summary>
        /// <param name="listId">The id of the list, for a list that takes clicks; a click reports its place from the list's corner. Empty for none.</param>
        /// <param name="width">Width of the rows, in pixels.</param>
        /// <param name="rowPixels">The distance from one row to the next, in pixels.</param>
        /// <param name="rows">The number of rows.</param>
        /// <param name="rowCountBind">Name of the bind holding the number of rows.</param>
        public static void BeginRows(StringBuilder json, string listId, float width, float rowPixels, int rows, string rowCountBind)
        {
            json.Append("{\"type\":\"col\",\"label\":null,\"value\":null,\"children\":[")
                .Append("{\"type\":\"row\",\"label\":null,\"value\":null,\"children\":[")
                .Append("{\"type\":\"list\",\"label\":null,\"value\":null")
                .Append(string.IsNullOrEmpty(listId) ? string.Empty : ",\"id\":\"" + listId + "\"")
                .Append(",\"width\":").Append(Number(width + 2 * ListInset))
                .Append(",\"height\":").Append(Number(rows * rowPixels + 2 * ListInset))
                .Append(",\"row_count\":").Append(Bind(rowCountBind))
                .Append(",\"row_height\":").Append(Number(rowPixels - RowGap))
                .Append(",\"border\":false,\"scrollbars\":0,\"row_template\":[[")
                .Append("{\"type\":\"spacer\",\"label\":null,\"value\":null")
                .Append(",\"draw_list_scissor\":false,\"draw_list\":[");
        }

        /// <summary>Closes what <see cref="BeginRows"/> opened.</summary>
        public static void EndRows(StringBuilder json, float width)
        {
            json.Append("]},").Append(Number(width)).Append(",false]]}]}]}");
        }

        /// <summary>
        /// A filled rectangle of a list row, coloured per row.
        /// </summary>
        /// <param name="colors">Name of the bind holding one colour per row.</param>
        public static void AppendRowRect(StringBuilder json, string colors, float x, float y, float width, float height)
        {
            AppendSeparator(json);
            json.Append("{\"type\":7,\"enabled\":true,\"color\":").Append(Bind(colors))
                .Append(",\"fill\":true,\"line_thickness\":1.0,\"order\":1,\"render\":0,\"arrayBinds\":true,\"rect\":")
                .Append(Rect(x, y, width, height))
                .Append('}');
        }

        /// <summary>
        /// A filled rectangle of a list row, of one colour, drawn only on some rows.
        /// </summary>
        /// <param name="shown">Name of the bind holding one true or false per row.</param>
        public static void AppendRowPatch(StringBuilder json, string shown, string color, float x, float y, float width, float height)
        {
            AppendSeparator(json);
            json.Append("{\"type\":7,\"enabled\":").Append(Bind(shown))
                .Append(",\"color\":").Append(color)
                .Append(",\"fill\":true,\"line_thickness\":1.0,\"order\":1,\"render\":0,\"arrayBinds\":true,\"rect\":")
                .Append(Rect(x, y, width, height))
                .Append('}');
        }

        /// <summary>
        /// One of the game's images in a list row, stretched over the rectangle: a different image per row.
        /// An empty image name draws a "missing image" mark, so rows without an image switch the item off.
        /// </summary>
        /// <param name="shown">Name of the bind holding one true or false per row.</param>
        /// <param name="images">Name of the bind holding one resource reference per row.</param>
        public static void AppendRowImage(StringBuilder json, string shown, string images, float x, float y, float width, float height)
        {
            AppendSeparator(json);
            json.Append("{\"type\":5,\"enabled\":").Append(Bind(shown))
                .Append(",\"color\":null,\"fill\":null,\"line_thickness\":null")
                .Append(",\"order\":1,\"render\":0,\"arrayBinds\":true,\"image\":").Append(Bind(images))
                .Append(",\"rect\":").Append(Rect(x, y, width, height))
                .Append(",\"image_aspect\":5,\"image_halign\":0,\"image_valign\":0}");
        }

        /// <summary>
        /// A line of text in a list row: a different text per row.
        /// </summary>
        /// <param name="texts">Name of the bind holding one text per row.</param>
        public static void AppendRowText(StringBuilder json, string texts, float x, float y, float width, float height, string color)
        {
            AppendSeparator(json);
            json.Append("{\"type\":4,\"enabled\":true,\"color\":").Append(color)
                .Append(",\"fill\":null,\"line_thickness\":null,\"order\":1,\"render\":0,\"arrayBinds\":true,\"rect\":")
                .Append(Rect(x, y, width, height))
                .Append(",\"text\":").Append(Bind(texts))
                .Append('}');
        }

        /// <summary>JSON of a text value.</summary>
        public static string Text(string value)
        {
            var text = new StringBuilder((value?.Length ?? 0) + 2);
            text.Append('"');
            foreach (var character in value ?? string.Empty)
            {
                switch (character)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    default:
                        // Game text is single-byte: anything outside printable ASCII is written as an escape.
                        if (character < ' ' || character > '~')
                            text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            text.Append(character);
                        break;
                }
            }

            return text.Append('"').ToString();
        }

        /// <summary>JSON of a rectangle.</summary>
        public static string Rect(float x, float y, float width, float height)
        {
            return "{\"x\":" + Number(x) + ",\"y\":" + Number(y) + ",\"w\":" + Number(width) + ",\"h\":" + Number(height) + "}";
        }

        // Items follow one another inside an array: every item but the first needs a comma before it.
        private static void AppendSeparator(StringBuilder json)
        {
            if (json.Length > 0 && json[json.Length - 1] != '[')
                json.Append(',');
        }
    }
}
