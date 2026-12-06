using System;
using System.Collections.Generic;
using System.Linq;
using Nwn.Authoring.Areas.Tiles;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The area editor's edit operations. Every method is pure: it never mutates the grid it is given and
    /// returns the cells that would change, each with its Before and After tile.
    /// </summary>
    public static class AreaEditorTileEngine
    {
        private const string NoTilesetMessage = "This tileset cannot be edited.";
        private const string OutOfRangeMessage = "That is outside the area.";

        /// <summary>Paints a terrain onto grid vertices, re-solving the surrounding cells. Vertices the tileset cannot solve are skipped.</summary>
        public static AreaEditorEditResult PaintTerrain(
            AreaEditorTileset tileset,
            AreaEditorGrid grid,
            IEnumerable<(int Col, int Row)> vertices,
            string terrain)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (vertices == null || string.IsNullOrWhiteSpace(terrain))
                return AreaEditorEditResult.Refused("No tile in this tileset fits that terrain here.");

            var definition = tileset.Definition;
            var working = grid.Clone();
            var accepted = 0;
            try
            {
                foreach (var (vertexCol, vertexRow) in vertices)
                {
                    if (!TilePainter.CanPaintTerrainVertex(definition, working.Width, working.Height, Reader(working), vertexCol, vertexRow, terrain))
                        continue;

                    var changes = TilePainter.PaintTerrainVertex(definition, working.Width, working.Height, Reader(working), vertexCol, vertexRow, terrain);
                    foreach (var change in changes)
                    {
                        if (!working.Contains(change.Col, change.Row))
                            continue;
                        var current = working.Get(change.Col, change.Row);
                        working.Set(change.Col, change.Row, new AreaEditorTile(change.TileId, change.Orientation, current.Height));
                    }

                    accepted++;
                }
            }
            catch (Exception)
            {
                return AreaEditorEditResult.Refused("No tile in this tileset fits that terrain here.");
            }

            if (accepted == 0)
                return AreaEditorEditResult.Refused("No tile in this tileset fits that terrain here.");

            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        /// <summary>Draws a crosser (road, wall and the like) on one grid edge. An empty crosser erases.</summary>
        public static AreaEditorEditResult PaintCrosser(
            AreaEditorTileset tileset,
            AreaEditorGrid grid,
            int edgeColumn,
            int edgeRow,
            bool vertical,
            string crosser)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            const string message = "That cannot be drawn on this edge.";

            try
            {
                var name = crosser ?? string.Empty;
                if (!TilePainter.CanPaintCrosserEdge(tileset.Definition, grid.Width, grid.Height, Reader(grid), edgeColumn, edgeRow, vertical, name))
                    return AreaEditorEditResult.Refused(message);

                var changes = TilePainter.PaintCrosserEdge(tileset.Definition, grid.Width, grid.Height, Reader(grid), edgeColumn, edgeRow, vertical, name);
                var working = grid.Clone();
                foreach (var change in changes)
                {
                    if (!working.Contains(change.Col, change.Row))
                        continue;
                    var current = working.Get(change.Col, change.Row);
                    working.Set(change.Col, change.Row, new AreaEditorTile(change.TileId, change.Orientation, current.Height));
                }

                return AreaEditorEditResult.Applied(Diff(grid, working));
            }
            catch (Exception)
            {
                return AreaEditorEditResult.Refused(message);
            }
        }

        /// <summary>Raises (positive delta) or lowers (negative delta) the ground at a grid vertex.</summary>
        public static AreaEditorEditResult AdjustElevation(
            AreaEditorTileset tileset,
            AreaEditorGrid grid,
            int vertexCol,
            int vertexRow,
            int delta)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (!tileset.CanChangeHeight)
                return AreaEditorEditResult.Refused("This tileset has no height changes.");

            IReadOnlyList<TileElevationChange> changes;
            try
            {
                changes = TilePainter.AdjustVertexElevation(tileset.Definition, grid.Width, grid.Height, Reader(grid), vertexCol, vertexRow, delta);
            }
            catch (Exception)
            {
                changes = null;
            }

            return ApplyElevation(grid, changes);
        }

        /// <summary>Raises (positive delta) or lowers (negative delta) one whole cell.</summary>
        public static AreaEditorEditResult AdjustCellElevation(
            AreaEditorTileset tileset,
            AreaEditorGrid grid,
            int col,
            int row,
            int delta)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (!tileset.CanChangeHeight)
                return AreaEditorEditResult.Refused("This tileset has no height changes.");

            IReadOnlyList<TileElevationChange> changes;
            try
            {
                changes = TilePainter.AdjustCellElevation(tileset.Definition, grid.Width, grid.Height, Reader(grid), col, row, delta);
            }
            catch (Exception)
            {
                changes = null;
            }

            return ApplyElevation(grid, changes);
        }

        /// <summary>
        /// Places a palette entry with its south-west cell at (col,row). A single tile takes the given orientation;
        /// a group is stamped unrotated. Existing cell heights are kept. Any cell outside the grid refuses the whole stamp.
        /// </summary>
        public static AreaEditorEditResult PlaceEntry(
            AreaEditorTileset tileset,
            AreaEditorGrid grid,
            int col,
            int row,
            AreaEditorPaletteEntry entry,
            int orientation)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (entry == null || entry.TileIds == null || entry.Columns < 1 || entry.Rows < 1
                || entry.TileIds.Count != entry.Columns * entry.Rows)
                return AreaEditorEditResult.Refused("That cannot be placed.");

            if (col < 0 || row < 0 || col + entry.Columns > grid.Width || row + entry.Rows > grid.Height)
                return AreaEditorEditResult.Refused("That does not fit inside the area.");

            foreach (var id in entry.TileIds)
            {
                if (id < -1 || id >= tileset.TileCount)
                    return AreaEditorEditResult.Refused("That cannot be placed.");
            }

            var turn = entry.Columns == 1 && entry.Rows == 1 ? Mod4(orientation) : 0;
            var working = grid.Clone();
            for (var localRow = 0; localRow < entry.Rows; localRow++)
            for (var localCol = 0; localCol < entry.Columns; localCol++)
            {
                var id = entry.TileIds[localRow * entry.Columns + localCol];
                if (id < 0)
                    continue;

                var current = working.Get(col + localCol, row + localRow);
                working.Set(col + localCol, row + localRow, new AreaEditorTile(id, turn, current.Height));
            }

            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        /// <summary>Turns one cell a quarter turn counter-clockwise, whether or not the neighbours still match.</summary>
        public static AreaEditorEditResult Rotate(AreaEditorTileset tileset, AreaEditorGrid grid, int col, int row)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (!grid.Contains(col, row))
                return AreaEditorEditResult.Refused(OutOfRangeMessage);

            var working = grid.Clone();
            var current = working.Get(col, row);
            working.Set(col, row, new AreaEditorTile(current.TileId, Mod4(current.Orientation + 1), current.Height));
            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        /// <summary>Resets one cell to the tileset's default tile at height 0.</summary>
        public static AreaEditorEditResult Erase(AreaEditorTileset tileset, AreaEditorGrid grid, int col, int row)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (!grid.Contains(col, row))
                return AreaEditorEditResult.Refused(OutOfRangeMessage);

            var working = grid.Clone();
            working.Set(col, row, tileset.DefaultTile.Value);
            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        /// <summary>Fills every cell with the solid tile of a terrain at height 0.</summary>
        public static AreaEditorEditResult Fill(AreaEditorTileset tileset, AreaEditorGrid grid, string terrain)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;

            TileCandidate? solid;
            try
            {
                solid = TilePainter.FindSolidTile(tileset.Definition, terrain);
            }
            catch (Exception)
            {
                solid = null;
            }

            if (solid == null)
                return AreaEditorEditResult.Refused("No tile in this tileset fills an area with that terrain.");

            var working = AreaEditorGrid.Filled(grid.Width, grid.Height, new AreaEditorTile(solid.Value.TileId, solid.Value.Orientation, 0));
            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        /// <summary>Pastes a clipboard with its south-west cell at (col,row). Cells falling outside the grid are dropped.</summary>
        public static AreaEditorEditResult Paste(AreaEditorTileset tileset, AreaEditorGrid grid, AreaEditorClipboard clipboard, int col, int row)
        {
            var refusal = Validate(tileset, grid);
            if (refusal != null) return refusal;
            if (clipboard == null || clipboard.Tiles == null || clipboard.Width < 1 || clipboard.Height < 1
                || clipboard.Tiles.Length != clipboard.Width * clipboard.Height)
                return AreaEditorEditResult.Refused("Nothing to paste.");

            foreach (var tile in clipboard.Tiles)
            {
                if (tile.TileId < 0 || tile.TileId >= tileset.TileCount)
                    return AreaEditorEditResult.Refused("That selection cannot be pasted into this tileset.");
            }

            var working = grid.Clone();
            var landed = 0;
            for (var r = 0; r < clipboard.Height; r++)
            for (var c = 0; c < clipboard.Width; c++)
            {
                var targetCol = col + c;
                var targetRow = row + r;
                if (!working.Contains(targetCol, targetRow))
                    continue;

                var tile = clipboard.Tiles[r * clipboard.Width + c];
                working.Set(targetCol, targetRow, new AreaEditorTile(tile.TileId, Mod4(tile.Orientation), tile.Height));
                landed++;
            }

            if (landed == 0)
                return AreaEditorEditResult.Refused("That is outside the area.");

            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        private static AreaEditorEditResult Validate(AreaEditorTileset tileset, AreaEditorGrid grid)
        {
            if (tileset == null || !tileset.IsUsable || grid == null)
                return AreaEditorEditResult.Refused(NoTilesetMessage);
            return null;
        }

        private static AreaEditorEditResult ApplyElevation(AreaEditorGrid grid, IReadOnlyList<TileElevationChange> changes)
        {
            if (changes == null)
                return AreaEditorEditResult.Refused("The ground cannot be raised or lowered here.");

            var working = grid.Clone();
            foreach (var change in changes)
            {
                if (working.Contains(change.Col, change.Row))
                    working.Set(change.Col, change.Row, new AreaEditorTile(change.TileId, change.Orientation, change.HeightLevel));
            }

            return AreaEditorEditResult.Applied(Diff(grid, working));
        }

        private static Func<int, int, PlacedTileState?> Reader(AreaEditorGrid grid)
        {
            return (col, row) =>
            {
                if (!grid.Contains(col, row))
                    return null;
                var tile = grid.Get(col, row);
                return new PlacedTileState(tile.TileId, tile.Orientation, tile.Height);
            };
        }

        private static IReadOnlyList<AreaEditorTileChange> Diff(AreaEditorGrid before, AreaEditorGrid after)
        {
            var changes = new List<AreaEditorTileChange>();
            for (var row = 0; row < before.Height; row++)
            for (var col = 0; col < before.Width; col++)
            {
                var a = before.Get(col, row);
                var b = after.Get(col, row);
                if (!a.Equals(b))
                    changes.Add(new AreaEditorTileChange(col, row, a, b));
            }

            return changes;
        }

        private static int Mod4(int value)
        {
            return ((value % 4) + 4) % 4;
        }
    }
}
