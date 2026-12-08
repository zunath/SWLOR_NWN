using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public partial class DMAreaEditorViewModel
    {
        private const int AreasPerPage = 20;
        private const string DefaultAreaSize = "8";
        private static readonly Regex ExportNamePattern = new("^[a-z0-9_]{1,16}$", RegexOptions.Compiled);

        private List<AreaEditorSavedArea> _areas = new();
        private readonly List<AreaEditorSavedArea> _pageAreas = new();
        private string _selectedAreaId = string.Empty;
        private IReadOnlyList<AreaEditorTileset> _tilesets = new List<AreaEditorTileset>();

        public GuiBindingList<string> AreaNames { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> AreaSizes { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<string> AreaLoadedMarks { get => Get<GuiBindingList<string>>(); set => Set(value); }
        public GuiBindingList<bool> AreaSelections { get => Get<GuiBindingList<bool>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> AreaPageNumbers { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int AreaPageIndex
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    ShowAreaPage();
            }
        }

        public string AreaDetail { get => Get<string>(); set => Set(value); }
        public bool HasAreaSelection { get => Get<bool>(); set => Set(value); }
        public bool CanLoadArea { get => Get<bool>(); set => Set(value); }
        public bool IsAreaLoaded { get => Get<bool>(); set => Set(value); }

        // True when the Map button has a map to show: the chosen area is loaded, or the DM stands in a custom area.
        public bool CanOpenAreaMap { get => Get<bool>(); set => Set(value); }

        public bool LoadAtBoot
        {
            get => Get<bool>();
            set
            {
                Set(value);
                if (!_loading)
                    ApplyLoadAtBoot(value);
            }
        }

        public string NewAreaName { get => Get<string>(); set => Set(value); }
        public string NewAreaWidth { get => Get<string>(); set => Set(value); }
        public string NewAreaHeight { get => Get<string>(); set => Set(value); }
        public bool CanCreateArea { get => Get<bool>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> TilesetOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public GuiBindingList<GuiComboEntry> TerrainOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }
        public int SelectedTilesetValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                if (!_loading)
                    FillTerrainOptions();
            }
        }

        public int SelectedTerrainValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                _terrainPictureStart = AreaEditorPictureStrip.PageStart(value, TerrainPictureCount, TerrainCount);
                ShowTerrainPictures();
            }
        }

        /// <summary>Terrain picture buttons shown at a time under the New Area terrain choice.</summary>
        public const int TerrainPictureCount = 8;

        /// <summary>Whether the tileset has more terrains than the picture row shows at a time.</summary>
        public bool HasTerrainPages { get => Get<bool>(); set => Set(value); }
        public bool CanPageTerrainsBack { get => Get<bool>(); set => Set(value); }
        public bool CanPageTerrainsForward { get => Get<bool>(); set => Set(value); }

        // The first terrain the picture row shows.
        private int _terrainPictureStart;

        private int TerrainCount => _tilesets != null && SelectedTilesetValue >= 0 && SelectedTilesetValue < _tilesets.Count
            ? _tilesets[SelectedTilesetValue].Terrains.Count
            : 0;

        private void InitializeAreas()
        {
            AreaNames = new GuiBindingList<string>();
            AreaSizes = new GuiBindingList<string>();
            AreaLoadedMarks = new GuiBindingList<string>();
            AreaSelections = new GuiBindingList<bool>();
            AreaPageNumbers = new GuiBindingList<GuiComboEntry>();
            AreaPageIndex = 0;
            AreaDetail = string.Empty;
            HasAreaSelection = false;
            CanLoadArea = false;
            IsAreaLoaded = false;
            CanOpenAreaMap = false;
            LoadAtBoot = false;

            NewAreaName = string.Empty;
            NewAreaWidth = DefaultAreaSize;
            NewAreaHeight = DefaultAreaSize;
            TilesetOptions = new GuiBindingList<GuiComboEntry>();
            TerrainOptions = new GuiBindingList<GuiComboEntry>();
            SelectedTilesetValue = 0;
            SelectedTerrainValue = 0;
            CanCreateArea = false;

            _tilesets = AreaEditor.GetTilesets();
            var tilesetOptions = new GuiBindingList<GuiComboEntry>();
            for (var index = 0; index < _tilesets.Count; index++)
                tilesetOptions.Add(new GuiComboEntry($"{_tilesets[index].Name} ({_tilesets[index].ResRef})", index));

            TilesetOptions = tilesetOptions;
            CanCreateArea = _tilesets.Count > 0;
            FillTerrainOptions();
        }

        private void WatchAreas()
        {
            WatchOnClient(model => model.AreaPageIndex);
            WatchOnClient(model => model.LoadAtBoot);
            WatchOnClient(model => model.NewAreaName);
            WatchOnClient(model => model.NewAreaWidth);
            WatchOnClient(model => model.NewAreaHeight);
            WatchOnClient(model => model.SelectedTilesetValue);
            WatchOnClient(model => model.SelectedTerrainValue);
        }

        private void RepublishAreaInputs()
        {
            OnPropertyChanged(nameof(NewAreaName));
            OnPropertyChanged(nameof(NewAreaWidth));
            OnPropertyChanged(nameof(NewAreaHeight));
            OnPropertyChanged(nameof(TilesetOptions));
            OnPropertyChanged(nameof(SelectedTilesetValue));
            OnPropertyChanged(nameof(TerrainOptions));
            OnPropertyChanged(nameof(SelectedTerrainValue));
            OnPropertyChanged(nameof(AreaPageNumbers));
            OnPropertyChanged(nameof(AreaPageIndex));
            OnPropertyChanged(nameof(LoadAtBoot));
        }

        private void RefreshAreasTab()
        {
            LoadAreaList();
        }

        private void Quietly(Action action)
        {
            var wasLoading = _loading;
            _loading = true;
            try
            {
                action();
            }
            finally
            {
                _loading = wasLoading;
            }
        }

        // The terrain choices follow the chosen tileset; the first one is the default.
        private void FillTerrainOptions()
        {
            var options = new GuiBindingList<GuiComboEntry>();
            if (SelectedTilesetValue >= 0 && SelectedTilesetValue < _tilesets.Count)
            {
                var terrains = _tilesets[SelectedTilesetValue].Terrains;
                for (var index = 0; index < terrains.Count; index++)
                    options.Add(new GuiComboEntry(terrains[index], index));
            }

            TerrainOptions = options;
            SelectedTerrainValue = 0;
        }

        // Shows the chosen tileset's terrains as pictures, with the start terrain outlined.
        private void ShowTerrainPictures()
        {
            var tileset = SelectedTilesetValue >= 0 && SelectedTilesetValue < _tilesets.Count
                ? _tilesets[SelectedTilesetValue]
                : null;
            var count = TerrainCount;
            for (var cell = 0; cell < TerrainPictureCount; cell++)
            {
                var index = _terrainPictureStart + cell;
                var visible = tileset != null && index < count;
                var terrain = visible ? tileset.Terrains[index] : string.Empty;
                var image = visible ? GetTerrainImage(tileset, terrain) : string.Empty;
                SetCachedBind($"Terrain{cell}Visible", visible);
                SetCachedBind($"Terrain{cell}Label", terrain);
                SetCachedBind($"Terrain{cell}Image", image);
                SetCachedBind($"Terrain{cell}HasPicture", image.Length > 0);
                SetCachedBind($"Terrain{cell}Selected", visible && index == SelectedTerrainValue);
            }

            HasTerrainPages = count > TerrainPictureCount;
            CanPageTerrainsBack = AreaEditorPictureStrip.CanStep(_terrainPictureStart, -1, TerrainPictureCount, count);
            CanPageTerrainsForward = AreaEditorPictureStrip.CanStep(_terrainPictureStart, 1, TerrainPictureCount, count);
        }

        public Action OnClickTerrainPicture(int cell) => () =>
        {
            var index = _terrainPictureStart + cell;
            if (cell < 0 || cell >= TerrainPictureCount || index >= TerrainCount)
                return;

            SelectedTerrainValue = index;
        };

        /// <summary>Shows the terrain pictures before (-1) or after (1) the ones shown; the start terrain stays as chosen.</summary>
        public Action OnClickTerrainPage(int step) => () =>
        {
            _terrainPictureStart = AreaEditorPictureStrip.Step(_terrainPictureStart, step, TerrainPictureCount, TerrainCount);
            ShowTerrainPictures();
        };

        private static string GetTilesetName(string resref)
        {
            var tileset = AreaEditor.GetTileset(resref);
            return string.IsNullOrWhiteSpace(tileset?.Name) ? resref : tileset.Name;
        }

        private void LoadAreaList()
        {
            _areas = AreaEditor.GetSavedAreas()
                .OrderBy(area => area.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (_areas.All(area => area.Id != _selectedAreaId))
                _selectedAreaId = string.Empty;

            ShowAreaPage(true);
        }

        private void ShowAreaPage(bool followSelection = false)
        {
            var page = AreaPageIndex;
            if (followSelection)
            {
                var selectedIndex = _areas.FindIndex(area => area.Id == _selectedAreaId);
                if (selectedIndex >= 0)
                    page = selectedIndex / AreasPerPage;
            }

            var pagination = GuiPaginationState.Create(_areas.Count, AreasPerPage, page);
            Quietly(() =>
            {
                AreaPageNumbers = pagination.PageNumbers;
                AreaPageIndex = pagination.SelectedPageIndex;
            });

            _pageAreas.Clear();
            _pageAreas.AddRange(_areas.Skip(pagination.SelectedPageIndex * AreasPerPage).Take(AreasPerPage));

            var names = new GuiBindingList<string>();
            var sizes = new GuiBindingList<string>();
            var marks = new GuiBindingList<string>();
            var selections = new GuiBindingList<bool>();
            foreach (var area in _pageAreas)
            {
                names.Add(area.Name);
                sizes.Add($"{area.Width} x {area.Height}, {GetTilesetName(area.Tileset)}");
                marks.Add(AreaEditor.GetSessionById(area.Id) != null ? "Loaded" : string.Empty);
                selections.Add(area.Id == _selectedAreaId);
            }

            AreaNames = names;
            AreaSizes = sizes;
            AreaLoadedMarks = marks;
            AreaSelections = selections;
            UpdateAreaActions();
        }

        private AreaEditorSavedArea FindSelectedArea() => _areas.FirstOrDefault(area => area.Id == _selectedAreaId);

        private void UpdateAreaActions()
        {
            var area = FindSelectedArea();
            var loaded = area != null && AreaEditor.GetSessionById(area.Id) != null;

            HasAreaSelection = area != null;
            CanLoadArea = area != null && !loaded;
            IsAreaLoaded = loaded;
            CanOpenAreaMap = loaded || CurrentSession(Player) != null;
            Quietly(() => LoadAtBoot = area != null && area.LoadAtBoot);

            AreaDetail = area == null
                ? "Select an area to see its details."
                : $"Created by {area.CreatedByName}. Last saved by {area.LastSavedByName} on " +
                  $"{area.DateSaved.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC.";
        }

        public Action OnSelectArea() => () =>
        {
            var index = NuiGetEventArrayIndex();
            if (index < 0 || index >= _pageAreas.Count)
                return;

            _selectedAreaId = _pageAreas[index].Id;
            for (var row = 0; row < AreaSelections.Count; row++)
                AreaSelections[row] = row == index;

            UpdateAreaActions();
        };

        public Action OnClickPreviousAreaPage() => () =>
        {
            AreaPageIndex = Math.Max(0, AreaPageIndex - 1);
        };

        public Action OnClickNextAreaPage() => () =>
        {
            AreaPageIndex = Math.Min(AreaPageNumbers.Count - 1, AreaPageIndex + 1);
        };

        // Runs a service action on the selected area, then redraws the list and reports the outcome.
        private void RunAreaAction(Func<AreaEditorSavedArea, string> action, string successText)
        {
            var area = FindSelectedArea();
            if (area == null)
                return;

            var message = action(area);
            LoadAreaList();
            ShowStatus(message, successText);
        }

        public Action OnClickLoadArea() => () =>
            RunAreaAction(area => AreaEditor.Load(Player, area.Id, out _), "Loaded.");

        public Action OnClickEnterArea() => () =>
        {
            var area = FindSelectedArea();
            var session = area == null ? null : AreaEditor.GetSessionById(area.Id);
            if (session == null)
                return;

            ShowStatus(AreaEditor.Enter(Player, session), "Entering the area...");
        };

        public Action OnClickSaveArea() => () =>
        {
            var area = FindSelectedArea();
            var session = area == null ? null : AreaEditor.GetSessionById(area.Id);
            if (session == null)
                return;

            var message = AreaEditor.Save(Player, session);
            LoadAreaList();
            ShowStatus(message, "Saved.");
        };

        public Action OnClickUnloadArea() => () =>
        {
            var area = FindSelectedArea();
            var session = area == null ? null : AreaEditor.GetSessionById(area.Id);
            if (session == null)
                return;

            if (session.IsDirty)
            {
                ShowModal("Unsaved changes will be lost. Unload this area anyway?", UnloadSelectedArea);
                return;
            }

            UnloadSelectedArea();
        };

        private void UnloadSelectedArea()
        {
            var area = FindSelectedArea();
            var session = area == null ? null : AreaEditor.GetSessionById(area.Id);
            if (session == null)
                return;

            var message = AreaEditor.Unload(Player, session);
            LoadAreaList();
            RefreshSessionState(false);
            ShowLastingStatus(message, "Unloaded.");
        }

        public Action OnClickDeleteArea() => () =>
        {
            var area = FindSelectedArea();
            if (area == null)
                return;

            ShowModal($"Delete \"{area.Name}\"? This cannot be undone.", DeleteSelectedArea, null, "Delete", "Cancel");
        };

        private void DeleteSelectedArea()
        {
            var area = FindSelectedArea();
            if (area == null)
                return;

            var message = AreaEditor.Delete(Player, area.Id);
            _selectedAreaId = string.Empty;
            LoadAreaList();
            RefreshSessionState(false);
            ShowLastingStatus(message, "Deleted.");
        }

        public Action OnClickRenameArea() => () =>
        {
            var area = FindSelectedArea();
            if (area == null)
                return;

            ShowInputModal("New name for the area:", area.Name, RenameSelectedArea, null, "Rename");
        };

        private void RenameSelectedArea()
        {
            var name = CleanModalText();
            RunAreaAction(area => AreaEditor.Rename(Player, area.Id, name), "Renamed.");
        }

        public Action OnClickSaveCopy() => () =>
        {
            var area = FindSelectedArea();
            if (area == null || AreaEditor.GetSessionById(area.Id) == null)
                return;

            ShowInputModal("Name for the copy:", area.Name + " Copy", SaveSelectedCopy, null, "Save Copy");
        };

        private void SaveSelectedCopy()
        {
            var name = CleanModalText();
            var area = FindSelectedArea();
            var session = area == null ? null : AreaEditor.GetSessionById(area.Id);
            if (session == null)
                return;

            var message = AreaEditor.SaveCopy(Player, session, name);
            LoadAreaList();
            ShowStatus(message, "Saved a copy.");
        }

        public Action OnClickExportArea() => () =>
        {
            var area = FindSelectedArea();
            if (area == null)
                return;

            ShowInputModal("File name for the export (1-16 characters: a-z, 0-9 and _):",
                string.Empty, ExportSelectedArea, null, "Export");
        };

        private void ExportSelectedArea()
        {
            var resref = CleanModalText().ToLowerInvariant();
            if (!ExportNamePattern.IsMatch(resref))
            {
                ShowStatus("The file name must be 1-16 characters: a-z, 0-9 and _.");
                return;
            }

            var area = FindSelectedArea();
            if (area == null)
                return;

            var message = AreaEditor.Export(Player, area.Id, resref, out var folder);
            ShowStatus(message, $"Exported to {folder}.");
        }

        // The modal's text box is multi-line; keep one trimmed line.
        private string CleanModalText()
        {
            var text = ModalInputText ?? string.Empty;
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private void ApplyLoadAtBoot(bool loadAtBoot)
        {
            var area = FindSelectedArea();
            if (area == null)
                return;

            var message = AreaEditor.SetLoadAtBoot(Player, area.Id, loadAtBoot);
            if (!string.IsNullOrEmpty(message))
                _refusedInputs.Add(nameof(LoadAtBoot));
            LoadAreaList();
            ShowStatus(message, loadAtBoot ? "This area will load when the server starts." : "This area will no longer load at startup.");
        }

        // Opens the map of the chosen loaded area, and puts the tile tools on it, whether or not the DM
        // stands in it. With no loaded area chosen, the map is the one of the area the DM stands in.
        public Action OnClickAreaMap() => () =>
        {
            var area = FindSelectedArea();
            var session = (area == null ? null : AreaEditor.GetSessionById(area.Id)) ?? CurrentSession(Player);
            if (session == null)
                return;

            // The map closes on a second press, like a toggle, when it already shows this area.
            if (AreaEditor.GetBuildSession(Player) == session && Gui.IsWindowOpen(Player, GuiWindowType.DMAreaEditorMap))
            {
                DMPresence.CloseWindow(Player, GuiWindowType.DMAreaEditorMap);
                return;
            }

            var message = AreaEditor.OpenForBuilding(Player, session);
            if (string.IsNullOrEmpty(message))
                DMPresence.ShowWindow(Player, GuiWindowType.DMAreaEditorMap);

            ShowStatus(message);
        };

        public Action OnClickCreateArea() => () =>
        {
            var name = (NewAreaName ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                ShowStatus("Enter a name for the new area.");
                return;
            }

            if (SelectedTilesetValue < 0 || SelectedTilesetValue >= _tilesets.Count)
            {
                ShowStatus("Pick a tileset first.");
                return;
            }

            var tileset = _tilesets[SelectedTilesetValue];
            if (SelectedTerrainValue < 0 || SelectedTerrainValue >= tileset.Terrains.Count)
            {
                ShowStatus("Pick a start terrain first.");
                return;
            }

            if (!TryParseNumber(NewAreaWidth, AreaEditorLimits.MinDimension, AreaEditorLimits.MaxDimension, out var width) ||
                !TryParseNumber(NewAreaHeight, AreaEditorLimits.MinDimension, AreaEditorLimits.MaxDimension, out var height))
            {
                ShowStatus($"Width and height must be numbers from {AreaEditorLimits.MinDimension} to {AreaEditorLimits.MaxDimension}.");
                return;
            }

            var message = AreaEditor.Create(Player, name, tileset.ResRef, width, height,
                tileset.Terrains[SelectedTerrainValue], out var session);
            if (!string.IsNullOrEmpty(message) || session == null)
            {
                ShowStatus(string.IsNullOrEmpty(message) ? "The area could not be created." : message);
                return;
            }

            _selectedAreaId = session.Id;
            LoadAreaList();
            ShowStatus("Created. Use the Enter button to go there.");
        };

        private static bool TryParseNumber(string text, int min, int max, out int value)
        {
            return int.TryParse((text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) &&
                   value >= min && value <= max;
        }
    }
}
