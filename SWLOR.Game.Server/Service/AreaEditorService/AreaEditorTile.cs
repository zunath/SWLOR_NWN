namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// One placed cell of an area: the tileset tile id, its quarter-turn orientation (0-3, counter-clockwise)
    /// and its base height level.
    /// </summary>
    public readonly record struct AreaEditorTile(int TileId, int Orientation, int Height);
}
