namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// One line of the Tiles tab's menu: a kind of thing to place, or an editing tool.
    /// </summary>
    public sealed class AreaEditorToolMenuItem
    {
        public AreaEditorToolMenuItem(
            string label, AreaEditorTool tool, AreaEditorPaletteKind kind = AreaEditorPaletteKind.Tile)
        {
            Label = label;
            Tool = tool;
            Kind = kind;
        }

        /// <summary>The text on the menu button.</summary>
        public string Label { get; }

        /// <summary>What a click on the ground or the map does while this line is chosen.</summary>
        public AreaEditorTool Tool { get; }

        /// <summary>For the Tile tool, which of its lists this line shows: tiles, features or groups.</summary>
        public AreaEditorPaletteKind Kind { get; }

        /// <summary>True when the line offers pictures to choose from.</summary>
        public bool HasChoices =>
            Tool == AreaEditorTool.Terrain || Tool == AreaEditorTool.Crosser || Tool == AreaEditorTool.Tile;
    }
}
