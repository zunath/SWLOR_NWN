using System;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A tile's map picture reduced to a small grid of colours, north at the top.
    /// The game client cannot turn an image, so a turned tile is drawn from these colours instead.
    /// </summary>
    public sealed class AreaEditorTilePicture
    {
        /// <summary>Colours per side.</summary>
        public const int Size = 32;

        // How far the colours of a turned picture may differ from the unturned one and still look the same.
        private const int SameLookBlocks = 4;
        private const double SameLookMeanDifference = 10;
        private const int SameLookLargestDifference = 30;

        private readonly byte[] _rgb;
        private readonly bool[] _looksSameTurned = new bool[4];

        private AreaEditorTilePicture(byte[] rgb)
        {
            _rgb = rgb;
            _looksSameTurned[0] = true;
            for (var orientation = 1; orientation < 4; orientation++)
                _looksSameTurned[orientation] = CompareTurned(orientation);
        }

        /// <summary>
        /// Builds a picture from RGBA bytes, four per pixel, rows from the top. Returns null for an unusable image.
        /// </summary>
        public static AreaEditorTilePicture FromRgba(int width, int height, byte[] rgba)
        {
            return FromPixels(width, height, rgba, 0, 4);
        }

        /// <summary>
        /// Builds a picture from RGB bytes, three per pixel, rows from the top, starting at an offset.
        /// Returns null for an unusable image.
        /// </summary>
        public static AreaEditorTilePicture FromRgb(int width, int height, byte[] rgb, int offset)
        {
            return FromPixels(width, height, rgb, offset, 3);
        }

        private static AreaEditorTilePicture FromPixels(int width, int height, byte[] pixels, int start, int bytesPerPixel)
        {
            if (width <= 0 || height <= 0 || pixels == null || start < 0 ||
                pixels.Length - start < (long)width * height * bytesPerPixel)
                return null;

            var rgb = new byte[Size * Size * 3];
            for (var y = 0; y < Size; y++)
            {
                var top = y * height / Size;
                var bottom = Math.Max(top + 1, (y + 1) * height / Size);
                for (var x = 0; x < Size; x++)
                {
                    var left = x * width / Size;
                    var right = Math.Max(left + 1, (x + 1) * width / Size);
                    long red = 0, green = 0, blue = 0;
                    for (var sourceY = top; sourceY < bottom; sourceY++)
                    {
                        for (var sourceX = left; sourceX < right; sourceX++)
                        {
                            var offset = start + (sourceY * width + sourceX) * bytesPerPixel;
                            red += pixels[offset];
                            green += pixels[offset + 1];
                            blue += pixels[offset + 2];
                        }
                    }

                    var count = (bottom - top) * (right - left);
                    var target = (y * Size + x) * 3;
                    rgb[target] = (byte)(red / count);
                    rgb[target + 1] = (byte)(green / count);
                    rgb[target + 2] = (byte)(blue / count);
                }
            }

            return new AreaEditorTilePicture(rgb);
        }

        /// <summary>
        /// True when the picture turned by this many quarter turns looks the same as it does unturned,
        /// so the game's own image can be shown for the turned tile.
        /// </summary>
        public bool LooksSameTurned(int orientation)
        {
            return _looksSameTurned[orientation & 3];
        }

        /// <summary>
        /// The colour of one block of the picture after turning it counter-clockwise by a number of quarter turns.
        /// </summary>
        /// <param name="orientation">Quarter turns, counter-clockwise.</param>
        /// <param name="blocks">Blocks per side: a divisor of <see cref="Size"/>.</param>
        /// <param name="column">Block column, from the west.</param>
        /// <param name="row">Block row, from the north.</param>
        public (byte R, byte G, byte B) GetBlock(int orientation, int blocks, int column, int row)
        {
            if (blocks <= 0 || Size % blocks != 0)
                throw new ArgumentOutOfRangeException(nameof(blocks));
            if (column < 0 || column >= blocks || row < 0 || row >= blocks)
                throw new ArgumentOutOfRangeException(nameof(column));

            var side = Size / blocks;
            int red = 0, green = 0, blue = 0;
            for (var y = row * side; y < (row + 1) * side; y++)
            {
                for (var x = column * side; x < (column + 1) * side; x++)
                {
                    var (sourceX, sourceY) = Unturn(orientation, x, y);
                    var offset = (sourceY * Size + sourceX) * 3;
                    red += _rgb[offset];
                    green += _rgb[offset + 1];
                    blue += _rgb[offset + 2];
                }
            }

            var count = side * side;
            return ((byte)(red / count), (byte)(green / count), (byte)(blue / count));
        }

        // Where a pixel of the turned picture comes from in the unturned one.
        private static (int X, int Y) Unturn(int orientation, int x, int y)
        {
            switch (orientation & 3)
            {
                case 1: return (Size - 1 - y, x);
                case 2: return (Size - 1 - x, Size - 1 - y);
                case 3: return (y, Size - 1 - x);
                default: return (x, y);
            }
        }

        private bool CompareTurned(int orientation)
        {
            long total = 0;
            var largest = 0;
            for (var row = 0; row < SameLookBlocks; row++)
            {
                for (var column = 0; column < SameLookBlocks; column++)
                {
                    var plain = GetBlock(0, SameLookBlocks, column, row);
                    var turned = GetBlock(orientation, SameLookBlocks, column, row);
                    var red = Math.Abs(plain.R - turned.R);
                    var green = Math.Abs(plain.G - turned.G);
                    var blue = Math.Abs(plain.B - turned.B);
                    total += Math.Max(red, Math.Max(green, blue));
                    largest = Math.Max(largest, Math.Max(red, Math.Max(green, blue)));
                }
            }

            return total / (double)(SameLookBlocks * SameLookBlocks) < SameLookMeanDifference &&
                   largest < SameLookLargestDifference;
        }
    }
}
