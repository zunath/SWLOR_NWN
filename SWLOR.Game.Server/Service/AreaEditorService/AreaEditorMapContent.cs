using System;
using System.Collections.Generic;
using System.Globalization;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What the Area Editor's map shows for one area: the value of every bind named in
    /// <see cref="AreaEditorMapLayout"/>. Each is a JSON array as text, holding one entry per row of tiles,
    /// the north row first.
    /// </summary>
    /// <remarks>
    /// A turned tile is drawn as one background of the colour most of it has, and over it only the blocks
    /// whose colour differs from that. What the whole map draws is kept within
    /// <see cref="AreaEditorMapLayout.MaxVertices"/>: the turned tiles share what room there is equally,
    /// each spending its share on the blocks that differ most from its background. A raised tile is
    /// labelled with its level only when the labels of every raised tile fit, and then lightened too only
    /// while that leaves every turned tile a fair share. Without labels the lightening is the one sign of
    /// its height, so it comes before the blocks.
    /// </remarks>
    public sealed class AreaEditorMapContent
    {
        // A raised tile is lightened a step per level, up to this many levels.
        private const int MaxShadeLevels = 4;
        private const int ShadeAlphaPerLevel = 26;

        // A block this close to its tile's background is never drawn: the eye does not miss it. It has to
        // stay below the steps the base game picture pack stores colours in, or a dirt road over grass,
        // which differs from the grass by a step or two, would vanish into the background.
        private const int SmallestDifference = 6;

        // Labelled raised tiles are lightened only while every turned tile can still draw this many blocks.
        private const int FairShare = 8;

        // An odd step visits every block of a tile once, since a tile holds a power of two of them.
        private const int ScatterStep = 29;

        private AreaEditorMapContent(Dictionary<string, string> binds, int imageCount, int blockCount, int vertexCount)
        {
            Binds = binds;
            ImageCount = imageCount;
            BlockCount = blockCount;
            VertexCount = vertexCount;
        }

        /// <summary>The JSON value of each bind, by bind name.</summary>
        public IReadOnlyDictionary<string, string> Binds { get; }

        /// <summary>The number of tiles shown with the game's own picture.</summary>
        public int ImageCount { get; }

        /// <summary>The number of colour blocks drawn over the backgrounds of turned tiles.</summary>
        public int BlockCount { get; }

        /// <summary>The corners (vertices) everything the map draws takes in the client's drawing buffer.</summary>
        public int VertexCount { get; }

        /// <summary>
        /// Works out what the map shows for an area.
        /// </summary>
        /// <param name="grid">The area's tiles.</param>
        /// <param name="tileset">The area's tileset.</param>
        /// <param name="getPicture">Returns the colours of a map image, or null when it cannot be read.</param>
        /// <param name="cellPixels">The side of one tile, in pixels.</param>
        /// <param name="blocks">Colour blocks per side of a turned tile.</param>
        public static AreaEditorMapContent Build(
            AreaEditorGrid grid,
            AreaEditorTileset tileset,
            Func<string, AreaEditorTilePicture> getPicture,
            int cellPixels,
            int blocks)
        {
            var width = grid.Width;
            var height = grid.Height;
            var perTile = blocks * blocks;
            var hasLabels = cellPixels >= AreaEditorMapLayout.MinLabelCellPixels;

            // What each tile is drawn from: its look, and for a tile drawn in colours its background,
            // the colours of its blocks and how far each is from the background.
            var looks = new AreaEditorTileLook[width, height];
            var backgrounds = new (byte R, byte G, byte B)[width, height];
            var colors = new (byte R, byte G, byte B)[width, height][];
            var ranked = new int[width, height][];
            var imageCount = 0;
            var backgroundCount = 0;
            var raisedCount = 0;
            var labelVertices = 0;
            for (var column = 0; column < width; column++)
            {
                for (var y = 0; y < height; y++)
                {
                    var tile = grid.Get(column, y);
                    var look = AreaEditorTileLook.For(tileset, tile, getPicture);
                    looks[column, y] = look;
                    if (tile.Height > 0)
                    {
                        raisedCount++;
                        labelVertices += GetLabelVertices(tile.Height);
                    }

                    switch (look.Kind)
                    {
                        case AreaEditorTileLookKind.Image:
                            imageCount++;
                            break;

                        case AreaEditorTileLookKind.Mosaic:
                            var tileColors = new (byte R, byte G, byte B)[perTile];
                            for (var block = 0; block < perTile; block++)
                                tileColors[block] = look.Picture.GetBlock(look.Orientation, blocks, block % blocks, block / blocks);

                            var background = MostCommon(tileColors);
                            colors[column, y] = tileColors;
                            ranked[column, y] = RankBlocks(tileColors, background);
                            backgrounds[column, y] = background;
                            backgroundCount++;
                            break;

                        default:
                            backgrounds[column, y] = look.Color;
                            backgroundCount++;
                            break;
                    }
                }
            }

            // What is always drawn, then the height labels when all of them fit, then what room is left
            // for lightening raised tiles and for blocks.
            var always = AreaEditorMapLayout.GetLineCount(width, height) * AreaEditorMapLayout.ShapeVertices +
                         imageCount * AreaEditorMapLayout.ImageVertices +
                         backgroundCount * AreaEditorMapLayout.ShapeVertices;
            var labelled = hasLabels && always + labelVertices <= AreaEditorMapLayout.MaxVertices;
            if (labelled)
                always += labelVertices;

            var room = (AreaEditorMapLayout.MaxVertices - always) / AreaEditorMapLayout.ShapeVertices;
            var shade = raisedCount + (labelled ? CountBlocks(ranked, FairShare) : 0) <= room;
            if (shade)
                room -= raisedCount;

            // The largest share that fits: every turned tile draws up to that many of its blocks.
            var share = 0;
            while (share < perTile && CountBlocks(ranked, share + 1) <= room)
                share++;

            var blockCount = CountBlocks(ranked, share);
            var vertexCount = always +
                              (blockCount + (shade ? raisedCount : 0)) * AreaEditorMapLayout.ShapeVertices;

            var binds = new Dictionary<string, string>
            {
                [AreaEditorMapLayout.RowCountBind] = height.ToString(CultureInfo.InvariantCulture)
            };

            var lastRow = new AreaEditorJsonList();
            for (var row = 0; row < height; row++)
                lastRow.Add(row == height - 1 ? "true" : "false");
            binds[AreaEditorMapLayout.LastRowBind] = lastRow.ToString();

            for (var column = 0; column < width; column++)
            {
                var blockColors = new AreaEditorJsonList[perTile];
                for (var block = 0; block < perTile; block++)
                    blockColors[block] = new AreaEditorJsonList();

                var backgroundColors = new AreaEditorJsonList();
                var images = new AreaEditorJsonList();
                var imageShown = new AreaEditorJsonList();
                var shades = new AreaEditorJsonList();
                var labels = new AreaEditorJsonList();
                var labelShown = new AreaEditorJsonList();

                // The list's first row is the area's north row.
                for (var y = height - 1; y >= 0; y--)
                {
                    var look = looks[column, y];
                    var isImage = look.Kind == AreaEditorTileLookKind.Image;
                    images.Add(AreaEditorDrawing.Text(isImage ? look.Image : string.Empty));
                    imageShown.Add(isImage ? "true" : "false");

                    // Nothing is drawn under an image: its picture may be partly see-through.
                    var under = backgrounds[column, y];
                    backgroundColors.Add(isImage ? AreaEditorDrawing.Clear : AreaEditorDrawing.Color(under.R, under.G, under.B));

                    var tileColors = colors[column, y];
                    var drawn = ranked[column, y];
                    for (var block = 0; block < perTile; block++)
                    {
                        blockColors[block].Add(drawn != null && Array.IndexOf(drawn, block, 0, Math.Min(share, drawn.Length)) >= 0
                            ? AreaEditorDrawing.Color(tileColors[block].R, tileColors[block].G, tileColors[block].B)
                            : AreaEditorDrawing.Clear);
                    }

                    var level = grid.Get(column, y).Height;
                    var raised = level > 0;
                    shades.Add(raised && shade
                        ? AreaEditorDrawing.Color(255, 255, 255, (byte)(Math.Min(MaxShadeLevels, level) * ShadeAlphaPerLevel))
                        : AreaEditorDrawing.Clear);
                    // The text has no switch of its own: a label that is not drawn has no text either.
                    var hasLabel = raised && labelled;
                    labels.Add(AreaEditorDrawing.Text(hasLabel ? "+" + level.ToString(CultureInfo.InvariantCulture) : string.Empty));
                    labelShown.Add(hasLabel ? "true" : "false");
                }

                for (var block = 0; block < perTile; block++)
                    binds[AreaEditorMapLayout.BlockBind(column, block)] = blockColors[block].ToString();

                binds[AreaEditorMapLayout.BackgroundBind(column)] = backgroundColors.ToString();
                binds[AreaEditorMapLayout.ImageBind(column)] = images.ToString();
                binds[AreaEditorMapLayout.ImageShownBind(column)] = imageShown.ToString();
                binds[AreaEditorMapLayout.ShadeBind(column)] = shades.ToString();
                if (!hasLabels)
                    continue;

                binds[AreaEditorMapLayout.LabelBind(column)] = labels.ToString();
                binds[AreaEditorMapLayout.LabelShownBind(column)] = labelShown.ToString();
            }

            return new AreaEditorMapContent(binds, imageCount, blockCount, vertexCount);
        }

        // A height label is a dark patch and its text: a plus sign and the level.
        private static int GetLabelVertices(int level)
        {
            var letters = 1 + level.ToString(CultureInfo.InvariantCulture).Length;
            return AreaEditorMapLayout.ShapeVertices + letters * AreaEditorMapLayout.ImageVertices;
        }

        // The colour that the most blocks are close to: drawn once under the tile, it leaves the fewest blocks to draw.
        private static (byte R, byte G, byte B) MostCommon((byte R, byte G, byte B)[] colors)
        {
            const int closest = SmallestDifference;
            var best = colors[0];
            var bestCount = -1;
            foreach (var candidate in colors)
            {
                var count = 0;
                foreach (var color in colors)
                {
                    if (Difference(color, candidate) <= closest)
                        count++;
                }

                if (count <= bestCount)
                    continue;

                best = candidate;
                bestCount = count;
            }

            return best;
        }

        private static int Difference((byte R, byte G, byte B) first, (byte R, byte G, byte B) second)
        {
            return Math.Max(Math.Abs(first.R - second.R), Math.Max(Math.Abs(first.G - second.G), Math.Abs(first.B - second.B)));
        }

        // The blocks of a tile that differ enough from its background to be drawn, the most different first.
        private static int[] RankBlocks((byte R, byte G, byte B)[] colors, (byte R, byte G, byte B) background)
        {
            var blocks = new List<(int Difference, int Block)>();
            for (var block = 0; block < colors.Length; block++)
            {
                var difference = Difference(colors[block], background);
                if (difference > SmallestDifference)
                    blocks.Add((difference, block));
            }

            // Blocks that differ equally are taken in an order that scatters them over the tile, so a
            // share that runs out among them thins the tile's texture evenly instead of cutting it off.
            var last = colors.Length - 1;
            blocks.Sort((first, second) => first.Difference != second.Difference
                ? second.Difference.CompareTo(first.Difference)
                : ((first.Block * ScatterStep) & last).CompareTo((second.Block * ScatterStep) & last));

            var ranked = new int[blocks.Count];
            for (var index = 0; index < ranked.Length; index++)
                ranked[index] = blocks[index].Block;
            return ranked;
        }

        // The blocks drawn when every tile draws up to a share of its own.
        private static int CountBlocks(int[,][] ranked, int share)
        {
            var count = 0;
            foreach (var tile in ranked)
            {
                if (tile != null)
                    count += Math.Min(tile.Length, share);
            }

            return count;
        }
    }
}
