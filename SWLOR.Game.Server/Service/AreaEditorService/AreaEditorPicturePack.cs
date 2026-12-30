using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The map pictures of the base game's tiles, each reduced to a small grid of colours.
    /// The server's copy of the base game has its images removed, so these come from a file
    /// built by <c>tools/AreaEditorStockTilePictures.py</c>, which documents the layout.
    /// </summary>
    public sealed class AreaEditorPicturePack
    {
        private const int HeaderLength = 14;
        private const int MaxSide = 64;
        private const int MaxNameLength = 16;

        private readonly Dictionary<string, int> _offsets;
        private readonly byte[] _pixels;
        private readonly int _side;

        private AreaEditorPicturePack(Dictionary<string, int> offsets, byte[] pixels, int side)
        {
            _offsets = offsets;
            _pixels = pixels;
            _side = side;
        }

        /// <summary>A pack that holds no pictures.</summary>
        public static AreaEditorPicturePack Empty { get; } =
            new AreaEditorPicturePack(new Dictionary<string, int>(), Array.Empty<byte>(), 1);

        /// <summary>The number of pictures held.</summary>
        public int Count => _offsets.Count;

        /// <summary>
        /// Reads a pack. Returns false, and an empty pack, when the data is not a pack this version understands.
        /// </summary>
        public static bool TryRead(Stream stream, out AreaEditorPicturePack pack)
        {
            pack = Empty;
            if (stream == null)
                return false;

            try
            {
                var header = new byte[HeaderLength];
                stream.ReadExactly(header, 0, HeaderLength);
                if (header[0] != (byte)'S' || header[1] != (byte)'W' || header[2] != (byte)'T' || header[3] != (byte)'P' ||
                    header[4] != 1)
                    return false;

                int side = header[5];
                var count = BitConverter.ToInt32(header, 6);
                var length = BitConverter.ToInt32(header, 10);
                var pictureLength = side * side * 3;
                if (side <= 0 || side > MaxSide || count < 0 || length < 0 || (long)count * pictureLength > length)
                    return false;

                var body = new byte[length];
                using (var unpacked = new ZLibStream(stream, CompressionMode.Decompress, true))
                    unpacked.ReadExactly(body, 0, length);

                var names = new string[count];
                var position = 0;
                for (var index = 0; index < count; index++)
                {
                    int nameLength = body[position++];
                    if (nameLength == 0 || nameLength > MaxNameLength)
                        return false;

                    names[index] = Encoding.ASCII.GetString(body, position, nameLength);
                    position += nameLength;
                }

                if (length - position != (long)count * pictureLength)
                    return false;

                var offsets = new Dictionary<string, int>(count, StringComparer.OrdinalIgnoreCase);
                for (var index = 0; index < count; index++)
                    offsets[names[index]] = position + index * pictureLength;

                pack = new AreaEditorPicturePack(offsets, body, side);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException ||
                                              exception is ArgumentException || exception is IndexOutOfRangeException)
            {
                pack = Empty;
                return false;
            }
        }

        /// <summary>
        /// The picture of a map image, or null when the pack does not hold it.
        /// </summary>
        public AreaEditorTilePicture Get(string resref)
        {
            if (string.IsNullOrEmpty(resref) || !_offsets.TryGetValue(resref, out var offset))
                return null;

            return AreaEditorTilePicture.FromRgb(_side, _side, _pixels, offset);
        }
    }
}
