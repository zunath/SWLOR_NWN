using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class DMToolsViewModel: GuiViewModelBase<DMToolsViewModel, GuiPayloadBase>
    {
        private const int PlaceablesPerPage = 20;
        private const int MaxLayoutsPerArea = 30;
        private const int MaxSpawnAttemptsPerEntry = 200;
        private const int LayoutLoadCooldownSeconds = 5;
        private const string NextAreaLayoutLoadTimestampVariable = "DMTOOLS_NEXT_AREA_LAYOUT_LOAD_TS";
        private const int LayoutSaveLockTimeoutSeconds = 10;
        private const string AreaLayoutSaveLockTimestampVariable = "DMTOOLS_AREA_LAYOUT_SAVE_LOCK_TS";
        private const string EditingDungeonMasterIdVariable = "DMTOOLS_EDITING_DM_ID";
        private const string EditingDungeonMasterNameVariable = "DMTOOLS_EDITING_DM_NAME";
        private const string EditingLastTouchTimestampVariable = "DMTOOLS_EDITING_LAST_TS";
        private const int EditingClaimStaleSeconds = 120;
        private bool _skipPaginationSearch;
        private int SelectedPlaceableIndex { get; set; }
        private readonly List<uint> _allPlaceables = new();
        private readonly List<string> _allPlaceableDisplayNames = new();
        private readonly List<uint> _placeables = new();
        private readonly List<string> _placeableDisplayNames = new();
        private readonly List<string> _layoutIds = new();
        private int _selectedLayoutIndex;
        private uint _highlightedPlaceable;

        public string Instructions
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiColor InstructionColor
        {
            get => Get<GuiColor>();
            set => Set(value);
        }

        public GuiBindingList<string> PlaceableNames
        {
            get => Get<GuiBindingList<string>>();
            set => Set(value);
        }

        public GuiBindingList<bool> PlaceableToggles
        {
            get => Get<GuiBindingList<bool>>();
            set => Set(value);
        }

        public GuiBindingList<GuiComboEntry> PageNumbers
        {
            get => Get<GuiBindingList<GuiComboEntry>>();
            set => Set(value);
        }

        public int SelectedPageIndex
        {
            get => Get<int>();
            set
            {
                Set(value);

                if (!_skipPaginationSearch)
                    Search();
            }
        }

        public string SearchText
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsPlaceableSelected
        {
            get => Get<bool>();
            set => Set(value);
        }

        public string LayoutName
        {
            get => Get<string>();
            set => Set(value);
        }

        public bool IsLayoutSelected
        {
            get => Get<bool>();
            set => Set(value);
        }

        public GuiBindingList<string> LayoutNames
        {
            get => Get<GuiBindingList<string>>();
            set => Set(value);
        }

        public GuiBindingList<bool> LayoutToggles
        {
            get => Get<GuiBindingList<bool>>();
            set => Set(value);
        }

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            _skipPaginationSearch = true;
            Instructions = string.Empty;
            InstructionColor = GuiColor.Green;
            _highlightedPlaceable = OBJECT_INVALID;
            SelectedPlaceableIndex = -1;
            SelectedPageIndex = 0;
            IsPlaceableSelected = false;
            SearchText = string.Empty;
            LayoutName = string.Empty;
            IsLayoutSelected = false;
            PlaceableNames = new GuiBindingList<string>();
            PlaceableToggles = new GuiBindingList<bool>();
            PageNumbers = new GuiBindingList<GuiComboEntry>();
            LayoutNames = new GuiBindingList<string>();
            LayoutToggles = new GuiBindingList<bool>();

            RebuildPlaceables();
            Search();
            LoadLayouts();

            WatchOnClient(model => model.SelectedPageIndex);
            WatchOnClient(model => model.SearchText);
            WatchOnClient(model => model.LayoutName);
            _skipPaginationSearch = false;
        }

        private string GetAreaResref()
        {
            return GetResRef(GetArea(Player));
        }

        private void LoadLayouts()
        {
            var query = new DBQuery<DMAreaPlaceableLayout>()
                .AddFieldSearch(nameof(DMAreaPlaceableLayout.AreaResref), GetAreaResref(), false)
                .OrderBy(nameof(DMAreaPlaceableLayout.Name));
            var layouts = DB.Search(query);

            var layoutNames = new GuiBindingList<string>();
            var layoutToggles = new GuiBindingList<bool>();
            _layoutIds.Clear();
            _selectedLayoutIndex = -1;
            IsLayoutSelected = false;

            foreach (var layout in layouts)
            {
                _layoutIds.Add(layout.Id);
                layoutNames.Add(layout.Name);
                layoutToggles.Add(false);
            }

            LayoutNames = layoutNames;
            LayoutToggles = layoutToggles;
        }

        private void UpdatePagination(int totalRecordCount)
        {
            _skipPaginationSearch = true;
            var pagination = GuiPaginationState.Create(
                totalRecordCount,
                PlaceablesPerPage,
                SelectedPageIndex);
            PageNumbers = pagination.PageNumbers;
            SelectedPageIndex = pagination.SelectedPageIndex;

            _skipPaginationSearch = false;
        }

        private void RebuildPlaceables()
        {
            _allPlaceables.Clear();
            _allPlaceableDisplayNames.Clear();

            var area = GetArea(Player);
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                if (GetObjectType(obj) != ObjectType.Placeable)
                    continue;

                if (GetLocalInt(obj, "DM_SPAWNED_PLACEABLE") != 1)
                    continue;

                var objectName = GetName(obj);
                if (string.IsNullOrWhiteSpace(objectName))
                    objectName = GetResRef(obj);

                _allPlaceables.Add(obj);
                _allPlaceableDisplayNames.Add($"{objectName} [{GetTag(obj)}]");
            }
        }

        private void Search()
        {
            var placeableNames = new GuiBindingList<string>();
            var placeableToggles = new GuiBindingList<bool>();

            ClearHighlight();
            _placeables.Clear();
            _placeableDisplayNames.Clear();
            SelectedPlaceableIndex = -1;
            IsPlaceableSelected = false;

            var filteredIndexes = Enumerable.Range(0, _allPlaceables.Count);
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                var searchUpper = GetStringUpperCase(SearchText);
                filteredIndexes = filteredIndexes.Where(x =>
                    GetStringUpperCase(_allPlaceableDisplayNames[x]).Contains(searchUpper));
            }

            var indexList = filteredIndexes.ToList();
            UpdatePagination(indexList.Count);
            var pageOffset = SelectedPageIndex * PlaceablesPerPage;
            var pageIndexes = indexList.Skip(pageOffset).Take(PlaceablesPerPage);

            foreach (var index in pageIndexes)
            {
                _placeables.Add(_allPlaceables[index]);
                _placeableDisplayNames.Add(_allPlaceableDisplayNames[index]);
                placeableNames.Add(_allPlaceableDisplayNames[index]);
                placeableToggles.Add(false);
            }

            PlaceableNames = placeableNames;
            PlaceableToggles = placeableToggles;

            if (_allPlaceables.Count <= 0)
            {
                Instructions = "No DM-spawned placeables found in this area.";
                InstructionColor = GuiColor.Red;
            }
            else if (_placeables.Count <= 0)
            {
                Instructions = "No placeables match your search.";
                InstructionColor = GuiColor.Red;
            }
            else
            {
                Instructions = "Select a placeable to begin editing.";
                InstructionColor = GuiColor.Green;
            }
        }

        private void ClearHighlight()
        {
            if (!GetIsObjectValid(_highlightedPlaceable))
                return;

            ReleaseEditingClaimIfOwned(_highlightedPlaceable);
            PlayerPlugin.ApplyLoopingVisualEffectToObject(Player, _highlightedPlaceable, VisualEffect.None);
            _highlightedPlaceable = OBJECT_INVALID;
        }

        private (uint dm, string dmId, string dmName) GetActiveDungeonMaster()
        {
            var dm = Player;
            if (GetIsDMPossessed(dm))
            {
                var master = GetMaster(dm);
                if (GetIsObjectValid(master))
                    dm = master;
            }

            return (dm, GetObjectUUID(dm), GetName(dm));
        }

        private static int NowUnix()
        {
            return (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        private bool IsEditingClaimStale(uint placeable)
        {
            var lastTouch = GetLocalInt(placeable, EditingLastTouchTimestampVariable);
            return lastTouch > 0 && NowUnix() - lastTouch > EditingClaimStaleSeconds;
        }

        private void TouchClaim(uint placeable, string dmId, string dmName)
        {
            SetLocalString(placeable, EditingDungeonMasterIdVariable, dmId);
            SetLocalString(placeable, EditingDungeonMasterNameVariable, dmName);
            SetLocalInt(placeable, EditingLastTouchTimestampVariable, NowUnix());
        }

        private void ReleaseEditingClaimIfOwned(uint placeable)
        {
            if (!GetIsObjectValid(placeable))
                return;

            var (_, dmId, _) = GetActiveDungeonMaster();
            var currentId = GetLocalString(placeable, EditingDungeonMasterIdVariable);
            if (currentId != dmId)
                return;

            DeleteLocalString(placeable, EditingDungeonMasterIdVariable);
            DeleteLocalString(placeable, EditingDungeonMasterNameVariable);
            DeleteLocalInt(placeable, EditingLastTouchTimestampVariable);
        }

        private bool TryClaimPlaceable(uint placeable, out string ownerName)
        {
            ownerName = string.Empty;

            var (_, dmId, dmName) = GetActiveDungeonMaster();
            var currentId = GetLocalString(placeable, EditingDungeonMasterIdVariable);
            if (string.IsNullOrWhiteSpace(currentId) || currentId == dmId || IsEditingClaimStale(placeable))
            {
                TouchClaim(placeable, dmId, dmName);
                return true;
            }

            ownerName = GetLocalString(placeable, EditingDungeonMasterNameVariable);
            return false;
        }

        // The instruction line is short, so the whole refusal also goes to the DM's message log.
        private void RefuseAreaEdit(string areaError)
        {
            Instructions = areaError;
            InstructionColor = GuiColor.Red;
            DMPresence.SendMessage(Player, areaError);
        }

        private bool EnsureEditingOwnership(uint placeable)
        {
            // A custom area takes one editor at a time, whichever tool they use.
            var areaError = AreaEditor.CheckObjectEdit(Player, GetArea(placeable));
            if (!string.IsNullOrEmpty(areaError))
            {
                RefuseAreaEdit(areaError);
                return false;
            }

            var (_, dmId, dmName) = GetActiveDungeonMaster();
            var currentId = GetLocalString(placeable, EditingDungeonMasterIdVariable);
            if (currentId == dmId || IsEditingClaimStale(placeable))
            {
                TouchClaim(placeable, dmId, dmName);
                return true;
            }

            var ownerName = GetLocalString(placeable, EditingDungeonMasterNameVariable);
            if (string.IsNullOrWhiteSpace(ownerName))
                ownerName = "another DM";

            Instructions = $"That placeable is currently being edited by {ownerName}.";
            InstructionColor = GuiColor.Red;
            return false;
        }

        private void ApplyHighlight(uint placeable)
        {
            ClearHighlight();
            PlayerPlugin.ApplyLoopingVisualEffectToObject(Player, placeable, VisualEffect.Vfx_Dur_Aura_Green);
            _highlightedPlaceable = placeable;
        }

        private uint GetSelectedPlaceable()
        {
            if (SelectedPlaceableIndex < 0 || SelectedPlaceableIndex >= _placeables.Count)
                return OBJECT_INVALID;

            var placeable = _placeables[SelectedPlaceableIndex];
            if (!GetIsObjectValid(placeable))
            {
                Instructions = "Selected placeable no longer exists (possibly removed by another DM). List refreshed.";
                InstructionColor = GuiColor.Red;
                ClearHighlight();
                RebuildPlaceables();
                Search();
                return OBJECT_INVALID;
            }

            return placeable;
        }

        public Action OnCloseWindow() => () =>
        {
            ClearHighlight();
        };

        public Action OnOpenBattleGrid() => () =>
        {
            DMPresence.ToggleWindow(Player, GuiWindowType.DMBattleGrid);
        };

        public Action OnOpenAreaEditor() => () =>
        {
            DMPresence.ToggleWindow(Player, GuiWindowType.DMAreaEditor);
        };

        public Action OnRefreshPlaceables() => () =>
        {
            RebuildPlaceables();
            Search();
        };

        public Action OnPreviousPage() => () =>
        {
            _skipPaginationSearch = true;
            var newPage = SelectedPageIndex - 1;
            if (newPage < 0)
                newPage = 0;

            SelectedPageIndex = newPage;
            Search();
            _skipPaginationSearch = false;
        };

        public Action OnNextPage() => () =>
        {
            _skipPaginationSearch = true;
            var newPage = SelectedPageIndex + 1;
            if (newPage > PageNumbers.Count - 1)
                newPage = PageNumbers.Count - 1;

            SelectedPageIndex = newPage;
            Search();
            _skipPaginationSearch = false;
        };

        public Action OnSelectPlaceable() => () =>
        {
            var previousIndex = SelectedPlaceableIndex;
            if (previousIndex > -1 && previousIndex < _placeables.Count)
                ReleaseEditingClaimIfOwned(_placeables[previousIndex]);

            if (SelectedPlaceableIndex > -1 && SelectedPlaceableIndex < PlaceableToggles.Count)
                PlaceableToggles[SelectedPlaceableIndex] = false;

            SelectedPlaceableIndex = NuiGetEventArrayIndex();
            if (SelectedPlaceableIndex < 0 || SelectedPlaceableIndex >= PlaceableToggles.Count)
                return;

            PlaceableToggles[SelectedPlaceableIndex] = true;
            IsPlaceableSelected = true;
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
            {
                IsPlaceableSelected = false;
                return;
            }

            if (!TryClaimPlaceable(placeable, out var ownerName))
            {
                PlaceableToggles[SelectedPlaceableIndex] = false;
                SelectedPlaceableIndex = -1;
                IsPlaceableSelected = false;
                Instructions = $"That placeable is currently being edited by {ownerName}.";
                InstructionColor = GuiColor.Red;
                ClearHighlight();
                return;
            }

            ApplyHighlight(placeable);
            Instructions = $"Editing: {_placeableDisplayNames[SelectedPlaceableIndex]}";
            InstructionColor = GuiColor.Green;
        };

        public Action OnSearch() => () =>
        {
            SelectedPageIndex = 0;
            Search();
        };

        public Action OnClearSearch() => () =>
        {
            SearchText = string.Empty;
            SelectedPageIndex = 0;
            Search();
        };

        public Action OnSelectLayout() => () =>
        {
            if (_selectedLayoutIndex > -1 && _selectedLayoutIndex < LayoutToggles.Count)
                LayoutToggles[_selectedLayoutIndex] = false;

            _selectedLayoutIndex = NuiGetEventArrayIndex();
            if (_selectedLayoutIndex < 0 || _selectedLayoutIndex >= LayoutToggles.Count)
                return;

            LayoutToggles[_selectedLayoutIndex] = true;
            IsLayoutSelected = true;
            LayoutName = LayoutNames[_selectedLayoutIndex];
        };

        private List<DMAreaPlaceableLayoutEntry> BuildCurrentLayoutEntries()
        {
            RebuildPlaceables();
            var entries = new List<DMAreaPlaceableLayoutEntry>();
            var groupedCounts = new Dictionary<string, int>();

            foreach (var placeable in _allPlaceables)
            {
                var tag = GetTag(placeable);
                var resref = GetResRef(placeable);
                var key = $"{tag}|{resref}";
                if (!groupedCounts.ContainsKey(key))
                    groupedCounts[key] = 0;

                var position = GetPosition(placeable);
                var facing = GetFacing(placeable);
                entries.Add(new DMAreaPlaceableLayoutEntry
                {
                    Tag = tag,
                    Resref = resref,
                    MatchIndex = groupedCounts[key],
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    Facing = facing
                });
                groupedCounts[key]++;
            }

            return entries;
        }

        public Action OnSaveLayout() => () =>
        {
            var layoutName = (LayoutName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(layoutName))
            {
                Instructions = "Enter a layout name before saving.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var entries = BuildCurrentLayoutEntries();
            if (entries.Count <= 0)
            {
                Instructions = "No DM-spawned placeables available to save.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var area = GetArea(Player);
            if (!GetIsObjectValid(area))
            {
                Instructions = "Area is invalid.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var lockUntil = GetLocalInt(area, AreaLayoutSaveLockTimestampVariable);
            if (lockUntil > now)
            {
                Instructions = "Another DM is currently saving layouts in this area. Please try again in a moment.";
                InstructionColor = GuiColor.Red;
                return;
            }

            SetLocalInt(area, AreaLayoutSaveLockTimestampVariable, (int)now + LayoutSaveLockTimeoutSeconds);
            try
            {
                var areaResref = GetResRef(area);
                var areaQuery = new DBQuery<DMAreaPlaceableLayout>()
                    .AddFieldSearch(nameof(DMAreaPlaceableLayout.AreaResref), areaResref, false);
                var areaLayouts = DB.Search(areaQuery).ToList();
                var existing = areaLayouts
                    .FirstOrDefault(x => string.Equals(x.Name, layoutName, StringComparison.OrdinalIgnoreCase));

                if (existing == null && areaLayouts.Count >= MaxLayoutsPerArea)
                {
                    Instructions = $"This area already has {MaxLayoutsPerArea} layouts. Delete one before saving a new layout.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                if (existing == null)
                {
                    existing = new DMAreaPlaceableLayout
                    {
                        AreaResref = areaResref,
                        Name = layoutName
                    };
                }

                LayoutName = layoutName;
                existing.Entries = entries;
                DB.Set(existing);
                LoadLayouts();
                Instructions = $"Layout '{layoutName}' saved ({entries.Count} placeables).";
                InstructionColor = GuiColor.Green;
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Failed to save DM placeable layout '{layoutName}' in area '{GetResRef(area)}'. {ex}");
                Instructions = "Unable to save layout right now. Please try again.";
                InstructionColor = GuiColor.Red;
            }
            finally
            {
                SetLocalInt(area, AreaLayoutSaveLockTimestampVariable, 0);
            }
        };

        public Action OnLoadLayout() => () =>
        {
            if (!IsLayoutSelected || _selectedLayoutIndex < 0 || _selectedLayoutIndex >= _layoutIds.Count)
            {
                Instructions = "Select a layout to load.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var area = GetArea(Player);
            if (!GetIsObjectValid(area))
            {
                Instructions = "Area is invalid.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var nextAllowedLoad = GetLocalInt(area, NextAreaLayoutLoadTimestampVariable);
            if (nextAllowedLoad > now)
            {
                var secondsRemaining = nextAllowedLoad - now;
                Instructions = $"Please wait {secondsRemaining}s before loading another layout.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var areaError = AreaEditor.CheckObjectEdit(Player, area);
            if (!string.IsNullOrEmpty(areaError))
            {
                RefuseAreaEdit(areaError);
                return;
            }

            SetLocalInt(area, NextAreaLayoutLoadTimestampVariable, (int)now + LayoutLoadCooldownSeconds);

            var layout = DB.Get<DMAreaPlaceableLayout>(_layoutIds[_selectedLayoutIndex]);
            if (layout?.Entries == null || layout.Entries.Count <= 0)
            {
                Instructions = "Selected layout is empty or missing.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var groupedPlaceables = new Dictionary<string, List<uint>>();
            var dungeonMaster = Player;
            if (GetIsDMPossessed(dungeonMaster))
            {
                var master = GetMaster(dungeonMaster);
                if (GetIsObjectValid(master))
                    dungeonMaster = master;
            }

            var dmId = GetObjectUUID(dungeonMaster);
            var dmName = GetName(dungeonMaster);
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                if (GetObjectType(obj) != ObjectType.Placeable)
                    continue;
                if (GetLocalInt(obj, "DM_SPAWNED_PLACEABLE") != 1)
                    continue;

                var key = $"{GetTag(obj)}|{GetResRef(obj)}";
                if (!groupedPlaceables.ContainsKey(key))
                    groupedPlaceables[key] = new List<uint>();

                groupedPlaceables[key].Add(obj);
            }

            var movedCount = 0;
            var spawnedCount = 0;
            var skippedCount = 0;
            // What the layout changed in the area, one line per placeable for the DM log.
            var changes = new List<string>();
            var spawned = new HashSet<uint>();
            foreach (var entry in layout.Entries)
            {
                if (entry == null || entry.MatchIndex < 0 || string.IsNullOrWhiteSpace(entry.Resref))
                {
                    skippedCount++;
                    continue;
                }

                var key = $"{entry.Tag}|{entry.Resref}";
                if (!groupedPlaceables.TryGetValue(key, out var keyedPlaceables))
                {
                    keyedPlaceables = new List<uint>();
                    groupedPlaceables[key] = keyedPlaceables;
                }

                // If this keyed position doesn't exist yet, spawn a new placeable for it.
                var spawnAttempts = 0;
                while (entry.MatchIndex >= keyedPlaceables.Count && spawnAttempts < MaxSpawnAttemptsPerEntry)
                {
                    var location = Location(area, new Vector3(entry.X, entry.Y, entry.Z), entry.Facing);
                    var spawn = CreateObject(ObjectType.Placeable, entry.Resref, location);
                    if (!GetIsObjectValid(spawn))
                    {
                        skippedCount++;
                        break;
                    }

                    if (!string.IsNullOrWhiteSpace(entry.Tag))
                        SetTag(spawn, entry.Tag);

                    SetLocalInt(spawn, "DM_SPAWNED_PLACEABLE", 1);
                    SetLocalString(spawn, "DM_SPAWNED_BY", dmId);
                    SetLocalString(spawn, "DM_SPAWNED_BY_NAME", dmName);

                    keyedPlaceables.Add(spawn);
                    spawned.Add(spawn);
                    changes.Add($"spawned placeable '{GetName(spawn)}' from layout '{layout.Name}'");
                    spawnedCount++;
                    spawnAttempts++;
                }

                if (entry.MatchIndex >= keyedPlaceables.Count)
                {
                    skippedCount++;
                    continue;
                }

                var placeable = keyedPlaceables[entry.MatchIndex];
                if (!GetIsObjectValid(placeable))
                {
                    skippedCount++;
                    continue;
                }

                var target = new Vector3(entry.X, entry.Y, entry.Z);
                // A placeable the layout just spawned already stands where the layout puts it.
                if (!spawned.Contains(placeable))
                {
                    var moved = IsMoved(GetPosition(placeable), target);
                    var turned = IsTurned(GetFacing(placeable), entry.Facing);
                    if (moved || turned)
                        changes.Add($"{(moved ? "moved" : "turned")} placeable '{GetName(placeable)}' with layout '{layout.Name}'");
                }

                ObjectPlugin.SetPosition(placeable, target);
                AssignCommand(placeable, () => SetFacing(entry.Facing));
                movedCount++;
            }

            // A layout that puts everything where it already is changes nothing in the area,
            // and a placeable it leaves as it was gets no line.
            if (changes.Count > 0)
                AreaEditor.NoteObjectEdits(Player, area, changes);

            RebuildPlaceables();
            Search();
            Instructions = $"Loaded '{layout.Name}': moved {movedCount}, spawned {spawnedCount}, skipped {skippedCount}.";
            InstructionColor = movedCount + spawnedCount > 0 ? GuiColor.Green : GuiColor.Red;
        };

        public Action OnDeleteLayout() => () =>
        {
            if (!IsLayoutSelected || _selectedLayoutIndex < 0 || _selectedLayoutIndex >= _layoutIds.Count)
            {
                Instructions = "Select a layout to delete.";
                InstructionColor = GuiColor.Red;
                return;
            }

            var layoutId = _layoutIds[_selectedLayoutIndex];
            var selectedLayoutName = LayoutNames[_selectedLayoutIndex];

            ShowModal($"Delete layout '{selectedLayoutName}' for this area?", () =>
            {
                if (!DB.Exists<DMAreaPlaceableLayout>(layoutId))
                {
                    LayoutName = string.Empty;
                    LoadLayouts();
                    Instructions = "Layout was already deleted.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                try
                {
                    DB.Delete<DMAreaPlaceableLayout>(layoutId);
                }
                catch
                {
                    LayoutName = string.Empty;
                    LoadLayouts();
                    Instructions = "Unable to delete layout. It may have already been removed.";
                    InstructionColor = GuiColor.Red;
                    return;
                }

                LayoutName = string.Empty;
                LoadLayouts();
                Instructions = "Layout deleted.";
                InstructionColor = GuiColor.Green;
            });
        };

        private void AdjustPosition(float x, float y, float z)
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;
            if (!EnsureEditingOwnership(placeable))
                return;

            var position = GetPosition(placeable);
            position.X += x;
            position.Y += y;
            position.Z += z;

            ObjectPlugin.SetPosition(placeable, position);
            AreaEditor.NoteObjectEdit(Player, GetArea(placeable), $"moved placeable '{GetName(placeable)}'");
        }

        public Action OnYAxisUp() => () =>
        {
            AdjustPosition(0f, 0.1f, 0f);
        };

        public Action OnYAxisDown() => () =>
        {
            AdjustPosition(0f, -0.1f, 0f);
        };

        public Action OnXAxisUp() => () =>
        {
            AdjustPosition(0.1f, 0f, 0f);
        };

        public Action OnXAxisDown() => () =>
        {
            AdjustPosition(-0.1f, 0f, 0f);
        };

        public Action OnZAxisUp() => () =>
        {
            AdjustPosition(0f, 0f, 0.1f);
        };

        public Action OnZAxisDown() => () =>
        {
            AdjustPosition(0f, 0f, -0.1f);
        };

        public Action OnZAxisReset() => () =>
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;
            if (!EnsureEditingOwnership(placeable))
                return;

            var location = GetLocation(placeable);
            var position = GetPosition(placeable);
            var z = GetGroundHeight(location);

            if (z == -6f)
                return;

            var grounded = position;
            grounded.Z = z;
            ObjectPlugin.SetPosition(placeable, grounded);
            if (IsMoved(position, grounded))
                AreaEditor.NoteObjectEdit(Player, GetArea(placeable), $"moved placeable '{GetName(placeable)}' to the ground");
        };

        private static float NormalizeFacing(float facing)
        {
            return GameMath.NormalizeDegrees(facing);
        }

        // Whether a placeable ends up somewhere else, or facing another way: only then is it an edit.
        private static bool IsMoved(Vector3 from, Vector3 to)
        {
            return System.Numerics.Vector3.Distance(from, to) > 0.001f;
        }

        private static bool IsTurned(float from, float to)
        {
            var difference = Math.Abs(NormalizeFacing(from) - NormalizeFacing(to));
            return Math.Min(difference, 360f - difference) > 0.01f;
        }

        private void AdjustFacing(float facing)
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;
            if (!EnsureEditingOwnership(placeable))
                return;

            facing = NormalizeFacing(facing);
            var turned = IsTurned(GetFacing(placeable), facing);
            AssignCommand(placeable, () => SetFacing(facing));
            if (turned)
                AreaEditor.NoteObjectEdit(Player, GetArea(placeable), $"turned placeable '{GetName(placeable)}' to {facing:0} degrees");
        }

        public Action OnRotateClockwise() => () =>
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;

            var facing = GetFacing(placeable) + 20f;
            AdjustFacing(facing);
        };

        public Action OnRotateCounterClockwise() => () =>
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;

            var facing = GetFacing(placeable) - 20f;
            AdjustFacing(facing);
        };

        public Action OnSetFacingNorth() => () =>
        {
            AdjustFacing(90f);
        };

        public Action OnSetFacingSouth() => () =>
        {
            AdjustFacing(270f);
        };

        public Action OnSetFacingEast() => () =>
        {
            AdjustFacing(0f);
        };

        public Action OnSetFacingWest() => () =>
        {
            AdjustFacing(180f);
        };

        public Action OnSaveChanges() => () =>
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;

            var position = GetPosition(placeable);
            var facing = GetFacing(placeable);
            var targetName = _placeableDisplayNames[SelectedPlaceableIndex];
            Instructions = $"Changes are live for {targetName} ({position.X:0.00}, {position.Y:0.00}, {position.Z:0.00}, {facing:0.0}). Use Save Layout to persist.";
            InstructionColor = GuiColor.Green;
        };

        public Action OnDeletePlaceable() => () =>
        {
            var placeable = GetSelectedPlaceable();
            if (!GetIsObjectValid(placeable))
                return;
            if (!EnsureEditingOwnership(placeable))
                return;

            var selectedPlaceableName = _placeableDisplayNames[SelectedPlaceableIndex];
            ShowModal($"Delete placeable '{selectedPlaceableName}'?", () =>
            {
                // Another DM may have started editing the area while the question was open.
                var area = GetArea(placeable);
                var areaError = AreaEditor.CheckObjectEdit(Player, area);
                if (!string.IsNullOrEmpty(areaError))
                {
                    RefuseAreaEdit(areaError);
                    return;
                }

                ClearHighlight();
                var placeableName = GetName(placeable);
                DestroyObject(placeable);
                AreaEditor.NoteObjectEdit(Player, area, $"deleted placeable '{placeableName}'");
                RebuildPlaceables();
                Search();
                Instructions = $"Deleted: {selectedPlaceableName}";
                InstructionColor = GuiColor.Green;
            });
        };
    }
}
