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
        private const int PaletteRowsPerPage = 20;
        private const int ToolsPerRow = 4;
        private const string RemoveCrosserText = "(Remove)";

        private readonly List<(string Text, string Value, AreaEditorPaletteEntry Entry)> _paletteItems = new();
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

        public GuiBindingList<string> PaletteNames { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> PaletteSelections { get => Get<GuiBindingList<bool>>(); set => Set(value); }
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

        public string TilesNotice { get => Get<string>(); set => Set(value); }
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
            PaletteNames = new GuiBindingList<string>();
            PaletteSelections = new GuiBindingList<bool>();
            PalettePageNumbers = new GuiBindingList<GuiComboEntry>();
            PalettePageIndex = 0;
            TilesNotice = "Enter a custom area to edit its tiles.";
            ToolHint = string.Empty;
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
            TilesNotice = session == null ? "Enter a custom area to edit its tiles." : string.Empty;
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
            ToolHint = GetToolHint(state.Tool);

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
                            _paletteItems.Add((terrain, terrain, null));
                        break;

                    case AreaEditorTool.Crosser:
                        _paletteItems.Add((RemoveCrosserText, string.Empty, null));
                        foreach (var crosser in tileset.Crossers)
                            _paletteItems.Add((crosser, crosser, null));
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
                _paletteItems.Add((text, string.Empty, entry));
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

        private bool IsPaletteItemChosen((string Text, string Value, AreaEditorPaletteEntry Entry) item, AreaEditorToolState state)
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
            var pagination = GuiPaginationState.Create(_paletteItems.Count, PaletteRowsPerPage, PalettePageIndex);
            Quietly(() =>
            {
                PalettePageNumbers = pagination.PageNumbers;
                PalettePageIndex = pagination.SelectedPageIndex;
            });

            var names = new GuiBindingList<string>();
            var selections = new GuiBindingList<bool>();
            foreach (var item in _paletteItems.Skip(pagination.SelectedPageIndex * PaletteRowsPerPage).Take(PaletteRowsPerPage))
            {
                names.Add(item.Text);
                selections.Add(IsPaletteItemChosen(item, state));
            }

            PaletteNames = names;
            PaletteSelections = selections;
        }

        public Action OnSelectPaletteRow() => () =>
        {
            var index = PalettePageIndex * PaletteRowsPerPage + NuiGetEventArrayIndex();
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
