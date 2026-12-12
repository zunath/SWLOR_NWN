using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// One DM's current tool choices. Shared by the editor window, the map window and
    /// ground clicks, so all three paint the same thing.
    /// </summary>
    public sealed class AreaEditorToolState
    {
        private AreaEditorTool _tool = AreaEditorTool.Terrain;

        /// <summary>
        /// What a click on the ground or the map does. Choosing a placing tool also shows its pictures.
        /// </summary>
        public AreaEditorTool Tool
        {
            get => _tool;
            set
            {
                _tool = value;
                if (AreaEditorToolMenu.Places(value))
                    PlaceTool = value;
            }
        }

        /// <summary>
        /// The placing tool whose pictures the window shows. An editing tool leaves it alone, so the pictures
        /// stay up while the ground is raised or a tile is turned, and a click on one goes back to placing.
        /// </summary>
        public AreaEditorTool PlaceTool { get; private set; } = AreaEditorTool.Terrain;

        public AreaEditorBrush Brush { get; set; } = AreaEditorBrush.Corner;

        /// <summary>
        /// The loaded custom area the DM opened the map of without standing in it, by saved-area Id.
        /// The map and the tile tools work on it until the DM walks into a custom area or it is unloaded.
        /// Empty when none was opened: the tools then work on the area the DM stands in.
        /// </summary>
        public string OutsideAreaId { get; set; } = string.Empty;

        // The terrain painted by the Terrain tool.
        public string Terrain { get; set; } = string.Empty;

        // The road, stream or wall drawn by the Crosser tool. Empty erases.
        public string Crosser { get; set; } = string.Empty;

        // Which of the Tile tool's lists is in use: tiles, features or groups.
        public AreaEditorPaletteKind TileKind { get; set; } = AreaEditorPaletteKind.Tile;

        // The choice made in each of those lists, so going back to a list finds its choice again.
        private readonly Dictionary<AreaEditorPaletteKind, AreaEditorPaletteEntry> _entries = new();

        /// <summary>
        /// The tile, feature or group stamped by the Tile tool: the choice of the list in use.
        /// Setting one moves the tool to that entry's list.
        /// </summary>
        public AreaEditorPaletteEntry Entry
        {
            get => _entries.TryGetValue(TileKind, out var entry) ? entry : null;
            set
            {
                if (value == null)
                {
                    _entries.Remove(TileKind);
                    return;
                }

                TileKind = value.Kind;
                _entries[value.Kind] = value;
            }
        }

        /// <summary>Forgets every choice that is not one of a tileset's entries.</summary>
        public void KeepOnlyEntriesOf(IReadOnlyCollection<AreaEditorPaletteEntry> entries)
        {
            foreach (var kind in _entries.Keys.ToList())
            {
                if (!entries.Contains(_entries[kind]))
                    _entries.Remove(kind);
            }
        }

        // Quarter turns counter-clockwise applied to a single stamped tile.
        public int Orientation { get; set; }

        // Tiles copied by the Copy tool, stamped by the Paste tool.
        public AreaEditorClipboard Clipboard { get; set; }

        // The first corner of a copy in progress, and the area it was set in; the second click completes it.
        private bool _hasCopyAnchor;
        private string _copyAnchorAreaId = string.Empty;
        private int _copyAnchorCol;
        private int _copyAnchorRow;

        // The outside end of a link being made: a spot in a regular area, marked before the inside end.
        public bool HasPendingLink { get; set; }
        public string PendingLinkId { get; set; } = string.Empty;
        public string PendingLinkAreaResref { get; set; } = string.Empty;
        public float PendingLinkX { get; set; }
        public float PendingLinkY { get; set; }
        public float PendingLinkZ { get; set; }
        public float PendingLinkFacing { get; set; }

        /// <summary>
        /// Records a click of the Copy tool. The first click sets a corner; the second, in the same area,
        /// completes the rectangle. A click in another area starts over there, because a rectangle
        /// cannot span two areas.
        /// </summary>
        /// <returns>True when this click completed a rectangle; the first corner is then returned.</returns>
        public bool TakeCopyCorner(string areaId, int col, int row, out int anchorCol, out int anchorRow)
        {
            if (_hasCopyAnchor && _copyAnchorAreaId == areaId)
            {
                _hasCopyAnchor = false;
                anchorCol = _copyAnchorCol;
                anchorRow = _copyAnchorRow;
                return true;
            }

            _hasCopyAnchor = true;
            _copyAnchorAreaId = areaId ?? string.Empty;
            _copyAnchorCol = col;
            _copyAnchorRow = row;
            anchorCol = col;
            anchorRow = row;
            return false;
        }
    }
}
