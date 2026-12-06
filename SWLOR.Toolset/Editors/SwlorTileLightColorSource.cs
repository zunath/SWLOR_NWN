using System.Globalization;
using Avalonia.Media;
using Nwn.Toolset.Avalonia.Areas.Tiles;
using SWLOR.Toolset.Domain.GameData.TwoDa;

namespace SWLOR.Toolset.Editors
{
    /// <summary>
    /// The tile inspector's light colours from the active lightcolor.2da. The swatch uses the
    /// TOOLSETRED/GREEN/BLUE columns (0 to 1), as the Aurora toolset did, and falls back to the
    /// in-game RED/GREEN/BLUE intensities (up to 2) halved when a table lacks them.
    /// </summary>
    /// <remarks>
    /// The table is read again after the 2DA stack reloads, so an area opened after a hak rebuild
    /// shows the new colours. A missing table offers no colours, and the slots show their stored
    /// numbers.
    /// </remarks>
    public sealed class SwlorTileLightColorSource : ITileLightColorSource
    {
        private const string TableName = "lightcolor";

        private readonly TwoDaService _twoDa;
        private IReadOnlyList<TileLightColor>? _colors;

        public SwlorTileLightColorSource(TwoDaService twoDa)
        {
            _twoDa = twoDa ?? throw new ArgumentNullException(nameof(twoDa));
            _twoDa.TablesReloaded += () => _colors = null;
        }

        public IReadOnlyList<TileLightColor> GetColors() => _colors ??= Build();

        private IReadOnlyList<TileLightColor> Build()
        {
            if (!_twoDa.TryGetTable(TableName, out var table) || table == null)
                return Array.Empty<TileLightColor>();

            var hasToolset = table.HasColumn("TOOLSETRED") && table.HasColumn("TOOLSETGREEN") &&
                             table.HasColumn("TOOLSETBLUE");
            var red = hasToolset ? "TOOLSETRED" : "RED";
            var green = hasToolset ? "TOOLSETGREEN" : "GREEN";
            var blue = hasToolset ? "TOOLSETBLUE" : "BLUE";
            var scale = hasToolset ? 1.0 : 0.5;

            var colors = new List<TileLightColor>(table.RowCount);
            for (var row = 0; row < table.RowCount; row++)
            {
                var label = table.HasColumn("LABEL") ? table.GetString(row, "LABEL") : null;
                colors.Add(new TileLightColor(
                    row,
                    string.IsNullOrWhiteSpace(label) ? row.ToString(CultureInfo.InvariantCulture) : label,
                    Color.FromRgb(
                        Channel(table, row, red, scale),
                        Channel(table, row, green, scale),
                        Channel(table, row, blue, scale))));
            }

            return colors;
        }

        private static byte Channel(TwoDaTable table, int row, string column, double scale)
        {
            var text = table.HasColumn(column) ? table.GetString(row, column) : null;
            var value = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 0.0;
            return (byte)Math.Round(Math.Clamp(value * scale, 0.0, 1.0) * 255.0);
        }
    }
}
