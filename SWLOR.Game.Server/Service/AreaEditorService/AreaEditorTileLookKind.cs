namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>How a placed tile is drawn on the Area Editor's map and preview.</summary>
    public enum AreaEditorTileLookKind
    {
        /// <summary>The game's own map image of the tile.</summary>
        Image = 0,

        /// <summary>Blocks of colour taken from the tile's map image, turned to the tile's facing.</summary>
        Mosaic = 1,

        /// <summary>One colour worked out from the tile's terrains: the tile has no readable map image.</summary>
        Flat = 2
    }
}
