namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>One cell rewritten by an edit, with the tile it held before and the tile it holds after.</summary>
    public readonly record struct AreaEditorTileChange(int Col, int Row, AreaEditorTile Before, AreaEditorTile After)
    {
        /// <summary>The change that undoes this one (Before and After swapped).</summary>
        public AreaEditorTileChange Reverse()
        {
            return new AreaEditorTileChange(Col, Row, After, Before);
        }
    }
}
