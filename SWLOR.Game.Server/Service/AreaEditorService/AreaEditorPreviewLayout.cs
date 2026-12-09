using System.Globalization;
using System.Text;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Builds the Tiles tab's preview: the chosen terrain, road, tile or group drawn as it will be placed,
    /// north at the top. The preview is a list of rows of colour blocks, with the game's own image laid
    /// under them when one tile is shown unturned. The layout never changes; what it shows comes from the
    /// binds it names (see <see cref="AreaEditorPreviewContent"/>).
    /// </summary>
    public static class AreaEditorPreviewLayout
    {
        /// <summary>Bind: the number of rows.</summary>
        public const string RowCountBind = "AreaPreviewRows";

        /// <summary>Bind: per row, the map image shown. Only the first row draws one.</summary>
        public const string ImageBind = "AreaPreviewI";

        /// <summary>Bind: per row, whether the image is drawn.</summary>
        public const string ImageShownBind = "AreaPreviewE";

        /// <summary>The side of the picture, in pixels.</summary>
        public const int PictureSize = 128;

        /// <summary>The side of the whole drawing, in pixels: the picture and the list's edge around it.</summary>
        public const int Size = PictureSize + 2 * (int)AreaEditorDrawing.ListInset;

        /// <summary>Bind: per row, whether the dark backdrop is drawn. Only the first row draws it.</summary>
        public const string BackdropShownBind = "AreaPreviewG";

        /// <summary>
        /// Colour blocks per side of the picture. Every block drawn takes room in the buffer the game
        /// client draws all of its windows from (see <see cref="AreaEditorMapLayout.MaxVertices"/>), so
        /// the preview is coarser than the pictures it is drawn from.
        /// </summary>
        public const int Blocks = 16;

        /// <summary>Rows of the list: each row draws <see cref="BlockRowsPerRow"/> rows of blocks.</summary>
        public const int Rows = 16;

        /// <summary>Rows of blocks drawn by one row of the list.</summary>
        public const int BlockRowsPerRow = Blocks / Rows;

        /// <summary>Bind: per row, the colour of one block of that row, by block column and block row within the list row.</summary>
        public static string BlockBind(int blockColumn, int blockRowInRow)
        {
            return "AreaPreviewB" + blockColumn.ToString(CultureInfo.InvariantCulture) + "_" +
                   blockRowInRow.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Builds the layout placed in the preview group.
        /// </summary>
        public static string Build()
        {
            const float BlockPixels = PictureSize / (float)Blocks;
            const float RowPixels = PictureSize / (float)Rows;
            var json = new StringBuilder(16384);
            AreaEditorDrawing.BeginRows(json, string.Empty, PictureSize, RowPixels, Rows, RowCountBind);

            // The backdrop and the image come first: the first row draws them, and every row draws its blocks over them.
            AreaEditorDrawing.AppendRowPatch(
                json, BackdropShownBind, AreaEditorDrawing.Color(24, 24, 28), 0, 0, PictureSize, PictureSize);
            AreaEditorDrawing.AppendRowImage(json, ImageShownBind, ImageBind, 0, 0, PictureSize, PictureSize);
            for (var blockRow = 0; blockRow < BlockRowsPerRow; blockRow++)
            {
                for (var blockColumn = 0; blockColumn < Blocks; blockColumn++)
                {
                    AreaEditorDrawing.AppendRowRect(
                        json,
                        BlockBind(blockColumn, blockRow),
                        blockColumn * BlockPixels,
                        blockRow * BlockPixels,
                        BlockPixels,
                        BlockPixels);
                }
            }

            AreaEditorDrawing.EndRows(json, Size);
            return json.ToString();
        }
    }
}
