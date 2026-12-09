namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What a click on the ground or the map does while editing tiles.
    /// </summary>
    public enum AreaEditorTool
    {
        Terrain = 0,
        Crosser = 1,
        Raise = 2,
        Lower = 3,
        Tile = 4,
        Rotate = 5,
        Pick = 6,
        Erase = 7,
        Copy = 8,
        Paste = 9
    }
}
