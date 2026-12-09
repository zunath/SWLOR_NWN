namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// One choice in an Area Editor list: a game data row and the name shown for it.
    /// </summary>
    public sealed class AreaEditorOption
    {
        public int Id { get; }
        public string Name { get; }

        public AreaEditorOption(int id, string name)
        {
            Id = id;
            Name = name ?? string.Empty;
        }
    }
}
