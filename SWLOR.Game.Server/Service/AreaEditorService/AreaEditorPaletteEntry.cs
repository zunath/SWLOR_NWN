using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>One pickable palette item: a tile, a feature or a group stamp.</summary>
    public sealed class AreaEditorPaletteEntry
    {
        /// <summary>Display name.</summary>
        public string Label { get; set; }

        /// <summary>Tile, feature or group.</summary>
        public AreaEditorPaletteKind Kind { get; set; }

        /// <summary>Footprint width in cells.</summary>
        public int Columns { get; set; }

        /// <summary>Footprint height in cells.</summary>
        public int Rows { get; set; }

        /// <summary>Tile ids, row-major (slot = localRow * Columns + localColumn). A slot of -1 is left alone.</summary>
        public IReadOnlyList<int> TileIds { get; set; }

        /// <summary>Lower-cased ImageMap2D of the first non-negative tile, or empty when there is none.</summary>
        public string Icon { get; set; }
    }
}
