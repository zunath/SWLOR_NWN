using System;
using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Reads each tile map picture once and keeps the small colour grid made from it.
    /// A picture that is missing or cannot be read is remembered as such and never read again.
    /// An image the game's files do not hold can come from a second source, such as the pack of
    /// base game pictures.
    /// </summary>
    public sealed class AreaEditorTilePictureCache
    {
        private readonly Func<string, byte[]> _readImage;
        private readonly Func<string, AreaEditorTilePicture> _otherSource;
        private readonly Dictionary<string, AreaEditorTilePicture> _pictures = new(StringComparer.OrdinalIgnoreCase);

        /// <param name="readImage">Returns the bytes of an image file by resource reference, or null when there is none.</param>
        /// <param name="otherSource">Asked for the picture when the image file is missing or unreadable. May be null.</param>
        public AreaEditorTilePictureCache(
            Func<string, byte[]> readImage,
            Func<string, AreaEditorTilePicture> otherSource = null)
        {
            _readImage = readImage ?? throw new ArgumentNullException(nameof(readImage));
            _otherSource = otherSource;
        }

        /// <summary>The picture for an image, or null when the image is missing or unreadable.</summary>
        public AreaEditorTilePicture Get(string resref)
        {
            if (string.IsNullOrWhiteSpace(resref))
                return null;

            if (_pictures.TryGetValue(resref, out var known))
                return known;

            AreaEditorTilePicture picture = null;
            try
            {
                var data = _readImage(resref);
                if (AreaEditorImageDecoder.TryDecode(data, out var width, out var height, out var rgba))
                    picture = AreaEditorTilePicture.FromRgba(width, height, rgba);

                picture ??= _otherSource?.Invoke(resref);
            }
            catch (Exception)
            {
                picture = null;
            }

            _pictures[resref] = picture;
            return picture;
        }
    }
}
