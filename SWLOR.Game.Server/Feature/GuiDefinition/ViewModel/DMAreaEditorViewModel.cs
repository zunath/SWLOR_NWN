using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    /// <summary>
    /// The Area Editor: saved areas, tile tools, area settings and doors, sounds and links.
    /// Each tab lives in its own partial file; this file holds the tab switching, the status line and refreshes.
    /// </summary>
    public partial class DMAreaEditorViewModel : GuiViewModelBase<DMAreaEditorViewModel, GuiPayloadBase>,
        IGuiRefreshable<AreaEditorRefreshEvent>
    {
        private const int AreasTabId = 0;
        private const int TilesTabId = 1;
        private const int SettingsTabId = 2;
        private const int ObjectsTabId = 3;

        public const string TabContentElement = "dmareaeditor_tab_content";
        public const string AreasPartial = "DMAREAEDITOR_TAB_AREAS";
        public const string TilesPartial = "DMAREAEDITOR_TAB_TILES";
        public const string SettingsPartial = "DMAREAEDITOR_TAB_SETTINGS";
        public const string ObjectsPartial = "DMAREAEDITOR_TAB_OBJECTS";

        private const string NoAreaText = "You are not in a custom area.";

        // About how many characters of a message fit in the status line at the window's starting width.

        private const int StatusLineCharacters = 64;

        // Rule R4: tab registration and toggle sync are static and shared.
        private static readonly GuiTabGroup<DMAreaEditorViewModel, GuiPayloadBase> Tabs =
            new GuiTabGroup<DMAreaEditorViewModel, GuiPayloadBase>()
                .AddTab(AreasTabId, AreasPartial, m => m.RefreshAreasTab())
                .AddTab(TilesTabId, TilesPartial, m => m.RefreshTilesTab())
                .AddTab(SettingsTabId, SettingsPartial, m => m.RefreshSettingsTab())
                .AddTab(ObjectsTabId, ObjectsPartial, m => m.RefreshObjectsTab());

        private static readonly GuiToggleGroupSync TabToggles = new(AreasTabId, TilesTabId, SettingsTabId, ObjectsTabId);

        // True while this view model assigns bound properties itself, so their setters do not react.
        private bool _loading;

        // Inputs whose change from the client was refused. A value the client has just sent is never sent back
        // during that update, so these are sent again once it ends, or the control keeps showing the refused value.
        private readonly HashSet<string> _refusedInputs = new();

        public int SelectedTabId { get => Get<int>(); set => Set(value); }

        // Rule R4: this widget-bound property only forwards genuine user clicks.
        public int TabToggleValue
        {
            get => Get<int>();
            set
            {
                Set(value);
                TabToggles.HandleClientChange(value, SelectTab);
            }
        }

        public string StatusText { get => Get<string>(); set => Set(value); }

        // True while the DM stands in a custom area. Every settings and object control needs it, and so
        // does painting on the ground.
        public bool HasSession { get => Get<bool>(); set => Set(value); }

        // True while the tile tools have an area to work on: a loaded one opened with the Areas tab's
        // Map button, or else the one the DM stands in.
        public bool CanBuild { get => Get<bool>(); set => Set(value); }

        // True while the tile tools are on the area the DM stands in, so a click on the ground can use them.
        public bool CanPaintGround { get => Get<bool>(); set => Set(value); }

        // The area the tile tools were last shown for, so a change of it is noticed.
        private string _buildAreaId = string.Empty;

        private static AreaEditorSession CurrentSession(uint player) => AreaEditor.GetCurrentSession(player);

        private static AreaEditorSession BuildSession(uint player) => AreaEditor.GetBuildSession(player);

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            _loading = true;
            _sentBinds.Clear();

            // Rule R3: assign every bound property before any WatchOnClient call.
            SelectedTabId = AreasTabId;
            TabToggles.SyncTo(AreasTabId, value => TabToggleValue = value);
            StatusText = NoAreaText;
            HasSession = false;
            CanBuild = false;
            CanPaintGround = false;
            _buildAreaId = string.Empty;

            InitializeAreas();
            InitializeTiles();
            InitializeSettings();
            InitializeObjects();

            WatchOnClient(model => model.TabToggleValue);
            WatchAreas();
            WatchTiles();
            WatchSettings();
            WatchObjects();

            _loading = false;

            LoadAreaList();
            RefreshSessionState(true);
            SelectTab(AreasTabId);
        }

        public override Action OnWindowClosed() => () => { };

        protected override void OnClientPropertyUpdated(string propertyName)
        {
            if (_refusedInputs.Count == 0) return;

            var names = _refusedInputs.ToList();
            _refusedInputs.Clear();
            foreach (var name in names)
                OnPropertyChanged(name);
        }

        private void SelectTab(int tabId)
        {
            SelectedTabId = tabId;
            TabToggles.SyncTo(tabId, value => TabToggleValue = value);
            Tabs.Select(this, TabContentElement, tabId, RepublishInputs);
        }

        // Rule R6: re-select the tab after a modal closes so its refresh action reruns.
        // The refresh resets the status line, so what the answer to the prompt reported is put back.
        protected override void OnModalClosedRestore()
        {
            var status = StatusText;
            Tabs.Select(this, TabContentElement, SelectedTabId, RepublishInputs);
            StatusText = status;
        }

        // Rule R7: a partial swap does not send input values again, so send them without running their setters.
        private void RepublishInputs()
        {
            OnPropertyChanged(nameof(TabToggleValue));
            switch (SelectedTabId)
            {
                case AreasTabId:
                    RepublishAreaInputs();
                    break;
                case TilesTabId:
                    RepublishTileInputs();
                    break;
                case SettingsTabId:
                    RepublishSettingsInputs();
                    break;
                case ObjectsTabId:
                    RepublishObjectInputs();
                    break;
            }
        }

        public void Refresh(AreaEditorRefreshEvent payload)
        {
            if (payload.CurrentAreaChanged)
            {
                LoadAreaList();
                RefreshSessionState(true);
                return;
            }

            var session = CurrentSession(Player);
            var build = BuildSession(Player);

            // Any DM's save, rename, delete or link reaches every open window. It must not throw away
            // settings this DM has typed but not applied, nor, when it is about another area, the
            // result of this DM's last action.
            if (payload.AreaListChanged)
            {
                LoadAreaList();
                if (HasSession != (session != null) || _buildAreaId != (build?.Id ?? string.Empty) ||
                    (build != null && payload.AreaId == build.Id))
                    RefreshSessionState(false);
                return;
            }

            if (payload.ToolChanged)
            {
                SyncToolState();
                RefreshLinkState();
                return;
            }

            if (payload.SettingsChanged)
            {
                if (session != null && payload.AreaId == session.Id)
                {
                    _settingsLoadedFor = string.Empty;
                    if (SelectedTabId == SettingsTabId)
                        LoadSettings(session);
                }

                return;
            }

            // What is left is about one area's contents, and only windows showing that area follow it.
            if (payload.ObjectsChanged)
            {
                if (session != null && payload.AreaId == session.Id)
                    RefreshCounts(session);
                return;
            }

            // Tile changes: only the undo and redo state and the unsaved marker move.
            if (build != null && payload.AreaId == build.Id)
                UpdateEditState(build);
        }

        // Re-reads everything that depends on the area the DM stands in or builds in from outside. The
        // settings are read again when asked, or when the DM now stands in another area than the one
        // they were read for.
        private void RefreshSessionState(bool reloadSettings)
        {
            var session = CurrentSession(Player);
            var build = BuildSession(Player);
            HasSession = session != null;
            CanBuild = build != null;
            CanPaintGround = session != null && build == session;
            _buildAreaId = build?.Id ?? string.Empty;
            UpdateAreaActions();

            SettingsNotice = session == null ? "Enter a custom area to edit its settings." : string.Empty;
            RefreshTileSession(build);
            RefreshObjectSession(session);

            if (reloadSettings || _settingsLoadedFor != (session?.Id ?? string.Empty))
            {
                _settingsLoadedFor = string.Empty;
                if (SelectedTabId == SettingsTabId)
                    LoadSettings(session);
            }

            ShowStatus(string.Empty);
        }

        private void UpdateEditState(AreaEditorSession session)
        {
            CanUndo = session != null && session.History.CanUndo;
            CanRedo = session != null && session.History.CanRedo;
            ShowStatus(string.Empty);
        }

        // Shows a message from the service, or the current area when there is nothing to report.
        private void ShowStatus(string message)
        {
            StatusText = string.IsNullOrEmpty(message) ? DescribeContext() : message;
            SendWhenCutOff(message);
        }

        private void ShowStatus(string message, string successText)
        {
            StatusText = string.IsNullOrEmpty(message) ? successText : message;
            SendWhenCutOff(StatusText);
        }

        // For actions that can move the DM out of the area: arriving elsewhere redraws the status
        // line, so the outcome also goes to the DM's message log whatever its length.
        private void ShowLastingStatus(string message, string successText)
        {
            StatusText = string.IsNullOrEmpty(message) ? successText : message;
            DMPresence.SendMessage(Player, StatusText);
        }

        // The status line is a single line, so a message it would cut off also goes to the DM's
        // message log, where it shows in full.
        private void SendWhenCutOff(string message)
        {
            if (!string.IsNullOrEmpty(message) && message.Length > StatusLineCharacters)
                DMPresence.SendMessage(Player, message);
        }

        private string DescribeContext()
        {
            var session = BuildSession(Player);
            if (session == null)
                return NoAreaText;

            // From outside the tileset is left out, so the longer start still fits the line.
            var unsaved = session.IsDirty ? " - unsaved changes" : string.Empty;
            return CurrentSession(Player) != session
                ? $"Editing from outside: {session.Name} ({session.Grid.Width} x {session.Grid.Height}){unsaved}"
                : $"Editing: {session.Name} ({session.Grid.Width} x {session.Grid.Height}, {session.Tileset.Name}){unsaved}";
        }

        private static string ToHex(int color) => (color & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

        // Combo entries for a 2DA-backed list, with a stand-in entry when the area uses a row the list lacks.
        private static GuiBindingList<GuiComboEntry> BuildOptions(IReadOnlyList<AreaEditorOption> options, int current)
        {
            var result = new GuiBindingList<GuiComboEntry>();
            var found = false;
            foreach (var option in options)
            {
                result.Add(new GuiComboEntry(string.IsNullOrWhiteSpace(option.Name) ? $"Option {option.Id}" : option.Name, option.Id));
                if (option.Id == current) found = true;
            }

            if (!found)
                result.Add(new GuiComboEntry($"Unknown ({current})", current));

            return result;
        }
    }
}
