using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    /// <summary>
    /// The in-game Area Editor: custom areas DMs build, store and reload without a module change.
    /// Only areas made here can be edited; the module's own areas never are.
    /// A custom area is an instance as far as the rest of the server is concerned: it has no spawns,
    /// and a player who logs out inside one returns to their last regular location.
    /// </summary>
    public static partial class AreaEditor
    {
        /// <summary>The area local that holds the Id of the saved area a custom area was loaded from.</summary>
        public const string AreaIdVariable = "AREA_EDITOR_ID";

        /// <summary>Tag prefix of the waypoints and triggers links create; these are rebuilt at load, never stored.</summary>
        public const string LinkTagPrefix = "AREAEDIT_LINK_";

        private const string AreaTagPrefix = "AREAEDIT_";
        private const string TemplateAreaResref = "area_template";

        // Custom areas do not follow a planet's weather; a DM sets the sky, fog and weather directly.
        private const string WeatherClimateVariable = "VAR_WEATHER_CLIMATE";
        private const string NoWeatherClimate = "None";

        // The weather a DM chose, plus one, so an unset local reads as no choice.
        private const string WeatherVariable = "AREA_EDITOR_WEATHER";

        private static readonly Dictionary<string, AreaEditorTileset> _tilesets = new(StringComparer.OrdinalIgnoreCase);
        private static List<AreaEditorTileset> _usableTilesets;

        // Where the search for installed tilesets stops if the engine never reports the end of its list.
        private const int MaxTilesetsListed = 1000;

        private static string _templateJson;

        private static readonly Dictionary<string, AreaEditorSession> _sessionsById = new();
        private static readonly Dictionary<uint, AreaEditorSession> _sessionsByArea = new();
        private static readonly Dictionary<uint, AreaEditorToolState> _toolStates = new();
        private static bool? _authorizationOverride;

        /// <summary>
        /// The tilesets a custom area can use: every tileset the server has, from the module's haks and
        /// the base game, whether or not one of the module's own areas uses it. Read once, on first use.
        /// </summary>
        public static IReadOnlyList<AreaEditorTileset> GetTilesets()
        {
            if (_usableTilesets != null) return _usableTilesets;

            var resrefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var nth = 1; nth <= MaxTilesetsListed; nth++)
            {
                var resref = ResManFindPrefix(string.Empty, ResType.SET, nth, true);
                if (string.IsNullOrWhiteSpace(resref)) break;
                resrefs.Add(resref);
            }

            _usableTilesets = resrefs
                .Select(GetTileset)
                .Where(tileset => tileset != null && tileset.IsUsable)
                .OrderBy(tileset => tileset.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(tileset => tileset.ResRef, StringComparer.Ordinal)
                .ToList();
            return _usableTilesets;
        }

        /// <summary>
        /// Reads and caches one tileset. The result is never null; check <see cref="AreaEditorTileset.IsUsable"/>.
        /// </summary>
        public static AreaEditorTileset GetTileset(string resref)
        {
            resref = (resref ?? string.Empty).Trim().ToLowerInvariant();
            if (_tilesets.TryGetValue(resref, out var cached)) return cached;

            var text = string.IsNullOrEmpty(resref) ? string.Empty : ResManGetFileContents(resref, (int)ResType.SET);
            var tileset = AreaEditorTileset.Parse(resref, text, strRef => GetStringByStrRef(strRef));
            _tilesets[resref] = tileset;
            return tileset;
        }

        /// <summary>
        /// Returns true when the actor is a DM or admin. Accepts a DM avatar or the creature they possess.
        /// </summary>
        public static bool IsAuthorized(uint actor)
        {
            if (_authorizationOverride.HasValue) return _authorizationOverride.Value;

            var controlled = DMPresence.GetControlledCreature(DMPresence.GetDM(actor));
            if (!GetIsObjectValid(controlled)) return false;

            var level = Authorization.GetAuthorizationLevel(controlled);
            return level.HasFlag(AuthorizationLevel.DM) || level.HasFlag(AuthorizationLevel.Admin);
        }

        /// <summary>
        /// Forces every authorization check to the given answer. Intended solely for the in-engine test
        /// harness, whose stand-in players have no CD key to authorize. Pass null to restore the real check.
        /// Always restore in a finally block.
        /// </summary>
        public static void SetAuthorizationOverride(bool? forcedAnswer)
        {
            _authorizationOverride = forcedAnswer;
        }

        /// <summary>
        /// Returns true when the area is a loaded custom area.
        /// </summary>
        public static bool IsCustomArea(uint area)
        {
            return _sessionsByArea.ContainsKey(area);
        }

        /// <summary>
        /// The loaded custom area an object is in, or null.
        /// </summary>
        public static AreaEditorSession GetSession(uint area)
        {
            return _sessionsByArea.TryGetValue(area, out var session) ? session : null;
        }

        /// <summary>
        /// The loaded custom area with this saved-area Id, or null when it is not loaded.
        /// </summary>
        public static AreaEditorSession GetSessionById(string id)
        {
            return !string.IsNullOrEmpty(id) && _sessionsById.TryGetValue(id, out var session) ? session : null;
        }

        /// <summary>
        /// Every custom area loaded right now.
        /// </summary>
        public static IReadOnlyList<AreaEditorSession> GetSessions()
        {
            return _sessionsById.Values.ToList();
        }

        /// <summary>
        /// The custom area a DM, or the creature they possess, is standing in, or null.
        /// </summary>
        public static AreaEditorSession GetCurrentSession(uint actor)
        {
            return GetSession(GetArea(DMPresence.GetControlledCreature(DMPresence.GetDM(actor))));
        }

        /// <summary>
        /// The custom area a DM's map and tile tools work on: the loaded area they opened from outside
        /// (<see cref="OpenForBuilding"/>), or else the one they stand in. Null when neither.
        /// </summary>
        public static AreaEditorSession GetBuildSession(uint actor)
        {
            var state = GetToolState(actor);
            var opened = GetSessionById(state.OutsideAreaId);
            if (opened != null) return opened;

            // An opened area that was unloaded is let go, so loading it again does not bring it back unasked.
            state.OutsideAreaId = string.Empty;
            return GetCurrentSession(actor);
        }

        /// <summary>
        /// Puts a DM's map and tile tools on a loaded custom area, whether or not they stand in it. A new
        /// area in a tileset whose floors are all features and groups has nowhere to stand, so it cannot be
        /// entered until something is placed in it. The area stays the DM's build area until they walk into
        /// a custom area, open another, or it is unloaded.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string OpenForBuilding(uint dm, AreaEditorSession session)
        {
            var error = CheckAccess(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;

            // The area the DM stands in needs no choice: letting the choice go puts the tools back on it.
            GetToolState(dm).OutsideAreaId = GetCurrentSession(dm) == session ? string.Empty : session.Id;

            // The DM's own windows follow the choice the way they follow a walk into another area.
            var owner = DMPresence.GetDM(dm);
            Gui.PublishRefreshEvent(owner, new AreaEditorRefreshEvent { CurrentAreaChanged = true }, DMPresence.GetControlledCreature(owner));
            return string.Empty;
        }

        /// <summary>
        /// A DM's tool choices, kept for as long as they stay logged in.
        /// </summary>
        public static AreaEditorToolState GetToolState(uint actor)
        {
            var dm = DMPresence.GetDM(actor);
            if (!_toolStates.TryGetValue(dm, out var state))
            {
                state = new AreaEditorToolState();
                _toolStates[dm] = state;
            }

            return state;
        }

        [NWNEventHandler(ScriptName.OnClientDisconnectBefore)]
        public static void ForgetToolState()
        {
            _toolStates.Remove(OBJECT_SELF);
        }

        /// <summary>
        /// Tells a DM's open Area Editor windows that the DM is now in another area.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public static void RefreshWindowsOnAreaEnter()
        {
            // A DM may walk in as their avatar or as a creature they possess.
            var entering = GetEnteringObject();
            if (!GetIsPC(entering) && !GetIsDMPossessed(entering)) return;

            var dm = DMPresence.GetDM(entering);
            if (!_toolStates.TryGetValue(dm, out var state)) return;

            // Walking into a custom area puts the tools on it: the area opened from outside is let go.
            if (GetSession(GetArea(entering)) != null)
                state.OutsideAreaId = string.Empty;

            Gui.PublishRefreshEvent(dm, new AreaEditorRefreshEvent { CurrentAreaChanged = true }, entering);
        }

        /// <summary>
        /// Moves a DM's open Area Editor windows to whatever the DM controls next when they possess a
        /// creature or return to their avatar. A window left on the object the DM no longer controls
        /// stays on their screen but stops receiving updates, so its status and tools would go stale.
        /// </summary>
        [NWNEventHandler(ScriptName.OnDMPossessBefore)]
        [NWNEventHandler(ScriptName.OnDMPossessFullPowerBefore)]
        public static void MoveWindowsOnPossession()
        {
            // Possessing starts on the avatar; returning to it starts on the possessed creature.
            var current = OBJECT_SELF;
            if (!GetIsDM(current) && !GetIsDMPossessed(current)) return;

            var dm = DMPresence.GetDM(current);
            foreach (var type in new[] { GuiWindowType.DMAreaEditor, GuiWindowType.DMAreaEditorMap })
            {
                // NUI windows belong to the client, so the object the DM controls right now finds them.
                if (!Gui.IsWindowOpen(current, type)) continue;

                // Possession has not settled while the event runs, so follow it on the next tick.
                DelayCommand(0.1f, () =>
                {
                    DMPresence.CloseWindow(dm, type);
                    DMPresence.ShowWindow(dm, type);
                });
            }
        }

        private static string BuildTag(string id)
        {
            return AreaTagPrefix + id.Replace("-", string.Empty).ToUpperInvariant().Substring(0, 12);
        }

        private static string GetCDKey(uint actor)
        {
            return GetPCPublicCDKey(DMPresence.GetControlledCreature(DMPresence.GetDM(actor)));
        }

        // Every DM's open Area Editor windows learn about a change, whoever made it.
        private static void PublishRefresh(AreaEditorRefreshEvent refresh)
        {
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                if (!DMPresence.IsControlledByDM(player) && !IsAuthorizedPlayerWindowHolder(player)) continue;
                Gui.PublishRefreshEvent(player, refresh, DMPresence.GetControlledCreature(player));
            }
        }

        // Admins testing with a player character also hold these windows.
        private static bool IsAuthorizedPlayerWindowHolder(uint player)
        {
            return _toolStates.ContainsKey(player);
        }
    }
}
