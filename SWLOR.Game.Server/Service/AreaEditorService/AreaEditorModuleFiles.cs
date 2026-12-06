using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The three module source files that make up one area, as text ready to write under
    /// Module/are, Module/git and Module/gic.
    /// </summary>
    public sealed class AreaEditorModuleFiles
    {
        /// <summary>
        /// How the files are written: module source files store text as single Windows-1252 bytes, the
        /// game's own character set, never UTF-8. Latin-1 would not do: it lacks letters such as the "oe" ligature.
        /// </summary>
        public static Encoding TextEncoding { get; } = CreateTextEncoding();

        public string Are { get; }
        public string Git { get; }
        public string Gic { get; }

        public AreaEditorModuleFiles(string are, string git, string gic)
        {
            Are = are;
            Git = git;
            Gic = gic;
        }

        private static Encoding CreateTextEncoding()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252);
        }
    }
}
