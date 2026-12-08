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
        public const int PaletteColumns = 5;

        /// <summary>Rows of picture buttons on one palette page.</summary>
        public const int PaletteRows = 3;

        /// <summary>The group that holds the preview drawing.</summary>
        public const string PreviewElement = "dmareaeditor_preview";

        /// <summary>The side of the preview group, in pixels: the drawing plus room for the group's own margin.</summary>
        public const float PreviewPanelSize = AreaEditorPreviewLayout.Size + 12f;

        private const int PaletteCellsPerPage = PaletteColumns * PaletteRows;
        private const int ToolsPerRow = 4;
        private const string RemoveCrosserText = "(Remove)";
        private const string NoAreaHint = "Enter a custom area to edit its tiles.";

        private readonly List<(string Text, string Value, AreaEditorPaletteEntry Entry, string Image)> _paletteItems = new();

        // The picture binds the client already has, by bind name: a page turn resends only what changed.
        private readonly Dictionary<string, object> _pictureBinds = new();
        private AreaEditorTileset _paletteTileset;
        private AreaEditorTool _paletteTool = AreaEditorTool.Terrain;

        // Three rows of tool toggles hold tools 0-3, 4-7 and 8-9; a row without the chosen tool shows -1.
        public int ToolRowA
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading && value >= 0)
                    SelectTool((AreaEditorTool)value);
            }
        }

        public int ToolRowB
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading && value >= 0)
                    SelectTool((AreaEditorTool)(value + ToolsPerRow));
            }
        }

        public int ToolRowC
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading && value >= 0)
                    SelectTool((AreaEditorTool)(value + 2 * ToolsPerRow));
            }
        }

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

        public int PaletteKindValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    BuildPalette(true);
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
            ToolRowA = 0;
            ToolRowB = -1;
            ToolRowC = -1;
            BrushValue = 0;
            PaletteKindValue = 0;
            PaletteSearch = string.Empty;
            PalettePageNumbers = new GuiBindingList<GuiComboEntry>();
            PalettePageIndex = 0;
            PreviewName = string.Empty;
            ToolHint = NoAreaHint;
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
            WatchOnClient(model => model.ToolRowA);
            WatchOnClient(model => model.ToolRowB);
            WatchOnClient(model => model.ToolRowC);
            WatchOnClient(model => model.BrushValue);
            WatchOnClient(model => model.PaletteKindValue);
            WatchOnClient(model => model.PaletteSearch);
            WatchOnClient(model => model.PalettePageIndex);
        }

        private void RepublishTileInputs()
        {
            OnPropertyChanged(nameof(ToolRowA));
            OnPropertyChanged(nameof(ToolRowB));
            OnPropertyChanged(nameof(ToolRowC));
            OnPropertyChanged(nameof(BrushValue));
            OnPropertyChanged(nameof(PaletteKindValue));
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
                _paletteTool = (AreaEditorTool)(-1);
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

            if (state.Entry != null && !tileset.Entries.Contains(state.Entry))
                state.Entry = null;
        }

        // Shows the DM's tool choices in the window: the toggles, brush, facing and palette.
        private void SyncToolState()
        {
            var state = AreaEditor.GetToolState(Player);
            var tool = (int)state.Tool;

            Quietly(() =>
            {
                ToolRowA = tool < ToolsPerRow ? tool : -1;
                ToolRowB = tool >= ToolsPerRow && tool < 2 * ToolsPerRow ? tool - ToolsPerRow : -1;
                ToolRowC = tool >= 2 * ToolsPerRow ? tool - 2 * ToolsPerRow : -1;
                BrushValue = (int)state.Brush;
            });

            FacingText = $"Facing: {state.Orientation * 90} degrees";
            var inArea = CurrentSession(Player) != null;
            IsTileTool = inArea && state.Tool == AreaEditorTool.Tile;
            UsesBrush = inArea && (state.Tool == AreaEditorTool.Terrain || state.Tool == AreaEditorTool.Raise ||
                                   state.Tool == AreaEditorTool.Lower);
            ToolHint = inArea ? GetToolHint(state.Tool) : NoAreaHint;

            BuildPalette(_paletteTool != state.Tool);
            _paletteTool = state.Tool;
        }

        private void SelectTool(AreaEditorTool tool)
        {
            var session = CurrentSession(Player);
            if (session == null)
            {
                RefuseToolChange();
                return;
            }

            if ((tool == AreaEditorTool.Raise || tool == AreaEditorTool.Lower) && !session.Tileset.CanChangeHeight)
            {
                RefuseToolChange();
                ShowStatus("This tileset has no ground height to change.");
                return;
            }

            AreaEditor.GetToolState(Player).Tool = tool;
            SyncToolState();
            ShowStatus(string.Empty);
        }

        // Puts the toggles back on the tool still in use.
        private void RefuseToolChange()
        {
            SyncToolState();
            _refusedInputs.Add(nameof(ToolRowA));
            _refusedInputs.Add(nameof(ToolRowB));
            _refusedInputs.Add(nameof(ToolRowC));
        }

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
                    return "Click a tile to make it your Place Tile choice, facing included.";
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

        // Fills the palette for the chosen tool: terrains, roads and walls, or the tileset's tiles.
        private void BuildPalette(bool resetPage)
        {
            var state = AreaEditor.GetToolState(Player);
            var tileset = CurrentSession(Player)?.Tileset;
            _paletteItems.Clear();

            if (tileset != null)
            {
                switch (state.Tool)
                {
                    case AreaEditorTool.Terrain:
                        foreach (var terrain in tileset.Terrains)
                            _paletteItems.Add((terrain, terrain, null, GetTerrainImage(tileset, terrain)));
                        break;

                    case AreaEditorTool.Crosser:
                        _paletteItems.Add((RemoveCrosserText, string.Empty, null, string.Empty));
                        foreach (var crosser in tileset.Crossers)
                            _paletteItems.Add((crosser, crosser, null, GetCrosserImage(tileset, crosser)));
                        break;

                    case AreaEditorTool.Tile:
                        AddTileItems(tileset);
                        break;
                }
            }

            if (resetPage)
                Quietly(() => PalettePageIndex = 0);

            ShowPalettePage();
        }

        private void AddTileItems(AreaEditorTileset tileset)
        {
            var search = (PaletteSearch ?? string.Empty).Trim();
            foreach (var entry in tileset.Entries)
            {
                if (!MatchesKind(entry.Kind))
                    continue;

                var label = entry.Label ?? string.Empty;
                if (search.Length > 0 && label.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var text = entry.Columns * entry.Rows > 1 ? $"{label} ({entry.Columns} x {entry.Rows})" : label;
                _paletteItems.Add((text, string.Empty, entry, entry.Icon ?? string.Empty));
            }
        }

        private bool MatchesKind(AreaEditorPaletteKind kind)
        {
            switch (PaletteKindValue)
            {
                case 1: return kind == AreaEditorPaletteKind.Tile;
                case 2: return kind == AreaEditorPaletteKind.Feature;
                case 3: return kind == AreaEditorPaletteKind.Group;
                default: return true;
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

        private bool IsPaletteItemChosen(
            (string Text, string Value, AreaEditorPaletteEntry Entry, string Image) item, AreaEditorToolState state)
        {
            switch (state.Tool)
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
            SetPictureBind($"Palette{cell}Visible", visible);
            SetPictureBind($"Palette{cell}Label", label);
            SetPictureBind($"Palette{cell}Image", image);
            SetPictureBind($"Palette{cell}HasPicture", visible && image.Length > 0);
            SetPictureBind($"Palette{cell}Selected", visible && selected);
        }

        // Sends a picture bind unless the client already has this value.
        private void SetPictureBind<T>(string bindName, T value)
        {
            if (_pictureBinds.TryGetValue(bindName, out var last) && Equals(last, value))
                return;

            _pictureBinds[bindName] = value;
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
                switch (state.Tool)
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
            if (_pictureBinds.TryGetValue(bindName, out var last) && Equals(last, json))
                return;

            _pictureBinds[bindName] = json;
            Set(new GuiJsonText(json), bindName);
        }

        public Action OnClickPaletteCell(int cell) => () =>
        {
            var index = PalettePageIndex * PaletteCellsPerPage + cell;
            if (index < 0 || index >= _paletteItems.Count)
                return;

            var item = _paletteItems[index];
            var state = AreaEditor.GetToolState(Player);
            switch (state.Tool)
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

            ShowPalettePage();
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
