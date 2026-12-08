using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public partial class DMAreaEditorViewModel
    {
        /// <summary>Picture buttons per row of the palette.</summary>
        public const int PaletteColumns = 4;

        /// <summary>Rows of picture buttons on one palette page.</summary>
        public const int PaletteRows = 4;

        /// <summary>The group that holds the preview drawing.</summary>
        public const string PreviewElement = "dmareaeditor_preview";

        /// <summary>The side of the preview group, in pixels: the drawing plus room for the group's own margin.</summary>
        public const float PreviewPanelSize = AreaEditorPreviewLayout.Size + 12f;

        private const int PaletteCellsPerPage = PaletteColumns * PaletteRows;
        private const string RemoveCrosserText = "(Remove)";

        // The pictures on offer. Each knows the placing tool it belongs to: a search lists every line's.
        private readonly List<(string Text, string Value, AreaEditorPaletteEntry Entry, string Image, AreaEditorTool Tool)> _paletteItems = new();

        // The binds the client already has, by bind name: a page turn or a menu click resends only what changed.
        private readonly Dictionary<string, object> _sentBinds = new();
        private AreaEditorTileset _paletteTileset;

        // The menu line the palette was last filled for. Another line starts on the page of its own choice.
        private int _paletteMenuIndex = -1;

        public int BrushValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading && Enum.IsDefined(typeof(AreaEditorBrush), value))
                    AreaEditor.GetToolState(Player).Brush = (AreaEditorBrush)value;
            }
        }

        public string PaletteSearch
        {
            get => Get<string>();
            set
            {
                Set(value);
                if (!_loading)
                    BuildPalette(true);
            }
        }

        public GuiBindingList<GuiComboEntry> PalettePageNumbers { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int PalettePageIndex
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    ShowPalettePage();
            }
        }

        public string PreviewName { get => Get<string>(); set => Set(value); }
        public string ToolHint { get => Get<string>(); set => Set(value); }
        public string FacingText { get => Get<string>(); set => Set(value); }
        public bool IsTileTool { get => Get<bool>(); set => Set(value); }
        public bool UsesBrush { get => Get<bool>(); set => Set(value); }
        public bool CanUndo { get => Get<bool>(); set => Set(value); }
        public bool CanRedo { get => Get<bool>(); set => Set(value); }

        private void InitializeTiles()
        {
            BrushValue = 0;
            PaletteSearch = string.Empty;
            PalettePageNumbers = new GuiBindingList<GuiComboEntry>();
            PalettePageIndex = 0;
            PreviewName = string.Empty;
            ToolHint = AreaEditorToolMenu.NoAreaReason;
            ShowMenu();
            for (var cell = 0; cell < PaletteCellsPerPage; cell++)
                ShowPaletteCell(cell, false, string.Empty, string.Empty, false);
            ShowPreview(AreaEditorPreviewContent.Empty());

            // The preview's drawing never changes: what it shows comes from its binds.
            SetGroupLayout(PreviewElement, JsonParse(AreaEditorPreviewLayout.Build()));
            FacingText = "Facing: 0 degrees";
            IsTileTool = false;
            UsesBrush = false;
            CanUndo = false;
            CanRedo = false;
        }

        private void WatchTiles()
        {
            WatchOnClient(model => model.BrushValue);
            WatchOnClient(model => model.PaletteSearch);
            WatchOnClient(model => model.PalettePageIndex);
        }

        private void RepublishTileInputs()
        {
            // The menu buttons are inputs too: a tab switch does not send them again by itself.
            ForgetMenuButtons();
            ShowMenu();

            OnPropertyChanged(nameof(BrushValue));
            OnPropertyChanged(nameof(PaletteSearch));
            OnPropertyChanged(nameof(PalettePageNumbers));
            OnPropertyChanged(nameof(PalettePageIndex));
        }

        private void RefreshTilesTab()
        {
            RefreshTileSession(CurrentSession(Player));
        }

        // Reads the DM's tool choices again and checks them against the tileset of the area they stand in.
        private void RefreshTileSession(AreaEditorSession session)
        {
            if (session != null)
                EnsureToolDefaults(session.Tileset);

            if (!ReferenceEquals(_paletteTileset, session?.Tileset))
            {
                _paletteTileset = session?.Tileset;
                _paletteMenuIndex = -1;
            }

            SyncToolState();
            UpdateEditState(session);
        }


        // A DM keeps one tool state across areas, so drop choices the current tileset does not have.
        private void EnsureToolDefaults(AreaEditorTileset tileset)
        {
            var state = AreaEditor.GetToolState(Player);
            if (string.IsNullOrEmpty(state.Terrain) || !tileset.Terrains.Contains(state.Terrain))
                state.Terrain = tileset.Terrains.FirstOrDefault() ?? string.Empty;

            if (!string.IsNullOrEmpty(state.Crosser) && !tileset.Crossers.Contains(state.Crosser))
                state.Crosser = string.Empty;

            state.KeepOnlyEntriesOf(tileset.Entries);

            // Pictures this tileset does not have give way to the first line it can use, and an editing
            // tool it cannot use is put away.
            var shown = AreaEditorToolMenu.Items[AreaEditorToolMenu.ShownIndex(state)];
            var inUse = AreaEditorToolMenu.Items[AreaEditorToolMenu.IndexOf(state.Tool, state.TileKind)];
            if (!AreaEditorToolMenu.IsAvailable(shown, tileset))
                Use(state, AreaEditorToolMenu.FirstAvailable(tileset));
            else if (!AreaEditorToolMenu.IsAvailable(inUse, tileset))
                state.Tool = state.PlaceTool;
        }

        private static void Use(AreaEditorToolState state, AreaEditorToolMenuItem item)
        {
            if (item == null)
                return;

            state.Tool = item.Tool;
            if (item.Tool == AreaEditorTool.Tile)
                state.TileKind = item.Kind;
        }

        // Shows the DM's tool choices in the window: the menu, brush, facing and palette.
        private void SyncToolState()
        {
            var state = AreaEditor.GetToolState(Player);
            var menuIndex = AreaEditorToolMenu.ShownIndex(state);

            Quietly(() => BrushValue = (int)state.Brush);
            ShowMenu();

            FacingText = $"Facing: {state.Orientation * 90} degrees";
            var inArea = CurrentSession(Player) != null;
            IsTileTool = inArea && state.PlaceTool == AreaEditorTool.Tile;
            UsesBrush = inArea && (state.Tool == AreaEditorTool.Terrain || state.Tool == AreaEditorTool.Raise ||
                                   state.Tool == AreaEditorTool.Lower);
            ToolHint = inArea ? GetToolHint(state.Tool) : AreaEditorToolMenu.NoAreaReason;

            BuildPalette(_paletteMenuIndex != menuIndex);
            _paletteMenuIndex = menuIndex;
        }

        private static string MenuToggledBind(int index) => $"Menu{index}Toggled";

        // Shows which lines of the menu are pressed and which lines the tileset offers.
        private void ShowMenu()
        {
            var state = AreaEditor.GetToolState(Player);
            var tileset = CurrentSession(Player)?.Tileset;
            for (var index = 0; index < AreaEditorToolMenu.Items.Count; index++)
            {
                var why = AreaEditorToolMenu.WhyUnavailable(AreaEditorToolMenu.Items[index], tileset);
                SetCachedBind(MenuToggledBind(index), AreaEditorToolMenu.IsPressed(index, state));
                SetCachedBind($"Menu{index}Enabled", why.Length == 0);
                SetCachedBind($"Menu{index}Why", why);
            }
        }

        // Makes the next ShowMenu send every button's state, whatever was sent before.
        private void ForgetMenuButtons()
        {
            for (var index = 0; index < AreaEditorToolMenu.Items.Count; index++)
                _sentBinds.Remove(MenuToggledBind(index));
        }

        public Action OnClickMenu(int index) => () =>
        {
            // A click presses the button in or out on the client by itself, so the menu no longer shows
            // what was sent. Every button is sent again, so the pressed lines are the ones in use.
            ForgetMenuButtons();

            var session = CurrentSession(Player);
            var item = AreaEditorToolMenu.Items[index];
            if (session == null || !AreaEditorToolMenu.IsAvailable(item, session.Tileset))
            {
                ShowMenu();
                return;
            }

            AreaEditorToolMenu.Click(AreaEditor.GetToolState(Player), item);
            SyncToolState();
            ShowStatus(string.Empty);
        };

        private static string GetToolHint(AreaEditorTool tool)
        {
            switch (tool)
            {
                case AreaEditorTool.Terrain:
                    return "Click the map or the ground to paint the chosen terrain.";
                case AreaEditorTool.Crosser:
                    return "Click near a tile edge to draw the chosen road, stream or wall. (Remove) clears it.";
                case AreaEditorTool.Raise:
                    return "Click to raise the ground at a corner or tile. Brush picks which.";
                case AreaEditorTool.Lower:
                    return "Click to lower the ground at a corner or tile. Brush picks which.";
                case AreaEditorTool.Tile:
                    return "Click to stamp the chosen tile, feature or group. Turn rotates a single tile.";
                case AreaEditorTool.Rotate:
                    return "Click a tile to turn it a quarter turn.";
                case AreaEditorTool.Pick:
                    return "Click a tile to make it your choice under Tiles, facing included.";
                case AreaEditorTool.Erase:
                    return "Click a tile to reset it to plain ground.";
                case AreaEditorTool.Copy:
                    return "Click two opposite corners on the map to copy the tiles between them.";
                case AreaEditorTool.Paste:
                    return "Click a tile to paste the copied tiles there.";
                default:
                    return string.Empty;
            }
        }

        // Fills the palette with the pictures of the placing line shown: terrains, roads and walls, or the
        // tileset's tiles, features or groups. A search looks in every line at once, so a name is found
        // whichever line it is filed under.
        private void BuildPalette(bool showChosen)
        {
            var state = AreaEditor.GetToolState(Player);
            var tileset = CurrentSession(Player)?.Tileset;
            _paletteItems.Clear();

            if (tileset != null)
            {
                if (SearchText().Length == 0)
                {
                    AddLine(tileset, state.PlaceTool, state.TileKind);
                }
                else
                {
                    foreach (var line in AreaEditorToolMenu.SearchOrder)
                        AddLine(tileset, line.Tool, line.Kind);
                }
            }

            // Start on the page that holds the choice, so a picked tile or a list gone back to shows it.
            if (showChosen)
            {
                var chosen = _paletteItems.FindIndex(item => IsPaletteItemChosen(item, state));
                Quietly(() => PalettePageIndex = Math.Max(0, chosen) / PaletteCellsPerPage);
            }

            ShowPalettePage();
        }

        private string SearchText()
        {
            return (PaletteSearch ?? string.Empty).Trim();
        }

        private bool MatchesSearch(string label)
        {
            var search = SearchText();
            return search.Length == 0 || (label ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Adds the pictures of one placing line that the search lets through.
        private void AddLine(AreaEditorTileset tileset, AreaEditorTool tool, AreaEditorPaletteKind kind)
        {
            switch (tool)
            {
                case AreaEditorTool.Terrain:
                    foreach (var terrain in tileset.Terrains.Where(MatchesSearch))
                        _paletteItems.Add((terrain, terrain, null, GetTerrainImage(tileset, terrain), tool));
                    break;

                case AreaEditorTool.Crosser:
                    if (tileset.Crossers.Count > 0 && MatchesSearch(RemoveCrosserText))
                        _paletteItems.Add((RemoveCrosserText, string.Empty, null, string.Empty, tool));
                    foreach (var crosser in tileset.Crossers.Where(MatchesSearch))
                        _paletteItems.Add((crosser, crosser, null, GetCrosserImage(tileset, crosser), tool));
                    break;

                case AreaEditorTool.Tile:
                    AddTileItems(tileset, kind);
                    break;
            }
        }

        private void AddTileItems(AreaEditorTileset tileset, AreaEditorPaletteKind kind)
        {
            foreach (var entry in tileset.Entries)
            {
                if (entry.Kind != kind || !MatchesSearch(entry.Label))
                    continue;

                var label = entry.Label ?? string.Empty;
                var text = entry.Columns * entry.Rows > 1 ? $"{label} ({entry.Columns} x {entry.Rows})" : label;
                _paletteItems.Add((text, string.Empty, entry, entry.Icon ?? string.Empty, AreaEditorTool.Tile));
            }
        }

        // The map picture that stands for a terrain: its plain tile.
        private static string GetTerrainImage(AreaEditorTileset tileset, string terrain)
        {
            return tileset.TerrainTiles.TryGetValue(terrain, out var tileId) ? tileset.GetTileImage(tileId) : string.Empty;
        }

        // The map picture that stands for a road, stream or wall: a straight piece of it.
        private static string GetCrosserImage(AreaEditorTileset tileset, string crosser)
        {
            return tileset.CrosserTiles.TryGetValue(crosser, out var tileId) ? tileset.GetTileImage(tileId) : string.Empty;
        }

        // The choice of the line shown: what a click places once no editing tool is in use.
        private bool IsPaletteItemChosen(
            (string Text, string Value, AreaEditorPaletteEntry Entry, string Image, AreaEditorTool Tool) item,
            AreaEditorToolState state)
        {
            if (item.Tool != state.PlaceTool)
                return false;

            switch (item.Tool)
            {
                case AreaEditorTool.Terrain: return item.Value == state.Terrain;
                case AreaEditorTool.Crosser: return item.Value == (state.Crosser ?? string.Empty);
                case AreaEditorTool.Tile: return ReferenceEquals(item.Entry, state.Entry);
                default: return false;
            }
        }

        private void ShowPalettePage()
        {
            var state = AreaEditor.GetToolState(Player);
            var pagination = GuiPaginationState.Create(_paletteItems.Count, PaletteCellsPerPage, PalettePageIndex);
            Quietly(() =>
            {
                PalettePageNumbers = pagination.PageNumbers;
                PalettePageIndex = pagination.SelectedPageIndex;
            });

            var first = pagination.SelectedPageIndex * PaletteCellsPerPage;
            for (var cell = 0; cell < PaletteCellsPerPage; cell++)
            {
                var index = first + cell;
                if (index >= _paletteItems.Count)
                {
                    ShowPaletteCell(cell, false, string.Empty, string.Empty, false);
                    continue;
                }

                var item = _paletteItems[index];
                ShowPaletteCell(cell, true, item.Text, item.Image, IsPaletteItemChosen(item, state));
            }

            ShowChosenPreview();
        }

        private void ShowPaletteCell(int cell, bool visible, string label, string image, bool selected)
        {
            SetCachedBind($"Palette{cell}Visible", visible);
            SetCachedBind($"Palette{cell}Label", label);
            SetCachedBind($"Palette{cell}Image", image);
            SetCachedBind($"Palette{cell}HasPicture", visible && image.Length > 0);
            SetCachedBind($"Palette{cell}Selected", visible && selected);
        }

        // Sends a picture bind unless the client already has this value.
        private void SetCachedBind<T>(string bindName, T value)
        {
            if (_sentBinds.TryGetValue(bindName, out var last) && Equals(last, value))
                return;

            _sentBinds[bindName] = value;
            Set(value, bindName);
        }

        // Draws the DM's current choice as it will be placed: a terrain, a road or wall, or a tile or group.
        private void ShowChosenPreview()
        {
            var state = AreaEditor.GetToolState(Player);
            var tileset = CurrentSession(Player)?.Tileset;
            var content = AreaEditorPreviewContent.Empty();
            var name = string.Empty;

            if (tileset != null)
            {
                switch (state.PlaceTool)
                {
                    case AreaEditorTool.Terrain:
                        name = state.Terrain ?? string.Empty;
                        if (tileset.TerrainTiles.TryGetValue(name, out var terrainTile))
                            content = BuildPreview(tileset, new[] { terrainTile }, 1, 1, 0);
                        break;

                    case AreaEditorTool.Crosser:
                        name = string.IsNullOrEmpty(state.Crosser) ? RemoveCrosserText : state.Crosser;
                        if (tileset.CrosserTiles.TryGetValue(state.Crosser ?? string.Empty, out var crosserTile))
                            content = BuildPreview(tileset, new[] { crosserTile }, 1, 1, 0);
                        break;

                    case AreaEditorTool.Tile:
                        if (state.Entry != null)
                        {
                            name = state.Entry.Label ?? string.Empty;
                            content = BuildPreview(
                                tileset, state.Entry.TileIds, state.Entry.Columns, state.Entry.Rows, state.Orientation);
                        }

                        break;
                }
            }

            PreviewName = name;
            ShowPreview(content);
        }

        private static AreaEditorPreviewContent BuildPreview(
            AreaEditorTileset tileset, IReadOnlyList<int> tileIds, int columns, int rows, int orientation)
        {
            return AreaEditorPreviewContent.Build(tileset, tileIds, columns, rows, orientation, AreaEditor.GetTilePicture);
        }

        private void ShowPreview(AreaEditorPreviewContent content)
        {
            foreach (var (bindName, json) in content.Binds)
                SetJsonBind(bindName, json);
        }

        // Sends an array bind unless the client already has this value.
        private void SetJsonBind(string bindName, string json)
        {
            if (_sentBinds.TryGetValue(bindName, out var last) && Equals(last, json))
                return;

            _sentBinds[bindName] = json;
            Set(new GuiJsonText(json), bindName);
        }

        public Action OnClickPaletteCell(int cell) => () =>
        {
            var index = PalettePageIndex * PaletteCellsPerPage + cell;
            if (index < 0 || index >= _paletteItems.Count)
                return;

            var item = _paletteItems[index];
            var state = AreaEditor.GetToolState(Player);
            switch (item.Tool)
            {
                case AreaEditorTool.Terrain:
                    state.Terrain = item.Value;
                    break;
                case AreaEditorTool.Crosser:
                    state.Crosser = item.Value;
                    break;
                case AreaEditorTool.Tile:
                    state.Entry = item.Entry;
                    break;
                default:
                    return;
            }

            // A picture is chosen to be placed: an editing tool in use is put away, and a picture a
            // search found in another line takes the menu to that line.
            state.Tool = item.Tool;
            SyncToolState();
        };

        public Action OnClickPreviousPalettePage() => () =>
        {
            PalettePageIndex = Math.Max(0, PalettePageIndex - 1);
        };

        public Action OnClickNextPalettePage() => () =>
        {
            PalettePageIndex = Math.Min(PalettePageNumbers.Count - 1, PalettePageIndex + 1);
        };

        public Action OnClickTurn() => () =>
        {
            var state = AreaEditor.GetToolState(Player);
            state.Orientation = (state.Orientation + 1) % 4;
            FacingText = $"Facing: {state.Orientation * 90} degrees";
            ShowChosenPreview();
        };

        public Action OnClickPaintOnGround() => () =>
        {
            ShowStatus(AreaEditor.StartGroundPainting(Player), "Click the ground to use your tool there. Right click to stop.");
        };

        public Action OnClickTilesMap() => () => DMPresence.ToggleWindow(Player, GuiWindowType.DMAreaEditorMap);

        public Action OnClickUndo() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            var message = AreaEditor.Undo(Player, session);
            UpdateEditState(session);
            ShowStatus(message);
        };

        public Action OnClickRedo() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            var message = AreaEditor.Redo(Player, session);
            UpdateEditState(session);
            ShowStatus(message);
        };

        public Action OnClickFillArea() => () =>
        {
            var session = CurrentSession(Player);
            if (session == null)
                return;

            var terrain = AreaEditor.GetToolState(Player).Terrain;
            if (string.IsNullOrEmpty(terrain))
            {
                ShowStatus("Pick a terrain first.");
                return;
            }

            // The prompt names this area and this terrain, so the answer applies to them and nothing else.
            var areaId = session.Id;
            ShowModal($"Replace every tile with {terrain}? This can be undone.", () => Fill(areaId, terrain), null, "Fill", "Cancel");
        };

        private void Fill(string areaId, string terrain)
        {
            var session = CurrentSession(Player);
            if (session == null || session.Id != areaId)
            {
                ShowStatus("You are no longer in that area. Nothing was changed.");
                return;
            }

            var message = AreaEditor.FillAll(Player, session, terrain);
            UpdateEditState(session);
            ShowStatus(message);
        }
    }
}
