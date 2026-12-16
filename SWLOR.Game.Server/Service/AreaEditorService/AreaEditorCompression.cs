using System.IO;
using System.IO.Compression;
using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Packs area JSON for storage. A 32x32 area is about half a megabyte of JSON and
    /// compresses to a few tens of kilobytes.
    /// </summary>
    public static class AreaEditorCompression
    {
        /// <summary>
        /// Gzips the text and returns it base64 encoded. Empty input gives an empty string.
        /// </summary>
        public static string Compress(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;

            var bytes = Encoding.UTF8.GetBytes(text);
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
            {
                gzip.Write(bytes, 0, bytes.Length);
            }

            return Convert.ToBase64String(output.ToArray());
        }

        /// <summary>
        /// Reverses <see cref="Compress"/>. Returns an empty string when the input is empty or damaged.
        /// </summary>
        public static string Decompress(string packed)
        {
            if (string.IsNullOrEmpty(packed)) return string.Empty;

            try
            {
                using var input = new MemoryStream(Convert.FromBase64String(packed));
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip, Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidDataException || ex is IOException)
            {
                return string.Empty;
            }
        }
    }
}
