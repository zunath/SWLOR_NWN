namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The three module source files that make up one area, as text ready to write under
    /// Module/are, Module/git and Module/gic.
    /// </summary>
    public sealed class AreaEditorModuleFiles
    {
        public string Are { get; }
        public string Git { get; }
        public string Gic { get; }

        public AreaEditorModuleFiles(string are, string git, string gic)
        {
            Are = are;
            Git = git;
            Gic = gic;
        }
    }
}
