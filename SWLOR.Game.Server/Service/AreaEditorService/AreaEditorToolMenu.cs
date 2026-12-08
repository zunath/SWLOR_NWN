using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The menu down the left of the Tiles tab. Its first lines are the kinds of thing a DM places,
    /// each with its own pictures; the rest are the editing tools. One line is in use at a time.
    /// </summary>
    public static class AreaEditorToolMenu
    {
        /// <summary>How many lines, counted from the top, place something.</summary>
        public const int PlaceCount = 5;

        public const string NoAreaReason = "Enter a custom area to edit its tiles.";

        public static IReadOnlyList<AreaEditorToolMenuItem> Items { get; } = new[]
        {
            new AreaEditorToolMenuItem("Terrain", AreaEditorTool.Terrain),
            new AreaEditorToolMenuItem("Roads and Walls", AreaEditorTool.Crosser),
            new AreaEditorToolMenuItem("Tiles", AreaEditorTool.Tile, AreaEditorPaletteKind.Tile),
            new AreaEditorToolMenuItem("Features", AreaEditorTool.Tile, AreaEditorPaletteKind.Feature),
            new AreaEditorToolMenuItem("Groups", AreaEditorTool.Tile, AreaEditorPaletteKind.Group),
            new AreaEditorToolMenuItem("Raise", AreaEditorTool.Raise),
            new AreaEditorToolMenuItem("Lower", AreaEditorTool.Lower),
            new AreaEditorToolMenuItem("Rotate", AreaEditorTool.Rotate),
            new AreaEditorToolMenuItem("Pick", AreaEditorTool.Pick),
            new AreaEditorToolMenuItem("Erase", AreaEditorTool.Erase),
            new AreaEditorToolMenuItem("Copy", AreaEditorTool.Copy),
            new AreaEditorToolMenuItem("Paste", AreaEditorTool.Paste)
        };

        /// <summary>The line that stands for a tool. Only the Tile tool has more than one, told apart by the kind.</summary>
        public static int IndexOf(AreaEditorTool tool, AreaEditorPaletteKind kind)
        {
            for (var index = 0; index < Items.Count; index++)
            {
                var item = Items[index];
                if (item.Tool == tool && (tool != AreaEditorTool.Tile || item.Kind == kind))
                    return index;
            }

            return 0;
        }

        /// <summary>Why a tileset cannot use a line, or nothing when it can.</summary>
        public static string WhyUnavailable(AreaEditorToolMenuItem item, AreaEditorTileset tileset)
        {
            if (tileset == null)
                return NoAreaReason;

            switch (item.Tool)
            {
                case AreaEditorTool.Terrain:
                    return tileset.Terrains.Count > 0 ? string.Empty : "This tileset has no terrains to paint.";
                case AreaEditorTool.Crosser:
                    return tileset.Crossers.Count > 0 ? string.Empty : "This tileset has no roads or walls.";
                case AreaEditorTool.Tile:
                    return tileset.Entries.Any(entry => entry.Kind == item.Kind)
                        ? string.Empty
                        : $"This tileset has no {item.Label.ToLowerInvariant()}.";
                case AreaEditorTool.Raise:
                case AreaEditorTool.Lower:
                    return tileset.CanChangeHeight ? string.Empty : "This tileset has no ground height to change.";
                default:
                    return string.Empty;
            }
        }

        public static bool IsAvailable(AreaEditorToolMenuItem item, AreaEditorTileset tileset)
        {
            return WhyUnavailable(item, tileset).Length == 0;
        }

        /// <summary>The first line a tileset can use, or nothing when it can use none.</summary>
        public static AreaEditorToolMenuItem FirstAvailable(AreaEditorTileset tileset)
        {
            return Items.FirstOrDefault(item => IsAvailable(item, tileset));
        }
    }
}
