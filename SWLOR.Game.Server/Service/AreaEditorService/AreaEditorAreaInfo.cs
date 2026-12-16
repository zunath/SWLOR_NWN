namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The identity and size of an area as read from its stored JSON.
    /// </summary>
    public sealed class AreaEditorAreaInfo
    {
        public string Name { get; }
        public string Tag { get; }
        public string Tileset { get; }
        public int Width { get; }
        public int Height { get; }

        public AreaEditorAreaInfo(string name, string tag, string tileset, int width, int height)
        {
            Name = name ?? string.Empty;
            Tag = tag ?? string.Empty;
            Tileset = tileset ?? string.Empty;
            Width = width;
            Height = height;
        }
    }
}
