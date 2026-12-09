using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// Writes binding lists as JSON text so the server parses each list in one engine call.
    /// Building a list one JsonArrayInsert at a time copies the array on every insert, which made
    /// the appearance editor's 240-entry part lists cost tens of milliseconds each.
    /// Strings outside printable ASCII return false so the caller keeps the engine's own string
    /// encoding for them.
    /// </summary>
    public static class GuiJsonArrayText
    {
        public static string FromInts(IEnumerable<int> values)
        {
            var text = new StringBuilder("[");
            foreach (var value in values)
            {
                if (text.Length > 1)
                    text.Append(',');
                text.Append(value.ToString(CultureInfo.InvariantCulture));
            }
            return text.Append(']').ToString();
        }

        public static string FromBools(IEnumerable<bool> values)
        {
            var text = new StringBuilder("[");
            foreach (var value in values)
            {
                if (text.Length > 1)
                    text.Append(',');
                text.Append(value ? "true" : "false");
            }
            return text.Append(']').ToString();
        }

        public static bool TryFromStrings(IEnumerable<string> values, out string json)
        {
            var text = new StringBuilder("[");
            foreach (var value in values)
            {
                if (text.Length > 1)
                    text.Append(',');
                if (!TryAppendString(text, value))
                {
                    json = null;
                    return false;
                }
            }
            json = text.Append(']').ToString();
            return true;
        }

        public static bool TryFromComboEntries(IEnumerable<GuiComboEntry> entries, out string json)
        {
            var text = new StringBuilder("[");
            foreach (var entry in entries)
            {
                if (text.Length > 1)
                    text.Append(',');
                text.Append('[');
                if (entry == null || !TryAppendString(text, entry.Label))
                {
                    json = null;
                    return false;
                }
                text.Append(',').Append(entry.Value.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            json = text.Append(']').ToString();
            return true;
        }

        private static bool TryAppendString(StringBuilder text, string value)
        {
            if (value == null)
                return false;
            text.Append('"');
            foreach (var character in value)
            {
                if (character < ' ' || character > '~')
                    return false;
                if (character is '"' or '\\')
                    text.Append('\\');
                text.Append(character);
            }
            text.Append('"');
            return true;
        }
    }
}
