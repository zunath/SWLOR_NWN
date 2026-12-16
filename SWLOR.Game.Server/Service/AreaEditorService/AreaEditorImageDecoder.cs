using System;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Decodes the image files tilesets use for their map pictures: TGA, and DDS in both the standard and the
    /// BioWare layout. Decoding never throws; a file it cannot read reports false.
    /// </summary>
    public static class AreaEditorImageDecoder
    {
        // Larger than any map picture; a header claiming more is treated as damaged.
        private const int MaxSide = 2048;

        /// <summary>
        /// Decodes an image to RGBA bytes, four per pixel, rows from the top of the picture as the game shows it.
        /// </summary>
        public static bool TryDecode(byte[] data, out int width, out int height, out byte[] rgba)
        {
            width = 0;
            height = 0;
            rgba = null;
            if (data == null || data.Length < 18)
                return false;

            try
            {
                if (data[0] == (byte)'D' && data[1] == (byte)'D' && data[2] == (byte)'S' && data[3] == (byte)' ')
                    return TryDecodeStandardDds(data, out width, out height, out rgba);

                if (LooksLikeBioWareDds(data))
                    return TryDecodeBioWareDds(data, out width, out height, out rgba);

                return TryDecodeTga(data, out width, out height, out rgba);
            }
            catch (Exception)
            {
                width = 0;
                height = 0;
                rgba = null;
                return false;
            }
        }

        private static bool IsValidSize(int width, int height)
        {
            return width > 0 && height > 0 && width <= MaxSide && height <= MaxSide;
        }

        private static int ReadInt32(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
        }

        private static int ReadUInt16(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8);
        }

        // BioWare DDS: width, height, channel count (3 or 4), data size, then a float; no magic number.
        private static bool LooksLikeBioWareDds(byte[] data)
        {
            if (data.Length < 20)
                return false;

            var width = ReadInt32(data, 0);
            var height = ReadInt32(data, 4);
            var channels = ReadInt32(data, 8);
            if (!IsValidSize(width, height) || (channels != 3 && channels != 4))
                return false;

            // Both sides are powers of two, which no TGA header matches by accident with these channel values.
            return (width & (width - 1)) == 0 && (height & (height - 1)) == 0 &&
                   data.Length >= 20 + BlockBytes(width, height, channels == 3 ? 8 : 16);
        }

        private static int BlockBytes(int width, int height, int bytesPerBlock)
        {
            return ((width + 3) / 4) * ((height + 3) / 4) * bytesPerBlock;
        }

        private static bool TryDecodeBioWareDds(byte[] data, out int width, out int height, out byte[] rgba)
        {
            width = ReadInt32(data, 0);
            height = ReadInt32(data, 4);
            var channels = ReadInt32(data, 8);
            rgba = new byte[width * height * 4];
            DecodeBlocks(data, 20, width, height, channels == 4, rgba);
            FlipRows(rgba, width, height);
            return true;
        }

        private static bool TryDecodeStandardDds(byte[] data, out int width, out int height, out byte[] rgba)
        {
            width = 0;
            height = 0;
            rgba = null;
            if (data.Length < 128)
                return false;

            height = ReadInt32(data, 12);
            width = ReadInt32(data, 16);
            if (!IsValidSize(width, height))
                return false;

            var formatFlags = ReadInt32(data, 80);
            var fourCc = ReadInt32(data, 84);
            rgba = new byte[width * height * 4];

            const int FourCcFlag = 0x4;
            if ((formatFlags & FourCcFlag) != 0)
            {
                // DXT3 and DXT5 put eight bytes of alpha before each colour block; DXT1 has the colour block alone.
                bool alphaBlock;
                switch (fourCc)
                {
                    case 0x31545844: alphaBlock = false; break; // "DXT1"
                    case 0x33545844: alphaBlock = true; break; // "DXT3"
                    case 0x35545844: alphaBlock = true; break; // "DXT5"
                    default: return false;
                }

                if (data.Length < 128 + BlockBytes(width, height, alphaBlock ? 16 : 8))
                    return false;

                DecodeBlocks(data, 128, width, height, alphaBlock, rgba);
            }
            else
            {
                var bits = ReadInt32(data, 88);
                if (bits != 24 && bits != 32)
                    return false;

                var bytes = bits / 8;
                if (data.Length < 128 + width * height * bytes)
                    return false;

                var red = MaskShift(ReadInt32(data, 92));
                var green = MaskShift(ReadInt32(data, 96));
                var blue = MaskShift(ReadInt32(data, 100));
                for (var i = 0; i < width * height; i++)
                {
                    var offset = 128 + i * bytes;
                    var value = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
                    rgba[i * 4] = (byte)(value >> red);
                    rgba[i * 4 + 1] = (byte)(value >> green);
                    rgba[i * 4 + 2] = (byte)(value >> blue);
                    rgba[i * 4 + 3] = 255;
                }
            }

            FlipRows(rgba, width, height);
            return true;
        }

        private static int MaskShift(int mask)
        {
            if (mask == 0)
                return 0;

            var shift = 0;
            while ((mask & 1) == 0)
            {
                mask >>= 1;
                shift++;
            }

            return shift;
        }

        private static void DecodeBlocks(byte[] data, int offset, int width, int height, bool alphaBlock, byte[] rgba)
        {
            var colors = new byte[16];
            for (var blockY = 0; blockY < (height + 3) / 4; blockY++)
            {
                for (var blockX = 0; blockX < (width + 3) / 4; blockX++)
                {
                    if (alphaBlock)
                        offset += 8;

                    var c0 = ReadUInt16(data, offset);
                    var c1 = ReadUInt16(data, offset + 2);
                    Expand565(c0, colors, 0);
                    Expand565(c1, colors, 4);
                    var fourColors = alphaBlock || c0 > c1;
                    for (var channel = 0; channel < 3; channel++)
                    {
                        if (fourColors)
                        {
                            colors[8 + channel] = (byte)((2 * colors[channel] + colors[4 + channel]) / 3);
                            colors[12 + channel] = (byte)((colors[channel] + 2 * colors[4 + channel]) / 3);
                        }
                        else
                        {
                            colors[8 + channel] = (byte)((colors[channel] + colors[4 + channel]) / 2);
                            colors[12 + channel] = 0;
                        }
                    }

                    var indices = (uint)ReadInt32(data, offset + 4);
                    offset += 8;
                    for (var pixel = 0; pixel < 16; pixel++)
                    {
                        var x = blockX * 4 + pixel % 4;
                        var y = blockY * 4 + pixel / 4;
                        if (x >= width || y >= height)
                            continue;

                        var index = (int)((indices >> (pixel * 2)) & 3) * 4;
                        var target = (y * width + x) * 4;
                        rgba[target] = colors[index];
                        rgba[target + 1] = colors[index + 1];
                        rgba[target + 2] = colors[index + 2];
                        rgba[target + 3] = 255;
                    }
                }
            }
        }

        private static void Expand565(int color, byte[] target, int offset)
        {
            var red = (color >> 11) & 31;
            var green = (color >> 5) & 63;
            var blue = color & 31;
            target[offset] = (byte)((red << 3) | (red >> 2));
            target[offset + 1] = (byte)((green << 2) | (green >> 4));
            target[offset + 2] = (byte)((blue << 3) | (blue >> 2));
        }

        // The game reads DDS rows from the bottom of the picture.
        private static void FlipRows(byte[] rgba, int width, int height)
        {
            var rowBytes = width * 4;
            var row = new byte[rowBytes];
            for (var y = 0; y < height / 2; y++)
            {
                var top = y * rowBytes;
                var bottom = (height - 1 - y) * rowBytes;
                Buffer.BlockCopy(rgba, top, row, 0, rowBytes);
                Buffer.BlockCopy(rgba, bottom, rgba, top, rowBytes);
                Buffer.BlockCopy(row, 0, rgba, bottom, rowBytes);
            }
        }

        private static bool TryDecodeTga(byte[] data, out int width, out int height, out byte[] rgba)
        {
            rgba = null;
            var idLength = data[0];
            var colorMapType = data[1];
            var imageType = data[2];
            var mapLength = ReadUInt16(data, 5);
            var mapEntryBits = data[7];
            width = ReadUInt16(data, 12);
            height = ReadUInt16(data, 14);
            var bits = data[16];
            var descriptor = data[17];

            var baseType = imageType & 7;
            var runLength = (imageType & 8) != 0;
            if (!IsValidSize(width, height) || imageType > 11 || baseType < 1 || baseType > 3)
                return false;

            var offset = 18 + idLength;
            byte[] map = null;
            var mapEntryBytes = (mapEntryBits + 7) / 8;
            if (colorMapType == 1)
            {
                if (mapEntryBytes < 2 || mapEntryBytes > 4 || data.Length < offset + mapLength * mapEntryBytes)
                    return false;

                map = new byte[mapLength * 4];
                for (var i = 0; i < mapLength; i++)
                    ReadTgaColor(data, offset + i * mapEntryBytes, mapEntryBytes, false, map, i * 4);
                offset += mapLength * mapEntryBytes;
            }

            if (baseType == 1 && (map == null || bits != 8))
                return false;
            if (baseType == 2 && bits != 16 && bits != 15 && bits != 24 && bits != 32)
                return false;
            if (baseType == 3 && bits != 8)
                return false;

            var pixelBytes = (bits + 7) / 8;
            var count = width * height;
            var pixels = new byte[count * 4];
            var written = 0;
            while (written < count)
            {
                var run = 1;
                var repeated = false;
                if (runLength)
                {
                    if (offset >= data.Length)
                        return false;

                    var packet = data[offset++];
                    run = (packet & 127) + 1;
                    repeated = (packet & 128) != 0;
                }

                for (var i = 0; i < run && written < count; i++)
                {
                    if (offset + pixelBytes > data.Length)
                        return false;

                    if (baseType == 1)
                    {
                        var entry = data[offset] * 4;
                        if (entry + 3 >= map.Length)
                            return false;
                        Buffer.BlockCopy(map, entry, pixels, written * 4, 4);
                    }
                    else
                    {
                        ReadTgaColor(data, offset, pixelBytes, baseType == 3, pixels, written * 4);
                    }

                    written++;
                    if (!repeated || i == run - 1)
                        offset += pixelBytes;
                }
            }

            // Rows start at the bottom unless the header says otherwise; columns start at the left unless it says so.
            var topDown = (descriptor & 0x20) != 0;
            var rightToLeft = (descriptor & 0x10) != 0;
            rgba = new byte[count * 4];
            for (var y = 0; y < height; y++)
            {
                var sourceRow = topDown ? y : height - 1 - y;
                for (var x = 0; x < width; x++)
                {
                    var sourceColumn = rightToLeft ? width - 1 - x : x;
                    Buffer.BlockCopy(pixels, (sourceRow * width + sourceColumn) * 4, rgba, (y * width + x) * 4, 4);
                }
            }

            return true;
        }

        private static void ReadTgaColor(byte[] data, int offset, int bytes, bool gray, byte[] target, int targetOffset)
        {
            if (gray)
            {
                target[targetOffset] = data[offset];
                target[targetOffset + 1] = data[offset];
                target[targetOffset + 2] = data[offset];
            }
            else if (bytes == 2)
            {
                var value = ReadUInt16(data, offset);
                var red = (value >> 10) & 31;
                var green = (value >> 5) & 31;
                var blue = value & 31;
                target[targetOffset] = (byte)((red << 3) | (red >> 2));
                target[targetOffset + 1] = (byte)((green << 3) | (green >> 2));
                target[targetOffset + 2] = (byte)((blue << 3) | (blue >> 2));
            }
            else
            {
                target[targetOffset] = data[offset + 2];
                target[targetOffset + 1] = data[offset + 1];
                target[targetOffset + 2] = data[offset];
            }

            target[targetOffset + 3] = 255;
        }
    }
}
