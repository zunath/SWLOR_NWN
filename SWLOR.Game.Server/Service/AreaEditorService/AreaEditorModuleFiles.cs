using System.IO;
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
        /// Writes the three files into a folder so that the folder always holds one whole export. The
        /// files are written beside the folder first and take its place only when every one was written:
        /// when a write fails, an earlier export in the folder is left as it was.
        /// </summary>
        /// <param name="folder">The export's own folder. Whatever it held is replaced.</param>
        /// <param name="resref">The file name each of the three files starts with.</param>
        /// <param name="write">Writes one file, given its path and text. Leave out to write it in <see cref="TextEncoding"/>.</param>
        public void WriteTo(string folder, string resref, Action<string, string> write = null)
        {
            write ??= (path, text) => File.WriteAllText(path, text, TextEncoding);
            var staging = folder + ".new";
            var previous = folder + ".old";

            // What a stop in the middle of an earlier swap left behind.
            if (!Directory.Exists(folder) && Directory.Exists(previous)) Directory.Move(previous, folder);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);

            Directory.CreateDirectory(staging);
            try
            {
                write(Path.Combine(staging, resref + ".are.json"), Are);
                write(Path.Combine(staging, resref + ".git.json"), Git);
                write(Path.Combine(staging, resref + ".gic.json"), Gic);
            }
            catch
            {
                TryDelete(staging);
                throw;
            }

            var replaces = Directory.Exists(folder);
            if (replaces)
            {
                TryDelete(previous);
                Directory.Move(folder, previous);
            }

            try
            {
                Directory.Move(staging, folder);
            }
            catch
            {
                if (replaces) Directory.Move(previous, folder);
                TryDelete(staging);
                throw;
            }

            // The new export is in place; a leftover copy of the old one harms nothing.
            if (replaces) TryDelete(previous);
        }

        private static void TryDelete(string folder)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
            }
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
