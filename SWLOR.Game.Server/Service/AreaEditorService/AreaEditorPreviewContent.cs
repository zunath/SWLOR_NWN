using System;
using System.Collections.Generic;
using System.Globalization;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What the Tiles tab's preview shows: the value of every bind named in
    /// <see cref="AreaEditorPreviewLayout"/>, each a JSON array as text with one entry per row of the list.
    /// One tile that is not turned is shown with the game's own image; a turned tile and a group of tiles
    /// are drawn from the colours of their map pictures, over a dark backdrop.
    /// </summary>
    public sealed class AreaEditorPreviewContent
    {
        private const int Blocks = AreaEditorPreviewLayout.Blocks;

        private AreaEditorPreviewContent(Dictionary<string, string> binds, int imageCount, int blockCount)
        {
            Binds = binds;
            ImageCount = imageCount;
            BlockCount = blockCount;
        }

        /// <summary>The JSON value of each bind, by bind name.</summary>
        public IReadOnlyDictionary<string, string> Binds { get; }

        /// <summary>The number of images shown: one or none.</summary>
        public int ImageCount { get; }

        /// <summary>The number of colour blocks drawn from tiles.</summary>
        public int BlockCount { get; }

        /// <summary>A preview that shows nothing.</summary>
        public static AreaEditorPreviewContent Empty()
        {
            return Build(null, Array.Empty<int>(), 0, 0, 0, null);
        }

        /// <summary>
        /// Works out the preview of a stamp: one tile, turned as it will be placed, or a group of tiles.
        /// </summary>
        /// <param name="tileset">The tileset of the tiles.</param>
        /// <param name="tileIds">Tile ids, row-major from the south-west; a negative id leaves its place empty.</param>
        /// <param name="columns">Stamp width in tiles.</param>
        /// <param name="rows">Stamp height in tiles.</param>
        /// <param name="orientation">Quarter turns, counter-clockwise. A group is never turned.</param>
        /// <param name="getPicture">Returns the colours of a map image, or null when it cannot be read.</param>
        public static AreaEditorPreviewContent Build(
            AreaEditorTileset tileset,
            IReadOnlyList<int> tileIds,
            int columns,
            int rows,
            int orientation,
            Func<string, AreaEditorTilePicture> getPicture)
        {
            // Colours of the whole picture, by block: null where the blocks are clear.
            var colors = new (byte R, byte G, byte B)?[Blocks, Blocks];
            var image = string.Empty;
            var blockCount = 0;

            var valid = tileset != null && tileIds != null && columns > 0 && rows > 0 &&
                        columns <= Blocks && rows <= Blocks && tileIds.Count >= columns * rows;
            var single = columns == 1 && rows == 1;
            if (valid && single && tileIds[0] >= 0)
            {
                var look = AreaEditorTileLook.For(tileset, new AreaEditorTile(tileIds[0], orientation, 0), getPicture);
                if (look.Kind == AreaEditorTileLookKind.Image)
                    image = look.Image;
            }

            if (valid && image.Length == 0)
            {
                // Each tile takes a square of blocks: the largest that divides a picture and fits the stamp.
                var tileBlocks = Blocks;
                while (tileBlocks * Math.Max(columns, rows) > Blocks)
                    tileBlocks /= 2;

                var originColumn = (Blocks - columns * tileBlocks) / 2;
                var originRow = (Blocks - rows * tileBlocks) / 2;
                for (var row = 0; row < rows; row++)
                {
                    for (var column = 0; column < columns; column++)
                    {
                        var tileId = tileIds[row * columns + column];
                        if (tileId < 0)
                            continue;

                        var tile = new AreaEditorTile(tileId, single ? orientation : 0, 0);
                        var imageName = tileset.GetTileImage(tileId);
                        var picture = string.IsNullOrEmpty(imageName) ? null : getPicture?.Invoke(imageName);
                        var flat = AreaEditorMapColors.GetCellColor(tileset, tile);

                        // The stamp's south row is drawn at the bottom.
                        var left = originColumn + column * tileBlocks;
                        var top = originRow + (rows - 1 - row) * tileBlocks;
                        for (var blockRow = 0; blockRow < tileBlocks; blockRow++)
                        {
                            for (var blockColumn = 0; blockColumn < tileBlocks; blockColumn++)
                            {
                                colors[left + blockColumn, top + blockRow] = picture == null
                                    ? flat
                                    : picture.GetBlock(tile.Orientation, tileBlocks, blockColumn, blockRow);
                            }
                        }

                        blockCount += tileBlocks * tileBlocks;
                    }
                }
            }

            var binds = new Dictionary<string, string>
            {
                [AreaEditorPreviewLayout.RowCountBind] = AreaEditorPreviewLayout.Rows.ToString(CultureInfo.InvariantCulture)
            };

            var images = new AreaEditorJsonList();
            var imageShown = new AreaEditorJsonList();
            var backdropShown = new AreaEditorJsonList();
            for (var listRow = 0; listRow < AreaEditorPreviewLayout.Rows; listRow++)
            {
                images.Add(AreaEditorDrawing.Text(image));
                imageShown.Add(listRow == 0 && image.Length > 0 ? "true" : "false");
                backdropShown.Add(listRow == 0 ? "true" : "false");
            }

            binds[AreaEditorPreviewLayout.BackdropShownBind] = backdropShown.ToString();
            binds[AreaEditorPreviewLayout.ImageBind] = images.ToString();
            binds[AreaEditorPreviewLayout.ImageShownBind] = imageShown.ToString();

            for (var blockRowInRow = 0; blockRowInRow < AreaEditorPreviewLayout.BlockRowsPerRow; blockRowInRow++)
            {
                for (var blockColumn = 0; blockColumn < Blocks; blockColumn++)
                {
                    var list = new AreaEditorJsonList();
                    for (var listRow = 0; listRow < AreaEditorPreviewLayout.Rows; listRow++)
                    {
                        var color = colors[blockColumn, listRow * AreaEditorPreviewLayout.BlockRowsPerRow + blockRowInRow];
                        list.Add(color.HasValue
                            ? AreaEditorDrawing.Color(color.Value.R, color.Value.G, color.Value.B)
                            : AreaEditorDrawing.Clear);
                    }

                    binds[AreaEditorPreviewLayout.BlockBind(blockColumn, blockRowInRow)] = list.ToString();
                }
            }

            return new AreaEditorPreviewContent(binds, image.Length > 0 ? 1 : 0, blockCount);
        }
    }
}
