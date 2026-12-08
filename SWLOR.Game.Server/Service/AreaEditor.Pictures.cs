using System;
using System.Runtime.InteropServices;
using NWN.Native.API;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    public static partial class AreaEditor
    {
        private const string StockPicturesResource =
            "SWLOR.Game.Server.Service.AreaEditorService.StockTilePictures.bin";

        // The server's base game data has no images in it; the pictures of its tiles come from this pack.
        private static readonly Lazy<AreaEditorPicturePack> _stockPictures = new(LoadStockPictures);

        private static readonly AreaEditorTilePictureCache _tilePictures =
            new(ReadImage, resref => _stockPictures.Value.Get(resref));

        /// <summary>
        /// The colours of a tile map picture: read from the game's own image file when the server has it
        /// (hak content), otherwise taken from the pack of base game pictures.
        /// Null when neither holds the image.
        /// </summary>
        public static AreaEditorTilePicture GetTilePicture(string resref)
        {
            return _tilePictures.Get(resref);
        }

        private static AreaEditorPicturePack LoadStockPictures()
        {
            using var stream = typeof(AreaEditor).Assembly.GetManifestResourceStream(StockPicturesResource);
            if (AreaEditorPicturePack.TryRead(stream, out var pack))
                return pack;

            Log.Write(LogGroup.Error, "Area Editor: the pack of base game tile pictures could not be read. Turned base game tiles are drawn in plain colours.");
            return AreaEditorPicturePack.Empty;
        }

        // The script API returns file contents as text, which cuts a binary image at its first zero byte,
        // so the bytes come from the engine's resource manager.
        private static unsafe byte[] ReadImage(string resref)
        {
            foreach (var type in new[] { ResType.DDS, ResType.TGA })
            {
                if (string.IsNullOrEmpty(ResManGetAliasFor(resref, type)))
                    continue;

                using var name = new CResRef(resref);
                using var block = NWNXLib.ExoResMan().Get(name, (ushort)type);
                if (block == null || block.Pointer == IntPtr.Zero)
                    continue;

                var length = (int)block.Used();
                var data = block.Data();
                if (length <= 0 || data == null)
                    continue;

                var bytes = new byte[length];
                Marshal.Copy((IntPtr)data, bytes, 0, length);
                return bytes;
            }

            return null;
        }
    }
}
