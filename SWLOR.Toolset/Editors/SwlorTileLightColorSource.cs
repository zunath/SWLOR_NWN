using System.Globalization;
using Avalonia.Media;
using Nwn.Toolset.Avalonia.Areas.Tiles;
using SWLOR.Toolset.Domain.GameData.Lookups;
using SWLOR.Toolset.Domain.GameData.TwoDa;
using TwoDaChoicePolicy = Nwn.Authoring.Resources.TwoDaChoicePolicy;

namespace SWLOR.Toolset.Editors
{
    /// <summary>
    /// The tile inspector's light colours from the active lightcolor.2da. The swatch uses the
    /// TOOLSETRED/GREEN/BLUE columns (0 to 1), as the Aurora toolset did, and falls back to the
    /// in-game RED/GREEN/BLUE intensities (up to 2) halved when a table lacks them.
    /// </summary>
    /// <remarks>
    /// Rows go through <see cref="TwoDaChoicePolicy"/> with the columns
    /// <see cref="TwoDaLookupTables.LightColor"/> requires, keeping their row ids: a placeholder or
    /// DELETED label, or an intensity that is blank or not a number, is not offered. A table
    /// without the label or intensity columns offers no colours, so the slots show their stored
    /// numbers. The table is read again after the 2DA stack reloads, so an area opened after a hak
    /// rebuild shows the new colours.
    /// </remarks>
    public sealed class SwlorTileLightColorSource : ITileLightColorSource
    {
        private static readonly string[] ToolsetColumns = ["TOOLSETRED", "TOOLSETGREEN", "TOOLSETBLUE"];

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
            var definition = TwoDaLookupTables.LightColor;
            var required = definition.RequiredColumns ?? Array.Empty<string>();
            if (!_twoDa.TryGetTable(definition.TableName, out var table) || table == null ||
                !table.HasColumn(definition.LabelColumn) || required.Any(column => !table.HasColumn(column)))
            {
                return Array.Empty<TileLightColor>();
            }

            var hasToolset = ToolsetColumns.All(table.HasColumn);
            var colors = new List<TileLightColor>(table.RowCount);
            for (var row = 0; row < table.RowCount; row++)
            {
                var label = table.GetString(row, definition.LabelColumn);
                if (!TwoDaChoicePolicy.IsSelectableLabel(label) ||
                    !TryReadChannels(table, row, required, out var intensities))
                {
                    continue;
                }

                // The swatch prefers the toolset colour and falls back to the halved intensity.
                var swatch = hasToolset && TryReadChannels(table, row, ToolsetColumns, out var toolset)
                    ? (toolset, Scale: 1.0)
                    : (intensities, Scale: 0.5);
                colors.Add(new TileLightColor(
                    row,
                    label!.Trim(),
                    Color.FromRgb(
                        ToByte(swatch.Item1[0], swatch.Scale),
                        ToByte(swatch.Item1[1], swatch.Scale),
                        ToByte(swatch.Item1[2], swatch.Scale))));
            }

            return colors;
        }

        private static bool TryReadChannels(TwoDaTable table, int row, IReadOnlyList<string> columns, out double[] values)
        {
            values = new double[columns.Count];
            for (var i = 0; i < columns.Count; i++)
            {
                var text = table.GetString(row, columns[i]);
                if (!TwoDaChoicePolicy.IsSelectableLabel(text) ||
                    !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static byte ToByte(double value, double scale) =>
            (byte)Math.Round(Math.Clamp(value * scale, 0.0, 1.0) * 255.0);
    }
}
