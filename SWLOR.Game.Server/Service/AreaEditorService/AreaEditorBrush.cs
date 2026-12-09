namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// How much ground the terrain and height tools change per click.
    /// </summary>
    public enum AreaEditorBrush
    {
        // The single tile corner nearest the click.
        Corner = 0,
        // All four corners of the clicked tile.
        Tile = 1
    }
}
