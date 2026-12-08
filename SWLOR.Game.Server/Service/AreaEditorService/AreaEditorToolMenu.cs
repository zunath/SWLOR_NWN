using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The menu down the left of the Tiles tab. Its first lines are the kinds of thing a DM places,
    /// each with its own pictures; the rest are the editing tools. One placing line is always shown
    /// pressed: its pictures fill the window. While an editing tool is in use its line is pressed too,
    /// and the pictures stay up.
    /// </summary>
    public static class AreaEditorToolMenu
    {
        /// <summary>How many lines, counted from the top, place something.</summary>
        public const int PlaceCount = 5;

        public const string NoAreaReason = "Enter a custom area, or use Map on the Areas tab.";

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

        /// <summary>True for the tools that place something chosen from pictures: a terrain, a road or wall, a tile.</summary>
        public static bool Places(AreaEditorTool tool)
        {
            return tool == AreaEditorTool.Terrain || tool == AreaEditorTool.Crosser || tool == AreaEditorTool.Tile;
        }

        /// <summary>The placing line whose pictures a DM's window shows.</summary>
        public static int ShownIndex(AreaEditorToolState state)
        {
            return IndexOf(state.PlaceTool, state.TileKind);
        }

        /// <summary>
        /// Whether a line shows as pressed: the placing line whose pictures are up, and the editing tool
        /// in use when there is one.
        /// </summary>
        public static bool IsPressed(int index, AreaEditorToolState state)
        {
            return index == ShownIndex(state) || index == IndexOf(state.Tool, state.TileKind);
        }

        /// <summary>
        /// Applies a click on a line. A placing line shows its pictures and places from them. An editing
        /// tool is taken up, and a second click on it puts it away again, back to placing.
        /// </summary>
        public static void Click(AreaEditorToolState state, AreaEditorToolMenuItem item)
        {
            if (state == null || item == null)
                return;

            if (!Places(item.Tool) && state.Tool == item.Tool)
            {
                state.Tool = state.PlaceTool;
                return;
            }

            state.Tool = item.Tool;
            if (item.Tool == AreaEditorTool.Tile)
                state.TileKind = item.Kind;
        }

        /// <summary>
        /// The placing lines in the order a search lists what it finds: named things first, and the
        /// tileset's single tiles, the longest list, last.
        /// </summary>
        public static IReadOnlyList<AreaEditorToolMenuItem> SearchOrder { get; } = Items
            .Take(PlaceCount)
            .OrderBy(item => item.Tool == AreaEditorTool.Tile && item.Kind == AreaEditorPaletteKind.Tile ? 1 : 0)
            .ToArray();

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
