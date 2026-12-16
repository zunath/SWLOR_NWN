namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>What kind of thing a palette entry places.</summary>
    public enum AreaEditorPaletteKind
    {
        /// <summary>A single tile from the tileset's full tile list.</summary>
        Tile = 0,

        /// <summary>A named single-row piece (elevator, doorway and the like).</summary>
        Feature = 1,

        /// <summary>A multi-row block of tiles placed together.</summary>
        Group = 2
    }
}
