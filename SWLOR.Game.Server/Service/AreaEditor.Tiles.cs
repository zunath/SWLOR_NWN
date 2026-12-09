using System.Collections.Generic;
using System.Linq;
using System.Text;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    // Tile editing on a loaded custom area.
    public static partial class AreaEditor
    {
        private const SetTileFlagType TileUpdateFlags =
            SetTileFlagType.ReloadGrass | SetTileFlagType.ReloadBorder | SetTileFlagType.RecomputeLighting;

        /// <summary>
        /// Says whether a DM may change a custom area. One DM edits an area at a time; another may take over
        /// once the editor has left the game or has made no change for a while. Asking changes nothing:
        /// only a change takes the area for a DM and keeps their hold on it alive (<see cref="NoteChange"/>).
        /// </summary>
        /// <returns>An error message, or an empty string when the DM may edit.</returns>
        public static string CheckCanEdit(uint dm, AreaEditorSession session)
        {
            var error = CheckAccess(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;

            return IsHeldByAnother(dm, session)
                ? $"{session.EditorName} is editing this area. Try again when they have finished."
                : string.Empty;
        }

        // What every use of a loaded custom area needs, whether or not it changes anything.
        private static string CheckAccess(uint dm, AreaEditorSession session)
        {
            if (session == null || !_sessionsById.ContainsKey(session.Id)) return "That area is not loaded.";
            return IsAuthorized(dm) ? string.Empty : "Only DMs can edit areas.";
        }

        private static bool IsHeldByAnother(uint dm, AreaEditorSession session)
        {
            if (session.EditorCDKey == null || session.EditorCDKey == (GetCDKey(dm) ?? string.Empty)) return false;

            var idleSeconds = (DateTime.UtcNow - session.LastEditUtc).TotalSeconds;
            return idleSeconds < AreaEditorLimits.EditorIdleSeconds && IsOnline(session.EditorCDKey);
        }

        // Records a change a DM made to the area. The change makes that DM the area's editor, and each
        // further one keeps their hold alive. Call it only once the change has happened.
        private static void NoteChange(uint dm, AreaEditorSession session)
        {
            var cdKey = GetCDKey(dm) ?? string.Empty;
            if (session.EditorCDKey != cdKey)
            {
                session.EditorCDKey = cdKey;
                session.EditorName = GetName(DMPresence.GetDM(dm));

                // One line per editing turn; tile changes are not logged one by one.
                Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} started editing custom area '{session.Name}' ({session.Id}).");
            }

            session.LastEditUtc = DateTime.UtcNow;
        }

        /// <summary>
        /// Applies the DM's current tool at a spot in the area, given in game units from the area's south-west corner.
        /// </summary>
        /// <returns>A message for the DM; empty when the change simply happened.</returns>
        public static string UseTool(uint dm, AreaEditorSession session, float x, float y)
        {
            var state = GetToolState(dm);

            // Pick and Copy only read the area, so another DM's hold does not stop them.
            var readsOnly = state.Tool == AreaEditorTool.Pick || state.Tool == AreaEditorTool.Copy;
            var error = readsOnly ? CheckAccess(dm, session) : CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;

            var tileset = session.Tileset;
            var grid = session.Grid;
            var (col, row) = AreaEditorTileMath.CellAt(x, y, grid.Width, grid.Height);
            var vertex = AreaEditorTileMath.NearestVertex(x, y, grid.Width, grid.Height);

            AreaEditorEditResult result;
            switch (state.Tool)
            {
                case AreaEditorTool.Terrain:
                    // Tool choices follow the DM from area to area, so a choice may belong to another tileset.
                    if (!tileset.Terrains.Contains(state.Terrain, StringComparer.OrdinalIgnoreCase)) return "Pick a terrain first.";
                    var vertices = state.Brush == AreaEditorBrush.Tile
                        ? AreaEditorTileMath.CellCornerVertices(col, row)
                        : new[] { vertex };
                    result = AreaEditorTileEngine.PaintTerrain(tileset, grid, vertices, state.Terrain);
                    break;

                case AreaEditorTool.Crosser:
                    if (!string.IsNullOrEmpty(state.Crosser) && !tileset.Crossers.Contains(state.Crosser, StringComparer.OrdinalIgnoreCase))
                        return "Pick a road, stream or wall first.";
                    var edge = AreaEditorTileMath.NearestEdge(x, y, grid.Width, grid.Height);
                    result = AreaEditorTileEngine.PaintCrosser(tileset, grid, edge.EdgeColumn, edge.EdgeRow,
                        edge.Vertical, state.Crosser ?? string.Empty);
                    break;

                case AreaEditorTool.Raise:
                case AreaEditorTool.Lower:
                    var delta = state.Tool == AreaEditorTool.Raise ? 1 : -1;
                    result = state.Brush == AreaEditorBrush.Tile
                        ? AreaEditorTileEngine.AdjustCellElevation(tileset, grid, col, row, delta)
                        : AreaEditorTileEngine.AdjustElevation(tileset, grid, vertex.Col, vertex.Row, delta);
                    break;

                case AreaEditorTool.Tile:
                    if (state.Entry == null || !tileset.Entries.Contains(state.Entry)) return "Pick a tile first.";
                    result = AreaEditorTileEngine.PlaceEntry(tileset, grid, col, row, state.Entry, state.Orientation);
                    break;

                case AreaEditorTool.Rotate:
                    result = AreaEditorTileEngine.Rotate(tileset, grid, col, row);
                    break;

                case AreaEditorTool.Erase:
                    result = AreaEditorTileEngine.Erase(tileset, grid, col, row);
                    break;

                case AreaEditorTool.Pick:
                    return PickTile(dm, session, state, col, row);

                case AreaEditorTool.Copy:
                    return CopyTiles(session, state, col, row);

                case AreaEditorTool.Paste:
                    if (state.Clipboard == null) return "Copy some tiles first.";
                    if (!string.Equals(state.Clipboard.TilesetResRef, tileset.ResRef, StringComparison.OrdinalIgnoreCase))
                        return "Those tiles were copied from an area with a different tileset.";
                    result = AreaEditorTileEngine.Paste(tileset, grid, state.Clipboard, col, row);
                    break;

                default:
                    return string.Empty;
            }

            return Commit(dm, session, result, true);
        }

        /// <summary>
        /// Replaces every tile of the area with one terrain, at ground level.
        /// </summary>
        /// <returns>A message for the DM; empty when the change simply happened.</returns>
        public static string FillAll(uint dm, AreaEditorSession session, string terrain)
        {
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;
            if (string.IsNullOrEmpty(terrain)) return "Pick a terrain first.";

            return Commit(dm, session, AreaEditorTileEngine.Fill(session.Tileset, session.Grid, terrain), true);
        }

        /// <summary>
        /// Takes back the last tile change.
        /// </summary>
        /// <returns>A message for the DM; empty when the change simply happened.</returns>
        public static string Undo(uint dm, AreaEditorSession session)
        {
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;
            if (!session.History.CanUndo) return "Nothing to undo.";

            ApplyChanges(dm, session, session.History.Undo());
            return string.Empty;
        }

        /// <summary>
        /// Reapplies the tile change last taken back.
        /// </summary>
        /// <returns>A message for the DM; empty when the change simply happened.</returns>
        public static string Redo(uint dm, AreaEditorSession session)
        {
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;
            if (!session.History.CanRedo) return "Nothing to redo.";

            ApplyChanges(dm, session, session.History.Redo());
            return string.Empty;
        }

        /// <summary>What a DM is told when they try to paint the ground they stand on while their tools are on another area.</summary>
        public const string ToolsElsewhereText = "Your tools are on another area. Use Map on the Areas tab for this one.";

        /// <summary>
        /// Lets a DM use their tool by clicking the ground of the custom area they stand in. Every click
        /// applies the tool and asks for the next one; cancelling the cursor (right click or Escape) ends it.
        /// </summary>
        /// <returns>An error message, or an empty string when the cursor is up.</returns>
        public static string StartGroundPainting(uint dm)
        {
            var session = GetCurrentSession(dm);
            if (session == null) return "Stand in a custom area first.";

            // The tools, and the choices made for them, belong to the area opened with Map.
            if (GetBuildSession(dm) != session) return ToolsElsewhereText;

            // Putting the cursor up changes nothing, and the tool may only read the area. Each click
            // is checked when it comes (UseTool), so another DM's hold stops a change, never the cursor.
            var error = CheckAccess(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;

            AskForGroundClick(dm, session.Id, "Click the ground to use your tool there. Right click to stop.");
            return string.Empty;
        }

        private static void AskForGroundClick(uint dm, string areaId, string message)
        {
            var controlled = DMPresence.GetControlledCreature(DMPresence.GetDM(dm));
            Targeting.EnterTargetingMode(controlled, ObjectType.All, message, target =>
            {
                // The DM may have walked out, the area may have been unloaded, or the DM may have opened
                // another area's map, since the cursor came up.
                var session = GetCurrentSession(dm);
                if (session == null || session.Id != areaId || GetBuildSession(dm) != session) return;

                // A ground click arrives as the area itself; a clicked object stands for the ground under it.
                if (target == session.Area || (GetIsObjectValid(target) && GetArea(target) == session.Area))
                {
                    var position = target == session.Area ? GetTargetingModeSelectedPosition() : GetPosition(target);
                    var result = UseTool(dm, session, position.X, position.Y);
                    if (!string.IsNullOrEmpty(result)) DMPresence.SendMessage(dm, result);
                }

                AskForGroundClick(dm, areaId, string.Empty);
            });
        }

        private static string PickTile(uint dm, AreaEditorSession session, AreaEditorToolState state, int col, int row)
        {
            var tile = session.Grid.Get(col, row);
            var entry = session.Tileset.Entries.FirstOrDefault(candidate =>
                candidate.Kind == AreaEditorPaletteKind.Tile && candidate.TileIds.Count == 1 &&
                candidate.TileIds[0] == tile.TileId);
            if (entry == null) return "That tile is not in the tile list.";

            state.Entry = entry;
            state.Orientation = tile.Orientation;
            state.Tool = AreaEditorTool.Tile;
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, ToolChanged = true });
            return $"Picked {entry.Label}.";
        }

        private static string CopyTiles(AreaEditorSession session, AreaEditorToolState state, int col, int row)
        {
            if (!state.TakeCopyCorner(session.Id, col, row, out var anchorCol, out var anchorRow))
                return "First corner set. Click the opposite corner.";

            state.Clipboard = AreaEditorClipboard.Copy(session.Tileset, session.Grid, anchorCol, anchorRow, col, row);
            return $"Copied {state.Clipboard.Width} x {state.Clipboard.Height} tiles. Use Paste to place them.";
        }

        private static string Commit(uint dm, AreaEditorSession session, AreaEditorEditResult result, bool recordHistory)
        {
            if (!result.Accepted) return result.Message;
            if (result.Changes.Count == 0) return string.Empty;

            if (recordHistory) session.History.Push(result.Changes);
            ApplyChanges(dm, session, result.Changes);
            return result.Message;
        }

        // Updates the grid mirror, the live area and every open map window.
        private static void ApplyChanges(uint dm, AreaEditorSession session, IReadOnlyList<AreaEditorTileChange> changes)
        {
            if (changes.Count == 0) return;

            session.Grid.Apply(changes);

            var width = session.Grid.Width;
            var json = new StringBuilder("[");
            for (var index = 0; index < changes.Count; index++)
            {
                var change = changes[index];
                if (index > 0) json.Append(',');
                json.Append("{\"index\":").Append(change.Row * width + change.Col)
                    .Append(",\"tileid\":").Append(change.After.TileId)
                    .Append(",\"orientation\":").Append(change.After.Orientation)
                    .Append(",\"height\":").Append(change.After.Height)
                    .Append('}');
            }

            json.Append(']');
            SetTileJson(session.Area, JsonParse(json.ToString()), TileUpdateFlags);

            session.IsDirty = true;
            session.Revision++;
            NoteChange(dm, session);
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, TileChanges = changes });
        }

        private static bool IsOnline(string cdKey)
        {
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (GetPCPublicCDKey(DMPresence.GetControlledCreature(player)) == cdKey) return true;
            }

            return false;
        }
    }
}
