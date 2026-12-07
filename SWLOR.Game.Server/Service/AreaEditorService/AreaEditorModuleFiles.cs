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

        /// <summary>
        /// Whether the game's character set holds every character of a text. A character it lacks cannot
        /// be shown in game or written to a module source file: it would be stored as a question mark.
        /// </summary>
        public static bool CanEncode(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;

            try
            {
                StrictTextEncoding.GetByteCount(text);
                return true;
            }
            catch (EncoderFallbackException)
            {
                return false;
            }
        }

        private static readonly Encoding StrictTextEncoding = CreateTextEncoding(true);

        private static Encoding CreateTextEncoding()
        {
            return CreateTextEncoding(false);
        }

        private static Encoding CreateTextEncoding(bool strict)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return strict
                ? Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
                : Encoding.GetEncoding(1252);
        }
    }
}
