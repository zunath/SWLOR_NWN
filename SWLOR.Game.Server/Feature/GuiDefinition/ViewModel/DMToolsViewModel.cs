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
using SWLOR.Game.Server.Service.SpaceService;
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

        private const int PlaceablesTabId = 0;
        private const int SpaceTabId = 1;
        public const string TabContentElement = "dmtools_tab_content";
        public const string PlaceablesTabPartial = "DMTOOLS_TAB_PLACEABLES";
        public const string SpaceTabPartial = "DMTOOLS_TAB_SPACE";

        private static readonly GuiTabGroup<DMToolsViewModel, GuiPayloadBase> Tabs =
            new GuiTabGroup<DMToolsViewModel, GuiPayloadBase>()
                .AddTab(PlaceablesTabId, PlaceablesTabPartial)
                .AddTab(SpaceTabId, SpaceTabPartial);

        private static readonly GuiToggleGroupSync TabToggles = new(PlaceablesTabId, SpaceTabId);

        public int SelectedTabId { get => Get<int>(); set => Set(value); }

        public int TabToggleValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                TabToggles.HandleClientChange(value, SelectTab);
            }
        }

        public GuiBindingList<GuiComboEntry> SpaceFactionOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SpaceFactionIndex { get => Get<int>(); set => Set(value); }

        public GuiBindingList<GuiComboEntry> SpaceRoleOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SpaceRoleIndex { get => Get<int>(); set => Set(value); }

        public GuiBindingList<GuiComboEntry> SpaceCountOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SpaceCountIndex { get => Get<int>(); set => Set(value); }

        public GuiBindingList<GuiComboEntry> SpaceSignatureOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SpaceSignatureIndex { get => Get<int>(); set => Set(value); }

        public GuiBindingList<GuiComboEntry> SpacePocketOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SpacePocketIndex { get => Get<int>(); set => Set(value); }

        public GuiBindingList<GuiComboEntry> SpaceBattleOptions { get => Get<GuiBindingList<GuiComboEntry>>(); set => Set(value); }

        public int SpaceBattleIndex { get => Get<int>(); set => Set(value); }

        public string SpaceStatus { get => Get<string>(); set => Set(value); }

        public GuiColor SpaceStatusColor { get => Get<GuiColor>(); set => Set(value); }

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
            if (DMPresence.IsControlledByDM(Player))
                Geometry = DMToolbarViewModel.PlaceBelowToolbar(Player, Geometry);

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
            TabToggleValue = PlaceablesTabId;
            SelectedTabId = PlaceablesTabId;
            SpaceFactionOptions = ComboOptions(SpaceSquadCatalog.Factions);
            SpaceRoleOptions = ComboOptions(SpaceSquadCatalog.Roles.Select(x => x.Label).ToList());
            SpaceCountOptions = ComboOptions(Enumerable.Range(1, SpaceSquadCatalog.MaxSquadSize).Select(x => x.ToString()).ToList());
            SpaceFactionIndex = 0;
            SpaceRoleIndex = 0;
            SpaceCountIndex = 2;
            SpaceSignatureOptions = ComboOptions(DmSpaceToolRules.SignatureChoices.Select(x => x.Label).ToList());
            SpaceSignatureIndex = 0;
            SpacePocketOptions = ComboOptions(DmSpaceToolRules.RiftTierLabels);
            SpacePocketIndex = 0;
            SpaceBattleOptions = ComboOptions(DmSpaceToolRules.CapitalBattleLabels);
            SpaceBattleIndex = 0;
            SpaceStatus = string.Empty;
            SpaceStatusColor = GuiColor.Green;

            RebuildPlaceables();
            Search();
            LoadLayouts();

            WatchOnClient(model => model.SelectedPageIndex);
            WatchOnClient(model => model.SearchText);
            WatchOnClient(model => model.LayoutName);
            WatchOnClient(model => model.TabToggleValue);
            WatchOnClient(model => model.SpaceFactionIndex);
            WatchOnClient(model => model.SpaceRoleIndex);
            WatchOnClient(model => model.SpaceCountIndex);
            WatchOnClient(model => model.SpaceSignatureIndex);
            WatchOnClient(model => model.SpacePocketIndex);
            WatchOnClient(model => model.SpaceBattleIndex);
            _skipPaginationSearch = false;

            SelectTab(PlaceablesTabId);
        }

        private static GuiBindingList<GuiComboEntry> ComboOptions(IReadOnlyList<string> labels)
        {
            var options = new GuiBindingList<GuiComboEntry>();
            for (var index = 0; index < labels.Count; index++)
                options.Add(new GuiComboEntry(labels[index], index));

            return options;
        }

        private void SelectTab(int tabId)
        {
            SelectedTabId = tabId;
            TabToggles.SyncTo(tabId, value => TabToggleValue = value);
            Tabs.Select(this, TabContentElement, tabId, RestoreTabPicks);
        }

        protected override void OnModalClosedRestore() => Tabs.Select(this, TabContentElement, SelectedTabId, RestoreTabPicks);

        /// <summary>
        /// Pushes the Space combos' picks again once their layout exists. A pick pushed while another tab is shown is
        /// dropped, so the Ships combo showed 1 while a squad of 3 spawned.
        /// </summary>
        private void RestoreTabPicks()
        {
            if (SelectedTabId != SpaceTabId)
                return;

            SpaceFactionIndex = SpaceFactionIndex;
            SpaceRoleIndex = SpaceRoleIndex;
            SpaceCountIndex = SpaceCountIndex;
            SpaceSignatureIndex = SpaceSignatureIndex;
            SpacePocketIndex = SpacePocketIndex;
            SpaceBattleIndex = SpaceBattleIndex;
        }

        /// <summary>
        /// Spawns the picked squad on a ring around the DM. Space ships only work in space areas, so the DM must be
        /// in one.
        /// </summary>
        public Action OnSpawnSpaceSquad() => () =>
        {
            var area = GetArea(Player);
            if (!Space.IsSpaceArea(area))
            {
                SpaceStatus = "You must be in a space area.";
                SpaceStatusColor = GuiColor.Red;
                return;
            }

            var tag = SpaceSquadCatalog.CreatureTag(SpaceFactionIndex, SpaceRoleIndex);
            if (string.IsNullOrEmpty(tag))
            {
                SpaceStatus = "That faction has no ship in that role.";
                SpaceStatusColor = GuiColor.Red;
                return;
            }

            var count = SpaceSquadCatalog.SquadSize(SpaceCountIndex);
            var center = GetPosition(Player);
            var spawned = 0;
            for (var index = 0; index < count; index++)
            {
                var (x, y) = SpaceSquadCatalog.Offset(index, count);
                var location = Location(area, new Vector3(center.X + x, center.Y + y, center.Z), GetFacing(Player));
                var ship = CreateObject(ObjectType.Creature, tag, location);
                if (GetIsObjectValid(ship))
                    spawned++;
            }

            SpaceStatus = $"Spawned {spawned} {SpaceSquadCatalog.Factions[SpaceFactionIndex]} {SpaceSquadCatalog.Roles[SpaceRoleIndex].Label} ship(s).";
            SpaceStatusColor = spawned == count ? GuiColor.Green : GuiColor.Red;
            Log.Write(LogGroup.DM, $"{GetName(Player)} spawned {spawned} x {tag} in {GetName(area)}.");
        };

        /// <summary>
        /// Starts a trade convoy (plan section 13) of the picked faction's tier at the DM: a hauler and its escorts on
        /// the Neutral faction, flying to one of the area's starlanes.
        /// </summary>
        public Action OnStartConvoy() => () =>
        {
            var area = GetArea(Player);
            if (!Space.IsSpaceArea(area))
            {
                SpaceStatus = "You must be in a space area.";
                SpaceStatusColor = GuiColor.Red;
                return;
            }

            var tier = SpaceSquadCatalog.ConvoyTier(SpaceFactionIndex);
            if (tier <= 0)
            {
                SpaceStatus = "The Rift Raiders run no convoys. Pick a faction tier.";
                SpaceStatusColor = GuiColor.Red;
                return;
            }

            var started = Trade.StartConvoy(GetLocation(Player), tier);
            SpaceStatus = started ? $"Started a tier {tier} trade convoy." : "The convoy could not be created.";
            SpaceStatusColor = started ? GuiColor.Green : GuiColor.Red;
            Log.Write(LogGroup.DM, $"{GetName(Player)} started a tier {tier} trade convoy in {GetName(area)}.");
        };

        /// <summary>
        /// Starts an incursion (plan section 30) centred on the DM's orbit, by a random armada, when none is running.
        /// </summary>
        public Action OnStartIncursion() => () =>
        {
            var (started, message) = Space.StartIncursionAt(Player);
            SpaceStatus = message;
            SpaceStatusColor = started ? GuiColor.Green : GuiColor.Red;
            Log.Write(LogGroup.DM, $"{GetName(Player)} start incursion in {GetName(GetArea(Player))}: {message}");
        };

        /// <summary>
        /// Starts a capital battle (plan section 11) in the picked orbit, or a random tier 5-6 orbit, when no battle or
        /// incursion runs. Its ships drop their loot, and destroying the whole group pays its contributors.
        /// </summary>
        public Action OnStartCapitalBattle() => () =>
        {
            var (started, message) = Space.StartCapitalBattleAt(DmSpaceToolRules.GetCapitalBattleArea(SpaceBattleIndex));
            ReportSpace(started, message);
            Log.Write(LogGroup.DM, $"{GetName(Player)} start capital battle: {message}");
        };

        /// <summary>Shows a Space tab result: green when it worked, red when it did not.</summary>
        private void ReportSpace(bool succeeded, string message)
        {
            SpaceStatus = message;
            SpaceStatusColor = succeeded ? GuiColor.Green : GuiColor.Red;
        }

        /// <summary>
        /// Asks the DM to click the ground or an object in their area, then runs <paramref name="place"/> with that
        /// point. A ground click arrives as the area object; a clicked object stands for its own position.
        /// </summary>
        private void PickSpacePoint(string prompt, Func<uint, uint, Vector3, (bool Succeeded, string Message)> place)
        {
            var dm = DMPresence.GetDM(Player);
            var controlled = DMPresence.GetControlledCreature(Player);
            var area = GetArea(controlled);
            var refusal = DmSpaceToolRules.GetPlaceRefusal(Space.IsSpaceArea(area), GetResRef(area));
            if (!string.IsNullOrEmpty(refusal))
            {
                ReportSpace(false, refusal);
                return;
            }

            Targeting.EnterTargetingMode(controlled, ObjectType.All, prompt, target =>
            {
                Vector3 position;
                if (target == area)
                    position = GetTargetingModeSelectedPosition();
                else if (GetIsObjectValid(target) && GetArea(target) == area)
                    position = GetPosition(target);
                else
                {
                    ReportSpace(false, "Pick the ground or an object in this area.");
                    return;
                }

                var (succeeded, message) = place(dm, controlled, position);
                ReportSpace(succeeded, message);
            }, false);
        }

        /// <summary>Places a boardable derelict where the DM clicks and opens its site (plan section 28).</summary>
        public Action OnPlaceDerelict() => () =>
            PickSpacePoint("Click where to place the derelict.", (dm, controlled, position) =>
                Space.DmPlaceSignature(dm, controlled, SignatureType.Derelict, position, true));

        /// <summary>Places a hidden signature of the picked kind where the DM clicks, for a Probe Launcher to find (plan section 24).</summary>
        public Action OnPlaceSignature() => () =>
        {
            var type = DmSpaceToolRules.GetSignatureChoice(SpaceSignatureIndex).Type;
            PickSpacePoint("Click where to place the signature.", (dm, controlled, position) =>
                Space.DmPlaceSignature(dm, controlled, type, position, false));
        };

        /// <summary>Opens a Rift Pocket of the picked tier for the player ship the DM clicks, without spending a key (plan section 31).</summary>
        public Action OnOpenRiftPocket() => () =>
        {
            var dm = DMPresence.GetDM(Player);
            var key = DmSpaceToolRules.GetRiftKey(SpacePocketIndex);
            Targeting.EnterTargetingMode(DMPresence.GetControlledCreature(Player), ObjectType.Creature,
                "Click the player's ship to open a Rift Pocket for.", target =>
                {
                    var (opened, message) = Space.DmOpenRiftPocket(dm, target, key);
                    ReportSpace(opened, message);
                });
        };

        /// <summary>Closes the Rift Pocket the DM is standing in: its ships go back where they opened it.</summary>
        public Action OnCloseRiftPocket() => () =>
        {
            var (closed, message) = Space.DmCloseRiftPocket(DMPresence.GetDM(Player), DMPresence.GetControlledCreature(Player));
            ReportSpace(closed, message);
        };

        /// <summary>Lists the open Rift Pockets in the DM's chat.</summary>
        public Action OnListRiftPockets() => () =>
        {
            ReportSpace(true, Space.DmDescribeRiftPockets());
            foreach (var line in Space.DmListRiftPockets())
                DMPresence.SendMessage(Player, line);
        };

        /// <summary>Breaks the cloak of the ship the DM clicks.</summary>
        public Action OnUncloakShip() => () =>
        {
            var dm = DMPresence.GetDM(Player);
            Targeting.EnterTargetingMode(DMPresence.GetControlledCreature(Player), ObjectType.Creature,
                "Click the cloaked ship.", target =>
                {
                    var (decloaked, message) = Space.DmDecloakShip(dm, target);
                    ReportSpace(decloaked, message);
                });
        };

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
