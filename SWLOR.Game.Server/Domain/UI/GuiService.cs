using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.UI.Component;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.UI
{
    /// <summary>
    /// The NUI window registry and the per-player window state: the logic and state that used to be static in
    /// <c>Service.Gui</c>, moved here unchanged. The facade still carries the event handlers and forwards every call to
    /// the container's instance.
    /// </summary>
    public class GuiService : IGuiService
    {
        // An element bound to an event without an id of its own gets a random GUID as the windows build, so the templates and the
        // event table differ on every load; windows open across a reload are closed and reopen from the new templates.
        [ReloadState(ReloadStateKind.Rerolled)]
        private readonly Dictionary<GuiWindowType, GuiConstructedWindow> _windowTemplates = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<string, Dictionary<GuiWindowType, GuiPlayerWindow>> _playerWindows = new();
        [ReloadState(ReloadStateKind.Rerolled)]
        private readonly Dictionary<string, Dictionary<string, GuiMethodDetail>> _elementEvents = new();
        private readonly Dictionary<string, GuiWindowType> _windowTypesByKey = new();
        private readonly Dictionary<Type, List<GuiWindowType>> _windowTypesByRefreshEvent = new();

        private readonly IDBService _db;
        private readonly IDMWindowPresence _dmPresence;
        private readonly IContentFactory _content;
        private readonly IExamineItemWindowOpener _examineOpener;

        public GuiService(IDBService db, IDMWindowPresence dmPresence, IContentFactory content, IExamineItemWindowOpener examineOpener)
        {
            _db = db;
            _dmPresence = dmPresence;
            _content = content;
            _examineOpener = examineOpener;
        }

        /// <summary>
        /// When the module loads, cache all of the GUI windows for later retrieval.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheAfter)]
        public void CacheData()
        {
            LoadWindowTemplates();
            LoadRefreshableViewModels();
        }

        /// <summary>
        /// Loads all of the window definitions, constructs them, and caches the data into memory.
        /// </summary>
        private void LoadWindowTemplates()
        {
            foreach (var type in GetWindowDefinitionTypes())
            {
                var instance = (IGuiWindowDefinition)Activator.CreateInstance(type);
                var constructedWindow = instance.BuildWindow();
                var viewModelType = constructedWindow.ViewModelType;
                if (viewModelType != null)
                    constructedWindow.CreatePlayerWindowAction = () => new GuiPlayerWindow(_content.Create<IGuiViewModel>(viewModelType));

                // Safety check to ensure we don't try to build the same type of window more than once.
                if (_windowTemplates.ContainsKey(constructedWindow.Type))
                {
                    throw new Exception($"GUI Window type '{constructedWindow.Type}' has been defined more than once.");
                }

                // Register the window template into the cache.
                _windowTemplates[constructedWindow.Type] = constructedWindow;
                _windowTypesByKey[BuildWindowId(constructedWindow.Type)] = constructedWindow.Type;
            }

            Console.WriteLine($"Loaded {_windowTemplates.Count} GUI window templates.");
        }

        /// <summary>
        /// Every concrete window definition of the loaded assemblies. The original reflection search; a test subclass
        /// answers it with its own definitions.
        /// </summary>
        protected virtual IEnumerable<Type> GetWindowDefinitionTypes()
        {
            return GameAssemblies.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IGuiWindowDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);
        }

        /// <summary>
        /// After the window definitions have been cached, we need to associate refresh events to each window type.
        /// This will let us individually refresh specific player view models when needed by external events.
        /// </summary>
        private void LoadRefreshableViewModels()
        {
            foreach (var (windowType, window) in _windowTemplates)
            {
                var tempWindow = window.CreatePlayerWindowAction();
                var vm = tempWindow.ViewModel;
                var vmType = vm.GetType();

                var refreshables = vmType
                    .GetInterfaces()
                    .Where(x => x.IsGenericType &&
                                x.GetGenericTypeDefinition() == typeof(IGuiRefreshable<>));

                foreach (var refreshable in refreshables)
                {
                    var eventType = refreshable.GenericTypeArguments[0];

                    if (!_windowTypesByRefreshEvent.ContainsKey(eventType))
                        _windowTypesByRefreshEvent[eventType] = new List<GuiWindowType>();

                    _windowTypesByRefreshEvent[eventType].Add(windowType);
                }
            }
        }

        /// <summary>
        /// When a player enters the server, create instances of every window if they have not already been created this session.
        /// </summary>
        [PlayerSession(PlayerReload.Restore,
            "Creates the player's window view models (memory only) with their saved geometry; every window needs them.",
            Step = nameof(CreatePlayerWindowsFor))]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void CreatePlayerWindows()
        {
            CreatePlayerWindowsFor(GetEnteringObject());
        }

        /// <summary>
        /// Creates <paramref name="player"/>'s window view models, with the geometry saved in Redis, unless they exist: the login's
        /// handler, and a hot reload's restore step for a player who stays online.
        /// </summary>
        public void CreatePlayerWindowsFor(uint player)
        {
            var playerId = GetObjectUUID(player);

            if (_playerWindows.ContainsKey(playerId))
                return;

            var dbPlayer = _db.Get<Player>(playerId) ?? new Player(playerId);
            _playerWindows[playerId] = new Dictionary<GuiWindowType, GuiPlayerWindow>();

            foreach (var (type, window) in _windowTemplates)
            {
                var defaultGeometry = window.InitialGeometry;
                var playerGeometry = dbPlayer.WindowGeometries.ContainsKey(type)
                    ? dbPlayer.WindowGeometries[type]
                    : defaultGeometry;
                var resizable = JsonObjectGet(window.Window, "resizable");

                // If the window cannot be resized and there isn't a bind on it,
                // the default width and height are used.
                var forceResize = JsonGetInt(resizable) != 1 &&
                                  string.IsNullOrWhiteSpace(JsonGetString(JsonObjectGet(resizable, "bind")));
                if (forceResize)
                {
                    playerGeometry.Width = defaultGeometry.Width;
                    playerGeometry.Height = defaultGeometry.Height;
                }

                // A window that failed a client-side layout solve can report a degenerate
                // size, which then persists on close and poisons every future open of that
                // window at the broken size. Discard implausibly small saved sizes.
                // Some intentional HUD windows are as small as 72x52, so only
                // reject the non-positive geometry produced by a failed solve.
                // A broad pixel threshold would erase valid saved positions for
                // PlayerStatusPortrait and the other compact status windows.
                const float MinimumSaneDimension = 1f;
                if (playerGeometry.Width < MinimumSaneDimension ||
                    playerGeometry.Height < MinimumSaneDimension)
                {
                    playerGeometry.Width = defaultGeometry.Width;
                    playerGeometry.Height = defaultGeometry.Height;
                    playerGeometry.X = defaultGeometry.X;
                    playerGeometry.Y = defaultGeometry.Y;
                }

                // Add the window
                var playerWindow = window.CreatePlayerWindowAction();
                playerWindow.ViewModel.Geometry = playerGeometry;
                _playerWindows[playerId][type] = playerWindow;
            }
        }

        /// <summary>
        /// When a player exits the server, save the geometry positions of any open windows.
        /// </summary>
        [PlayerSession(PlayerReload.Quiesce,
            "Saves the geometry of the open windows, which only the old build's view models hold, so the reopened windows keep their place.",
            Step = nameof(SavePlayerWindowGeometryFor))]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public void SavePlayerWindowGeometry()
        {
            SavePlayerWindowGeometryFor(GetExitingObject());
        }

        /// <summary>
        /// Saves the geometry of <paramref name="player"/>'s open windows to Redis: the logout's handler, and a hot reload's
        /// quiescence step for a player who stays online.
        /// </summary>
        public void SavePlayerWindowGeometryFor(uint player)
        {
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);

            foreach (var (type, _) in _windowTemplates)
            {
                if (IsWindowOpen(player, type))
                {
                    var window = GetPlayerWindow(player, type);
                    dbPlayer.WindowGeometries[type] = window.ViewModel.Geometry;
                }
            }

            _db.Set(dbPlayer);
        }

        /// <summary>
        /// Registers an element's event information.
        /// </summary>
        /// <param name="elementId">The Id of the element to register.</param>
        /// <param name="eventName">The name of the event.</param>
        /// <param name="eventAction">The action to run when the event is raised.</param>
        public void RegisterElementEvent(string elementId, string eventName, GuiMethodDetail eventAction)
        {
            if (!_elementEvents.ContainsKey(elementId))
                _elementEvents[elementId] = new Dictionary<string, GuiMethodDetail>();

            _elementEvents[elementId][eventName] = eventAction;
        }

        private void SaveWindowGeometry(string playerId, GuiWindowType windowType, GuiRectangle geometry)
        {
            var dbPlayer = _db.Get<Player>(playerId);
            if (dbPlayer == null)
                return;

            dbPlayer.WindowGeometries[windowType] = geometry;

            _db.Set(dbPlayer);
        }

        private const float GeometrySaveDebounceSeconds = 2f;
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly HashSet<string> _pendingGeometrySaves = new();

        /// <summary>
        /// Persists window geometry shortly after the client reports a move/resize.
        /// Dragging fires a stream of watch events and each save is a full player
        /// document write, so writes are coalesced to at most one per window per
        /// debounce interval. The delayed save reads the view model's geometry at
        /// fire time, so it always persists the latest reported rect.
        /// </summary>
        private void QueueWindowGeometrySave(string playerId, GuiWindowType windowType, GuiPlayerWindow playerWindow)
        {
            var key = $"{playerId}:{windowType}";
            if (!_pendingGeometrySaves.Add(key))
                return;

            DelayCommand(GeometrySaveDebounceSeconds, () =>
            {
                _pendingGeometrySaves.Remove(key);
                SaveWindowGeometry(playerId, windowType, playerWindow.ViewModel.Geometry);
            });
        }

        /// <summary>
        /// When a NUI event is fired, look for an associated event on the specified element
        /// and execute the cached action.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleNuiEvent)]
        public void HandleNuiEvents()
        {
            var player = NuiGetEventPlayer();
            var uiTarget = player;

            if (GetIsDMPossessed(player))
                player = GetMaster(player);

            var playerId = GetObjectUUID(player);
            var windowToken = NuiGetEventWindow();
            var windowId = NuiGetWindowId(uiTarget, windowToken);
            var eventType = NuiGetEventType();
            var elementId = NuiGetEventElement();
            var eventKey = BuildEventKey(windowId, elementId);
            if (string.IsNullOrWhiteSpace(windowId))
                return;

            var windowType = _windowTypesByKey[windowId];
            var playerWindow = _playerWindows[playerId][windowType];
            var viewModel = playerWindow.ViewModel;
            viewModel.FollowClientIfTargetDestroyed(uiTarget);

            // NUI fires "click" on the press, so a click handler that changes the layout would replace the
            // pressed control before the release and lock the window. Track the press for every element,
            // not only the ones with handlers, so the layout waits for the release.
            if (eventType == "click" || eventType == "mousedown")
                viewModel.OnPointerPressed();
            else if (eventType == "mouseup")
                viewModel.OnPointerReleased();

            if (!_elementEvents.ContainsKey(eventKey))
            {
                if (eventType == "close")
                {
                    SaveWindowGeometry(playerId, windowType, viewModel.Geometry);
                }
                return;
            }

            var eventGroup = _elementEvents[eventKey];

            if (!eventGroup.ContainsKey(eventType))
                return;

            // Player moved more than 5 meters away from the tether.
            // Automatically close the window.
            if (GetIsObjectValid(viewModel.TetherObject))
            {
                if (GetDistanceBetween(uiTarget, viewModel.TetherObject) > 5f)
                {
                    TogglePlayerWindow(uiTarget, windowType);
                    SendMessageToPC(uiTarget, ColorToken.Red($"You have moved too far away from the {GetName(viewModel.TetherObject)}."));
                    return;
                }
            }

            // Note: This section has the possibility of being slow.
            // If it is, look into building the methods and caching them at the time of window creation.
            var methodInfo = eventGroup[eventType];
            var method = viewModel.GetType().GetMethod(methodInfo.Method.Name);
            var args = methodInfo.Arguments.Select(s => s.Value);
            var action = method?.Invoke(playerWindow.ViewModel, args.ToArray());
            ((Action)action)?.Invoke();

            // If the window was closed, save its geometry
            if (eventType == "close")
            {
                SaveWindowGeometry(playerId, windowType, viewModel.Geometry);
            }
        }

        /// <summary>
        /// When a NUI event is fired, if it was a watch event, update the associated player's view model.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleNuiEvent)]
        public void HandleNuiWatchEvent()
        {
            var player = NuiGetEventPlayer();
            var uiTarget = player;

            if (GetIsDMPossessed(player))
                player = GetMaster(player);

            var playerId = GetObjectUUID(player);
            var windowToken = NuiGetEventWindow();
            var windowId = NuiGetWindowId(uiTarget, windowToken);
            var eventType = NuiGetEventType();
            var propertyName = NuiGetEventElement();

            if (eventType != "watch")
                return;

            if (string.IsNullOrWhiteSpace(windowId))
                return;

            if (!_playerWindows.ContainsKey(playerId))
                return;

            var playerWindows = _playerWindows[playerId];
            var windowType = _windowTypesByKey[windowId];
            var playerWindow = playerWindows[windowType];

            playerWindow.ViewModel.FollowClientIfTargetDestroyed(uiTarget);
            playerWindow.ViewModel.UpdatePropertyFromClient(propertyName);

            // Geometry changes are persisted as they happen (debounced) so window
            // positions survive crashes and close paths that skip the close-time save.
            if (propertyName == nameof(IGuiViewModel.Geometry))
                QueueWindowGeometrySave(playerId, windowType, playerWindow);
        }

        /// <summary>
        /// Builds a window Id based on the type of window provided.
        /// </summary>
        /// <param name="windowType">The type of window.</param>
        /// <returns>A key using the window type.</returns>
        public string BuildWindowId(GuiWindowType windowType)
        {
            return GuiWindowKey.BuildWindowId(windowType);
        }

        /// <summary>
        /// Builds a key based on the window Id and element Id.
        /// This is used for event mapping.
        /// </summary>
        /// <param name="windowId">The Id of the Window</param>
        /// <param name="elementId">The Id of the Element</param>
        /// <returns>A key using the window Id and element Id.</returns>
        public string BuildEventKey(string windowId, string elementId)
        {
            return GuiWindowKey.BuildEventKey(windowId, elementId);
        }

        /// <summary>
        /// Determines whether a player currently has a window of the specified type open on screen.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="type">The type of window to look for</param>
        /// <returns>true if the window is open, false otherwise</returns>
        public bool IsWindowOpen(uint player, GuiWindowType type)
        {
            var windowId = BuildWindowId(type);
            return NuiFindWindow(player, windowId) != 0;
        }

        /// <summary>Checks cached window tethers before querying the physical UI target.</summary>
        public bool HasOpenWindowTetheredTo(uint uiTarget, uint tetherObject)
        {
            if (!GetIsObjectValid(uiTarget) || !GetIsObjectValid(tetherObject))
                return false;

            var controller = GetIsDMPossessed(uiTarget) ? GetMaster(uiTarget) : uiTarget;
            if (!GetIsObjectValid(controller) || (!GetIsPC(controller) && !GetIsDM(controller)))
                return false;

            var playerId = GetObjectUUID(controller);
            if (string.IsNullOrWhiteSpace(playerId) ||
                !_playerWindows.TryGetValue(playerId, out var windows) || windows == null)
                return false;

            return GuiTether.HasOpenTetheredWindow(windows.Select(window =>
                    (window.Key, window.Value?.ViewModel?.TetherObject ?? OBJECT_INVALID)),
                tetherObject, type => IsWindowOpen(uiTarget, type));
        }

        /// <summary>
        /// Shows or hides a specific window for a given player.
        /// </summary>
        /// <param name="player">The player to toggle the window for.</param>
        /// <param name="type">The type of window to toggle.</param>
        /// <param name="payload">An optional payload to pass to the view model.</param>
        /// <param name="tetherObject">The object the window is tethered to. If specified, the window will automatically close if the player moves more than 5 meters away from it.</param>
        /// <param name="uiTarget">Useful for DM possessions. Can override the target of the UI to target the proper NPC a DM has possessed.</param>
        public void TogglePlayerWindow(
            uint player,
            GuiWindowType type,
            GuiPayloadBase payload = null,
            uint tetherObject = OBJECT_INVALID,
            uint uiTarget = OBJECT_INVALID)
        {
            if (!GetIsPC(player) && uiTarget == OBJECT_INVALID)
                return;

            if (uiTarget == OBJECT_INVALID)
                uiTarget = player;

            // A creature a DM possesses, or one destroyed while a window stayed open on it, has no windows of its own.
            var owner = GetWindowOwner(player);
            var playerId = GetObjectUUID(owner);
            if (!_playerWindows.TryGetValue(playerId, out var windows) ||
                !windows.TryGetValue(type, out var playerWindow))
                return;

            var template = _windowTemplates[type];
            var windowId = BuildWindowId(type);

            // If the window is closed, open it.
            if (NuiFindWindow(uiTarget, windowId) == 0)
            {
                //Console.WriteLine(JsonDump(template.Window));

                playerWindow.WindowToken = NuiCreate(uiTarget, template.Window, template.WindowId);
                playerWindow.ViewModel.Bind(uiTarget, playerWindow.WindowToken, template.InitialGeometry, type, payload, tetherObject);
            }
            // Otherwise the window must already be open. Close it.
            else
            {
                ClosePlayerWindow(owner, type, uiTarget);
            }
        }

        /// <summary>
        /// Returns the object whose window instances serve a player: the DM's avatar for a creature the DM possesses,
        /// otherwise the player. Windows are created for each player's own character when they enter the server.
        /// </summary>
        /// <param name="player">A player, a DM avatar, or a creature a DM possesses.</param>
        private static uint GetWindowOwner(uint player)
        {
            return GetIsDMPossessed(player) ? GetMaster(player) : player;
        }

        /// <summary>
        /// Closes an open window and runs its cleanup without ever opening a closed window.
        /// The client window is destroyed before callbacks or persistence can fail.
        /// </summary>
        public void ClosePlayerWindow(uint player, GuiWindowType type, uint uiTarget = OBJECT_INVALID)
        {
            if (uiTarget == OBJECT_INVALID)
                uiTarget = player;

            var windowToken = NuiFindWindow(uiTarget, BuildWindowId(type));
            if (windowToken == 0)
                return;

            NuiDestroy(uiTarget, windowToken);

            var playerId = GetObjectUUID(GetWindowOwner(player));
            if (!_playerWindows.TryGetValue(playerId, out var windows) ||
                !windows.TryGetValue(type, out var playerWindow))
                return;

            var geometry = playerWindow.ViewModel.Geometry;
            playerWindow.WindowToken = 0;
            try
            {
                playerWindow.ViewModel.OnWindowClosed()?.Invoke();
            }
            finally
            {
                SaveWindowGeometry(playerId, type, geometry);
            }
        }

        /// <summary>
        /// Publishes a refresh event. All subscribed view models will be refreshed for this particular player.
        /// This can be useful for pushing updates to a window based on external circumstances.
        /// For example: Refreshing the XP bar when a player gains XP.
        /// If the player does not have the window open on-screen, nothing will happen.
        /// </summary>
        /// <param name="player">The player to refresh.</param>
        /// <param name="payload">The refresh payload.</param>
        /// <param name="uiTarget">Where the windows are shown, when that is not the player, such as a creature a DM possesses.</param>
        public void PublishRefreshEvent<T>(uint player, T payload, uint uiTarget = OBJECT_INVALID)
            where T : IGuiRefreshEvent
        {
            if (!GetIsPC(player) && uiTarget == OBJECT_INVALID)
                return;

            if (uiTarget == OBJECT_INVALID)
                uiTarget = player;

            if (!_windowTypesByRefreshEvent.TryGetValue(typeof(T), out var windowTypes))
                return;

            var playerId = GetObjectUUID(player);
            if (!_playerWindows.TryGetValue(playerId, out var playerWindows))
                return;

            foreach (var windowType in windowTypes)
            {
                if (!playerWindows.TryGetValue(windowType, out var playerWindow))
                    continue;

                var windowId = BuildWindowId(windowType);

                if(NuiFindWindow(uiTarget, windowId) != 0)
                    ((IGuiRefreshable<T>)playerWindow.ViewModel).Refresh(payload);
            }
        }

        /// <summary>
        /// Refreshes every open character sheet currently displaying the supplied target.
        /// This includes sheets opened by another player, such as DM-inspected creatures.
        /// </summary>
        public void PublishCharacterSheetRefreshEvent<T>(uint target, T payload)
            where T : IGuiRefreshEvent
        {
            if (!_playerWindows.Values.Any(windows => windows.ContainsKey(GuiWindowType.CharacterSheet)))
                return;

            FrameProfiler.Count(FrameMetric.CharacterSheetRefresh);
            var windowId = BuildWindowId(GuiWindowType.CharacterSheet);

            for (var observer = GetFirstPC(); GetIsObjectValid(observer); observer = GetNextPC())
            {
                var observerId = GetObjectUUID(observer);
                if (!_playerWindows.TryGetValue(observerId, out var windows) ||
                    !windows.TryGetValue(GuiWindowType.CharacterSheet, out var playerWindow) ||
                    NuiFindWindow(observer, windowId) == 0 ||
                    playerWindow.ViewModel is not ICharacterSheetTarget viewModel ||
                    !viewModel.IsViewingTarget(target) ||
                    viewModel is not IGuiRefreshable<T> refreshable)
                {
                    continue;
                }

                refreshable.Refresh(payload);
            }
        }

        /// <summary>
        /// Skips the default NWN window open events and shows the SWLOR windows instead.
        /// Applies to the Journal, Character Sheet, Player Guide, Item Examine, and Player List panels.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleGuiEvent)]
        public void ReplaceNWNGuis()
        {
            var player = GetLastGuiEventPlayer();
            var type = GetLastGuiEventType();
            if (type != GuiEventType.DisabledPanelAttemptOpen) return;
            var target = GetLastGuiEventObject();

            var panelType = (GuiPanel)GetLastGuiEventInteger();
            if (panelType == GuiPanel.CharacterSheet)
            {
                // Player character sheet
                if (target == player)
                {
                    var payload = new CharacterSheetPayload(player, true);
                    TogglePlayerWindow(player, GuiWindowType.CharacterSheet, payload);
                }
                // Associate character sheet (droid, pet, etc.)
                else if(GetMaster(target) == player)
                {
                    var payload = new CharacterSheetPayload(target, false);
                    TogglePlayerWindow(player, GuiWindowType.CharacterSheet, payload);
                }
            }
            else if (panelType == GuiPanel.Journal)
            {
                TogglePlayerWindow(player, GuiWindowType.Quests);
            }
            else if (panelType == GuiPanel.SpellBook)
            {
                TogglePlayerWindow(player, GuiWindowType.PlayerGuide);
            }
            else if (panelType == GuiPanel.ExamineItem)
            {
                _examineOpener.ShowExamineWindow(player, target);
            }
            else if (panelType == GuiPanel.PlayerList)
            {
                // A DM's list opens on the creature they control: the DM presence's own handler of this event opens it.
                if (!_dmPresence.IsControlledByDM(player))
                    TogglePlayerWindow(player, GuiWindowType.PlayerList);
            }
        }

        /// <summary>
        /// Retrieves the window instance of a player's window.
        /// </summary>
        /// <param name="player">The player to retrieve for.</param>
        /// <param name="type">The type of window to retrieve.</param>
        /// <returns>A player's window instance of the specified type.</returns>
        public GuiPlayerWindow GetPlayerWindow(uint player, GuiWindowType type)
        {
            var playerId = GetObjectUUID(player);
            return _playerWindows[playerId][type];
        }

        /// <summary>
        /// Retrieves a window's template by the given type.
        /// </summary>
        /// <param name="type">The type of window to search for.</param>
        /// <returns>A window template.</returns>
        public GuiConstructedWindow GetWindowTemplate(GuiWindowType type)
        {
            return _windowTemplates[type];
        }

        /// <summary>
        /// When a player enters an area, close all NUI windows except those marked to stay open.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public void CloseAllWindows()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player))
                return;

            // Windows shown on a creature a DM possesses are cached under the DM. A DM's window can also still be on
            // the avatar or on a creature they possessed earlier, so close those too.
            var owner = GetIsDMPossessed(player) ? GetMaster(player) : player;
            foreach (var (type, template) in _windowTemplates)
            {
                if (template.KeepsOpenOnAreaChange)
                    continue;

                foreach (var target in _dmPresence.GetShownOn(player, type))
                {
                    if (IsWindowOpen(target, type))
                        TogglePlayerWindow(owner, type, uiTarget: target);
                }
            }
        }

        /// <summary>
        /// While a hot reload quiesces this build: closes every window of <paramref name="player"/> the way the player closes it (its
        /// close callback runs and its geometry is saved), because the next build's element ids differ (<see cref="_elementEvents"/>
        /// is rerolled) and its view models know nothing of the open window. Returns the windows the next build reopens: those whose
        /// view model takes no payload, so opening them again is what the player gets by opening them. A window that takes a payload
        /// (an item, a target, a session, a confirmation callback) cannot be opened again without it, so it stays closed.
        /// </summary>
        public IReadOnlyList<GuiReloadWindow> CloseWindowsForReload(uint player)
        {
            var reopen = new List<GuiReloadWindow>();
            var playerId = GetObjectUUID(player);
            if (!_playerWindows.TryGetValue(playerId, out var windows))
                return reopen;

            foreach (var (type, playerWindow) in windows.ToList())
            {
                foreach (var shownOn in _dmPresence.GetShownOn(player, type).ToList())
                {
                    if (!IsWindowOpen(shownOn, type))
                        continue;

                    var tether = playerWindow.ViewModel?.TetherObject ?? OBJECT_INVALID;
                    ClosePlayerWindow(player, type, shownOn);
                    if (TakesNoPayload(playerWindow))
                        reopen.Add(new GuiReloadWindow(type, shownOn, tether));
                }
            }

            return reopen;
        }

        /// <summary>
        /// When a hot reload activates this build: opens again the windows the old build closed for <paramref name="player"/>
        /// (<see cref="CloseWindowsForReload"/>), on the same object and tether, unless one is open already or its tether is gone.
        /// </summary>
        public void ReopenWindowsForReload(uint player, IReadOnlyList<GuiReloadWindow> windows)
        {
            if (windows == null)
                throw new ArgumentNullException(nameof(windows));

            foreach (var window in windows)
            {
                if (!_windowTemplates.ContainsKey(window.Type) || !GetIsObjectValid(window.ShownOn) || IsWindowOpen(window.ShownOn, window.Type))
                    continue;
                if (window.Tether != OBJECT_INVALID && !GetIsObjectValid(window.Tether))
                    continue;

                TogglePlayerWindow(player, window.Type, tetherObject: window.Tether,
                    uiTarget: window.ShownOn == player ? OBJECT_INVALID : window.ShownOn);
            }
        }

        /// <summary>
        /// While a hot reload quiesces this build: takes a window off the screen without its close callback (a conversation the
        /// next build resumes must not end), saving its geometry as a close does.
        /// </summary>
        public void DetachWindowForReload(uint player, GuiWindowType type, uint shownOn)
        {
            if (shownOn == OBJECT_INVALID)
                shownOn = player;

            var windowToken = NuiFindWindow(shownOn, BuildWindowId(type));
            if (windowToken == 0)
                return;

            NuiDestroy(shownOn, windowToken);
            var playerId = GetObjectUUID(player);
            if (_playerWindows.TryGetValue(playerId, out var windows) && windows.TryGetValue(type, out var playerWindow))
            {
                playerWindow.WindowToken = 0;
                SaveWindowGeometry(playerId, type, playerWindow.ViewModel.Geometry);
            }
        }

        /// <summary>Whether the window's view model takes no payload (it derives from the view model base with <see cref="GuiPayloadBase"/>).</summary>
        private static bool TakesNoPayload(GuiPlayerWindow playerWindow)
        {
            for (var type = playerWindow?.ViewModel?.GetType(); type != null; type = type.BaseType)
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(GuiViewModelBase<,>))
                    return type.GetGenericArguments()[1] == typeof(GuiPayloadBase);
            }

            return false;
        }

        /// <summary>
        /// Force closes a specified window, if open on the player's screen.
        /// This does NOT save the geometry of the window. Typically used for DM-specific functionality.
        /// </summary>
        /// <param name="player">The player whose window will close</param>
        /// <param name="type">The type of window</param>
        /// <param name="uiTarget">The UI target</param>
        public void CloseWindow(uint player, GuiWindowType type, uint uiTarget)
        {
            if (uiTarget == OBJECT_INVALID)
                uiTarget = player;

            if (IsWindowOpen(player, type))
            {
                var playerId = GetObjectUUID(uiTarget);
                var playerWindow = _playerWindows[playerId][type];

                NuiDestroy(player, playerWindow.WindowToken);
            }
        }

        /// <summary>
        /// Name of the texture used for the GUI elements.
        /// </summary>
        public const string GuiFontName = "fnt_es_gui";

        /// <summary>
        /// Name of the texture used for the GUI text.
        /// </summary>
        public const string TextName = "fnt_es_text";

        // The following letters represent the character locations of the elements on the GUI spritesheet.
        public const string WindowTopLeft = "a";
        public const string WindowTopMiddle = "b";
        public const string WindowTopRight = "c";
        public const string WindowMiddleLeft = "d";
        public const string WindowMiddleRight = "f";
        public const string WindowMiddleBlank = "i";
        public const string WindowBottomLeft = "h";
        public const string WindowBottomRight = "g";
        public const string WindowBottomMiddle = "e";
        public const string Arrow = "j";
        public const string BlankWhite = "k";

        // The following hex codes correspond to colors used on GUI elements.
        // Color tokens won't work on Gui elements.
        public const int ColorTransparent = unchecked((int)0xFFFFFF00);
        public const int ColorWhite = unchecked((int)0xFFFFFFFF);
        public const int ColorSilver = unchecked((int)0xC0C0C0FF);
        public const int ColorGray = unchecked((int)0x808080FF);
        public const int ColorDarkGray = unchecked((int)0x303030FF);
        public const int ColorBlack = unchecked((int)0x000000FF);
        public const int ColorRed = unchecked((int)0xFF0000FF);
        public const int ColorMaroon = unchecked((int)0x800000FF);
        public const int ColorOrange = unchecked((int)0xFFA500FF);
        public const int ColorYellow = unchecked((int)0xFFFF00FF);
        public const int ColorOlive = unchecked((int)0x808000FF);
        public const int ColorLime = unchecked((int)0x00FF00FF);
        public const int ColorGreen = unchecked((int)0x008000FF);
        public const int ColorAqua = unchecked((int)0x00FFFFFF);
        public const int ColorTeal = unchecked((int)0x008080FF);
        public const int ColorBlue = unchecked((int)0x0000FFFF);
        public const int ColorNavy = unchecked((int)0x000080FF);
        public const int ColorFuschia = unchecked((int)0xFF00FFFF);
        public const int ColorPurple = unchecked((int)0x800080FF);

        public const int ColorHealthBar = unchecked((int)0x8B0000FF);
        public const int ColorFPBar = unchecked((int)0x00008BFF);
        public const int ColorStaminaBar = unchecked((int)0x008B00FF);

        public const int ColorShieldsBar = unchecked((int)0x00AAE4FF);
        public const int ColorHullBar = unchecked((int)0x8B0000FF);
        public const int ColorCapacitorBar = unchecked((int)0xFFA500FF);

        private int ReservedIdCount;

        private readonly Dictionary<string, IdReservation> _systemReservedIdCount = new Dictionary<string, IdReservation>();

        /// <summary>
        /// Reserves the specified number of Ids for a given system.
        /// </summary>
        /// <param name="systemName">The name of the system. This should be unique across Id sets.</param>
        /// <param name="amount">The number of Ids to reserve.</param>
        /// <returns>An object containing Id reservation details.</returns>
        public IdReservation ReserveIds(string systemName, int amount)
        {
            // Ids haven't been reserved yet. Do that now.
            if (!_systemReservedIdCount.ContainsKey(systemName))
            {
                _systemReservedIdCount[systemName] = new IdReservation();
                _systemReservedIdCount[systemName].Count = amount;
                _systemReservedIdCount[systemName].StartId = ReservedIdCount;
                _systemReservedIdCount[systemName].EndId = ReservedIdCount + amount - 1;

                ReservedIdCount += amount;
            }

            return _systemReservedIdCount[systemName];
        }

        /// <summary>
        /// Retrieves a system's Id reservation.
        /// Throws an exception if the system has not yet been registered.
        /// </summary>
        /// <param name="systemName">The system to retrieve by.</param>
        /// <returns>An object containing Id reservation details.</returns>
        public IdReservation GetSystemReservation(string systemName)
        {
            return _systemReservedIdCount[systemName];
        }

        public void DrawWindow(uint player, int startId, ScreenAnchor anchor, int x, int y, int width, int height, float lifeTime = 10.0f)
        {
            var top = WindowTopLeft;
            var middle = WindowMiddleLeft;
            var bottom = WindowBottomLeft;

            for (var i = 0; i < width; i++)
            {
                top += WindowTopMiddle;
                middle += WindowMiddleBlank;
                bottom += WindowBottomMiddle;
            }

            top += WindowTopRight;
            middle += WindowMiddleRight;
            bottom += WindowBottomRight;

            if (anchor == ScreenAnchor.BottomRight)
            {
                Draw(player, bottom, x, y, anchor, startId++, lifeTime);
            }
            else
            {
                Draw(player, top, x, y, anchor, startId++, lifeTime);
            }


            for (var i = 0; i < height; i++)
            {
                Draw(player, middle, x, ++y, anchor, startId++, lifeTime);
            }

            if (anchor == ScreenAnchor.BottomRight)
            {
                Draw(player, top, x, ++y, anchor, startId, lifeTime);
            }
            else
            {
                Draw(player, bottom, x, ++y, anchor, startId, lifeTime);
            }

        }

        private void Draw(uint player, string message, int x, int y, ScreenAnchor anchor, int id, float lifeTime = 10.0f)
        {
            PostString(player, message, x, y, anchor, lifeTime, ColorWhite, ColorWhite, id, GuiFontName);
        }

        /// <summary>
        /// Gets the modified X coordinate of where to place a string within the center of a window.
        /// </summary>
        /// <param name="text">The text to place in the center.</param>
        /// <param name="windowX">The X position of the window.</param>
        /// <param name="windowWidth">The width of the window.</param>
        /// <returns>The X coordinate to place a string so that it will be in the center of the window.</returns>
        public int CenterStringInWindow(string text, int windowX, int windowWidth)
        {
            return (windowX + (windowWidth / 2)) - ((text.Length + 2) / 2);
        }
        [NWNEventHandler(ScriptName.OnModuleEquip)]
        public void RefreshOnEquip()
        {
            var player = GetPCItemLastEquippedBy();
            if (!GetIsPC(player))
                return;

            DelayCommand(0.1f, () => PublishRefreshEvent(player, new EquipItemRefreshEvent()));
        }
        [NWNEventHandler(ScriptName.OnModuleUnequip)]
        public void RefreshOnUnequip()
        {
            var player = GetPCItemLastUnequippedBy();
            if (!GetIsPC(player))
                return;

            DelayCommand(0.1f, () => PublishRefreshEvent(player, new UnequipItemRefreshEvent()));
        }

    }
}
