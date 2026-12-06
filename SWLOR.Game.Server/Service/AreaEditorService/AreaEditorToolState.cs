namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// One DM's current tool choices. Shared by the editor window, the map window and
    /// ground clicks, so all three paint the same thing.
    /// </summary>
    public sealed class AreaEditorToolState
    {
        public AreaEditorTool Tool { get; set; } = AreaEditorTool.Terrain;
        public AreaEditorBrush Brush { get; set; } = AreaEditorBrush.Corner;

        // The terrain painted by the Terrain tool.
        public string Terrain { get; set; } = string.Empty;

        // The road, stream or wall drawn by the Crosser tool. Empty erases.
        public string Crosser { get; set; } = string.Empty;

        // The tile, feature or group stamped by the Tile tool.
        public AreaEditorPaletteEntry Entry { get; set; }

        // Quarter turns counter-clockwise applied to a single stamped tile.
        public int Orientation { get; set; }

        // Tiles copied by the Copy tool, stamped by the Paste tool.
        public AreaEditorClipboard Clipboard { get; set; }

        // The first corner of a copy in progress; the second click completes it.
        public bool HasCopyAnchor { get; set; }
        public int CopyAnchorCol { get; set; }
        public int CopyAnchorRow { get; set; }

        // The outside end of a link being made: a spot in a regular area, marked before the inside end.
        public bool HasPendingLink { get; set; }
        public string PendingLinkAreaResref { get; set; } = string.Empty;
        public float PendingLinkX { get; set; }
        public float PendingLinkY { get; set; }
        public float PendingLinkZ { get; set; }
        public float PendingLinkFacing { get; set; }
    }
}
