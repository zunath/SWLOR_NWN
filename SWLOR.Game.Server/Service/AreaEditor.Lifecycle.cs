using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Area;

namespace SWLOR.Game.Server.Service
{
    // Creating, storing, loading and removing custom areas.
    public static partial class AreaEditor
    {
        private const int DestroyWarnAttempts = 20;
        private const float DestroyRetrySeconds = 1.0f;
        private const string StoreFailedMessage = "The database could not store the area. Nothing was saved. Try again.";
        private const string SaveUnconfirmedMessage = "The database did not confirm the save. Save the area again.";
        private const string NewAreaUnconfirmedMessage = "The area may not be saved. Check the list before trying again.";
        private const string RemovalsUnreadMessage = "The database is not answering. Try again in a moment.";

        // A database write that failed is tried again every half minute until it works. A problem
        // that lasts is logged on every twentieth try, which is every ten minutes.
        private const float StorageRetrySeconds = 30f;
        private const int StorageRetriesPerReport = 20;

        // How many stored contents records the startup sweep reads at a time.
        private const int ContentsPageSize = 200;

        // The engine drops a jump to a spot nobody can land on, so someone still inside a closing area
        // after this many tries is sent to the next way out.
        private const int TriesPerWayOut = 5;

        // Saved areas whose removal has begun but is not finished. To DMs they are gone already.
        private static readonly HashSet<string> _pendingRemovals = new();

        // Whether the stored record of those removals has been read. Until it has, the record is not
        // written: a write would drop the removals it lists.
        private static bool _pendingRemovalsRead;

        // Set when the startup areas could not be loaded because the record of removals was unreadable.
        private static bool _startupAreasWaiting;

        // Set from server start until every startup area has had its turn. Until then no DM loads or
        // creates an area: the startup areas fit among the loaded areas only while nothing else is loaded first.
        private static bool _startupLoadPending;
        private const string StartupLoadingMessage = "The server is still loading its startup areas. Try again in a moment.";

        // Removals with a retry waiting, so each has one at a time, and whether a retry of the record alone waits.
        private static readonly HashSet<string> _removalRetries = new();
        private static bool _recordRetryWaiting;

        // Set by the in-engine test harness only: stands in for the read of the stored record.
        private static Func<AreaEditorPendingRemovals> _removalRecordReadOverride;

        // Unloaded areas the engine has not destroyed yet, by saved-area Id. They still count as loaded.
        private static readonly Dictionary<string, uint> _closingAreas = new();

        private static int LoadedAreaCount => _sessionsById.Count + _closingAreas.Count;

        /// <summary>
        /// Loads the saved areas a hosted event sends players to, then those marked "load when the server
        /// starts". Removals a stop interrupted are finished first.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void LoadBootAreas()
        {
            _startupLoadPending = true;
            ResumeRemovals();

            // No stored area is loaded before the record of removals has been read: one it lists is
            // being removed. The startup areas are loaded by the retry that reads it, and contents
            // without a listing are looked for then too, since their removal goes on that record.
            if (_pendingRemovalsRead)
            {
                RemoveUnlistedContents();
                LoadStartupAreas();
            }
            else
            {
                _startupAreasWaiting = true;
            }
        }

        // "settled" holds the areas an earlier try already got an answer for, loaded or not.
        private static void LoadStartupAreas(int attempt = 1, HashSet<string> settled = null)
        {
            settled ??= new HashSet<string>();
            HashSet<string> arrivals;
            List<AreaEditorSavedArea> listed;
            try
            {
                arrivals = GetEventArrivalAreaIds();
                listed = GetSavedAreas();
            }
            catch (Exception ex)
            {
                // An event's area that is not loaded leaves the event with nowhere to arrive,
                // so what to load is read again until the database answers.
                if (attempt == 1 || attempt % StorageRetriesPerReport == 0)
                    Log.Write(LogGroup.Error, $"The custom areas to load at startup could not be read (try {attempt}); still trying. {ex}", true);
                RunLater(StorageRetrySeconds, () => LoadStartupAreas(attempt + 1, settled));
                return;
            }

            // An event finds its arrival point only in a loaded area, so those areas come first.
            var areas = listed
                .Where(area => (area.LoadAtBoot || arrivals.Contains(area.Id))
                    && !settled.Contains(area.Id) && GetSessionById(area.Id) == null)
                .OrderByDescending(area => arrivals.Contains(area.Id));
            var retry = false;
            foreach (var saved in areas)
            {
                AreaEditorSavedAreaData contents;
                try
                {
                    contents = DB.Get<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(saved.Id));
                }
                catch (Exception ex)
                {
                    // Nothing is built before the contents are read, so this area is read again.
                    if (attempt == 1 || attempt % StorageRetriesPerReport == 0)
                        ReportStorageProblem(saved.Id, $"Its contents could not be read to load it at startup (try {attempt}); still trying. {ex}");
                    retry = true;
                    continue;
                }

                settled.Add(saved.Id);
                try
                {
                    var error = LoadSaved(saved, () => contents, out _);
                    if (!string.IsNullOrEmpty(error))
                        Log.Write(LogGroup.Error, $"Custom area '{saved.Name}' ({saved.Id}) was not loaded at startup: {error}", true);
                }
                catch (Exception ex)
                {
                    Log.Write(LogGroup.Error, $"Custom area '{saved.Name}' ({saved.Id}) failed to load at startup. {ex}", true);
                }
            }

            if (retry)
                RunLater(StorageRetrySeconds, () => LoadStartupAreas(attempt + 1, settled));
            else
                _startupLoadPending = false;
        }

        /// <summary>
        /// Every saved custom area, by name. Reads the listing records only, never the stored areas.
        /// </summary>
        public static List<AreaEditorSavedArea> GetSavedAreas()
        {
            var query = new DBQuery<AreaEditorSavedArea>()
                .OrderBy(nameof(AreaEditorSavedArea.Name))
                .AddPaging(AreaEditorLimits.MaxSavedAreas, 0);
            return DB.Search(query).Where(area => !_pendingRemovals.Contains(area.Id)).ToList();
        }

        // A saved area's listing, or null when it does not exist or is being removed.
        private static AreaEditorSavedArea GetSaved(string id)
        {
            return string.IsNullOrEmpty(id) || _pendingRemovals.Contains(id) ? null : DB.Get<AreaEditorSavedArea>(id);
        }

        // The saved areas hosted events arrive in. Read from the database: at startup the events
        // themselves may not be loaded yet. A failed read is the caller's to retry, never "no events".
        private static HashSet<string> GetEventArrivalAreaIds()
        {
            var ids = new HashSet<string>();
            foreach (var hostedEvent in DB.Search(new DBQuery<HostedEvent>().AddPaging(500, 0)))
            {
                var key = hostedEvent.ArrivalAreaResref ?? string.Empty;
                if (key.StartsWith(ArrivalKeyPrefix, StringComparison.Ordinal))
                    ids.Add(key.Substring(ArrivalKeyPrefix.Length));
            }

            return ids;
        }

        /// <summary>
        /// Makes a new custom area filled with one terrain, stores it and loads it.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Create(uint dm, string name, string tilesetResref, int width, int height,
            string fillTerrain, out AreaEditorSession session)
        {
            session = null;
            if (!IsAuthorized(dm)) return "Only DMs can create areas.";

            var nameError = ValidateName(name, string.Empty, out name);
            if (!string.IsNullOrEmpty(nameError)) return nameError;

            if (width < AreaEditorLimits.MinDimension || width > AreaEditorLimits.MaxDimension ||
                height < AreaEditorLimits.MinDimension || height > AreaEditorLimits.MaxDimension)
                return $"Width and height must be between {AreaEditorLimits.MinDimension} and {AreaEditorLimits.MaxDimension} tiles.";

            var tileset = GetTilesets().FirstOrDefault(t => t.ResRef == (tilesetResref ?? string.Empty).ToLowerInvariant());
            if (tileset == null) return "Pick a tileset.";

            if (_startupLoadPending) return StartupLoadingMessage;
            if (LoadedAreaCount >= AreaEditorLimits.MaxLoadedAreas)
                return $"{AreaEditorLimits.MaxLoadedAreas} custom areas are loaded already. Unload one first.";
            if (DB.SearchCount(new DBQuery<AreaEditorSavedArea>()) >= AreaEditorLimits.MaxSavedAreas)
                return $"{AreaEditorLimits.MaxSavedAreas} custom areas are saved already. Delete one first.";

            var fill = tileset.DefaultTile.Value;
            if (!string.IsNullOrWhiteSpace(fillTerrain))
            {
                var probe = AreaEditorTileEngine.Fill(tileset, AreaEditorGrid.Filled(1, 1, fill), fillTerrain);
                if (!probe.Accepted) return "That terrain cannot fill an area in this tileset.";
                if (probe.Changes.Count > 0) fill = probe.Changes[0].After;
            }

            var saved = new AreaEditorSavedArea
            {
                Name = name,
                Tileset = tileset.ResRef,
                Width = width,
                Height = height,
                CreatedByName = GetName(DMPresence.GetDM(dm)),
                CreatedByCDKey = GetCDKey(dm),
                LastSavedByName = GetName(DMPresence.GetDM(dm)),
                DateSaved = DateTime.UtcNow
            };

            var json = AreaEditorAreaJson.BuildNew(GetTemplateJson(), name, BuildTag(saved.Id), tileset.ResRef, width,
                height, fill, tileset.Definition.Interior);
            if (string.IsNullOrEmpty(json)) return "The new area could not be built.";

            var storeError = Store(saved, json, null, true);
            if (!string.IsNullOrEmpty(storeError)) return storeError;

            var error = LoadJson(saved, json, null, out session);
            if (!string.IsNullOrEmpty(error))
            {
                RemoveStored(saved.Id);
                return error;
            }

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} created custom area '{name}' ({saved.Id}): {width}x{height} {tileset.ResRef}.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = saved.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Loads a saved custom area so it can be entered and edited.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Load(uint dm, string id, out AreaEditorSession session)
        {
            session = null;
            if (!IsAuthorized(dm)) return "Only DMs can load areas.";

            var saved = GetSaved(id);
            if (saved == null) return "That area no longer exists.";
            if (_startupLoadPending) return StartupLoadingMessage;

            var error = LoadSaved(saved, out session);
            if (!string.IsNullOrEmpty(error)) return error;

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} loaded custom area '{saved.Name}' ({saved.Id}).");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = saved.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Stores the live area: tiles, settings, placeables, doors, waypoints, triggers, sounds and items.
        /// Creatures are never stored.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Save(uint dm, AreaEditorSession session)
        {
            if (session == null || !_sessionsById.ContainsKey(session.Id)) return "That area is not loaded.";
            if (!IsAuthorized(dm)) return "Only DMs can save areas.";

            var saved = GetSaved(session.Id);
            if (saved == null) return "That area no longer exists.";

            var json = BuildStoredJson(session, session.Name, BuildTag(session.Id));
            if (string.IsNullOrEmpty(json)) return "The area could not be read.";

            saved.Name = session.Name;
            saved.Tileset = session.Tileset.ResRef;
            saved.Width = session.Grid.Width;
            saved.Height = session.Grid.Height;
            saved.LastSavedByName = GetName(DMPresence.GetDM(dm));
            saved.DateSaved = DateTime.UtcNow;
            var storeError = Store(saved, json, ReadSettings(session), false);
            if (!string.IsNullOrEmpty(storeError)) return storeError;

            session.IsDirty = false;
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} saved custom area '{saved.Name}' ({saved.Id}).");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = saved.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Stores the live area as a new saved area under another name. The loaded area stays the original.
        /// Links are not copied.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string SaveCopy(uint dm, AreaEditorSession session, string newName)
        {
            if (session == null || !_sessionsById.ContainsKey(session.Id)) return "That area is not loaded.";
            if (!IsAuthorized(dm)) return "Only DMs can save areas.";

            var nameError = ValidateName(newName, string.Empty, out newName);
            if (!string.IsNullOrEmpty(nameError)) return nameError;
            if (DB.SearchCount(new DBQuery<AreaEditorSavedArea>()) >= AreaEditorLimits.MaxSavedAreas)
                return $"{AreaEditorLimits.MaxSavedAreas} custom areas are saved already. Delete one first.";

            var copy = new AreaEditorSavedArea
            {
                Name = newName,
                Tileset = session.Tileset.ResRef,
                Width = session.Grid.Width,
                Height = session.Grid.Height,
                CreatedByName = GetName(DMPresence.GetDM(dm)),
                CreatedByCDKey = GetCDKey(dm),
                LastSavedByName = GetName(DMPresence.GetDM(dm)),
                DateSaved = DateTime.UtcNow
            };

            var json = BuildStoredJson(session, newName, BuildTag(copy.Id));
            if (string.IsNullOrEmpty(json)) return "The area could not be read.";

            var storeError = Store(copy, json, ReadSettings(session), true);
            if (!string.IsNullOrEmpty(storeError)) return storeError;

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} saved a copy of custom area '{session.Name}' ({session.Id}) as '{newName}' ({copy.Id}).");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = copy.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Renames a saved area, and the live area when it is loaded.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Rename(uint dm, string id, string newName)
        {
            if (!IsAuthorized(dm)) return "Only DMs can rename areas.";

            var saved = GetSaved(id);
            if (saved == null) return "That area no longer exists.";

            var removal = CheckNotBeingRemoved(id);
            if (!string.IsNullOrEmpty(removal)) return removal;

            var nameError = ValidateName(newName, id, out newName);
            if (!string.IsNullOrEmpty(nameError)) return nameError;

            var session = GetSessionById(id);
            if (session != null)
            {
                var busy = CheckCanEdit(dm, session);
                if (!string.IsNullOrEmpty(busy)) return busy;
            }

            var oldName = saved.Name;
            saved.Name = newName;
            // A write that fails may have stored the name before it failed, so what is stored decides.
            var outcome = AreaEditorStorage.WriteAndCheck(
                () => DB.Set(saved),
                () => string.Equals(ReadStoredName(id), newName, StringComparison.Ordinal),
                problem => ReportStorageProblem(id, problem));
            if (outcome == AreaEditorWriteOutcome.NotStored)
            {
                saved.Name = oldName;
                return AreaEditorStorage.RenameRefusedMessage;
            }

            // An area that is not loaded has nothing to keep in step with its listing.
            if (outcome == AreaEditorWriteOutcome.Unknown && session == null)
            {
                saved.Name = oldName;
                PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
                return AreaEditorStorage.RenameUnknownMessage;
            }

            // A loaded area takes the name even when the database has not confirmed it: its next save
            // writes the name it carries, so it must not carry the old one over a listing that was renamed.
            if (session != null)
            {
                session.Name = newName;
                SetName(session.Area, newName);
                // The stored area carries its own name; it is rewritten at the next save.
                session.IsDirty = true;
                NoteChange(dm, session);
            }

            var unconfirmed = outcome == AreaEditorWriteOutcome.Unknown;
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} renamed custom area '{oldName}' ({id}) to '{newName}'{(unconfirmed ? "; the database has not confirmed it yet" : string.Empty)}.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
            return unconfirmed ? AreaEditorStorage.RenameUnconfirmedNote : string.Empty;
        }

        // The name the database holds for a saved area, read past the records this frame already holds:
        // the one being renamed carries the new name whether or not it was stored. Null when there is none.
        private static string ReadStoredName(string id)
        {
            var stored = DB.GetRawJson<AreaEditorSavedArea>(id);
            return string.IsNullOrEmpty(stored)
                ? null
                : JObject.Parse(stored).Value<string>(nameof(AreaEditorSavedArea.Name));
        }

        // Whether the database holds a saved area as loading at startup, read past the records this
        // frame already holds. Null when there is no such area.
        private static bool? ReadStoredLoadAtBoot(string id)
        {
            var stored = DB.GetRawJson<AreaEditorSavedArea>(id);
            return string.IsNullOrEmpty(stored)
                ? null
                : JObject.Parse(stored).Value<bool?>(nameof(AreaEditorSavedArea.LoadAtBoot));
        }

        /// <summary>
        /// Sets whether a saved area loads when the server starts.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string SetLoadAtBoot(uint dm, string id, bool loadAtBoot)
        {
            if (!IsAuthorized(dm)) return "Only DMs can change areas.";

            var saved = GetSaved(id);
            if (saved == null) return "That area no longer exists.";

            var removal = CheckNotBeingRemoved(id);
            if (!string.IsNullOrEmpty(removal)) return removal;

            // The areas hosted events arrive in load at startup too, and before the marked ones.
            if (loadAtBoot && !saved.LoadAtBoot && !AreaEditorLimits.FitsAtStartup(id, GetStartupAreaIds(null)))
                return $"{AreaEditorLimits.MaxLoadedAreas} areas load at startup already.";

            var before = saved.LoadAtBoot;
            saved.LoadAtBoot = loadAtBoot;
            // A write that fails may have stored the setting before it failed, so what is stored decides.
            var outcome = AreaEditorStorage.WriteAndCheck(
                () => DB.Set(saved),
                () => ReadStoredLoadAtBoot(id) == loadAtBoot,
                problem => ReportStorageProblem(id, problem));
            if (outcome == AreaEditorWriteOutcome.NotStored)
            {
                saved.LoadAtBoot = before;
                return AreaEditorStorage.StartupRefusedMessage;
            }

            // Nobody knows what is stored: the record held this frame goes back to what it was, and
            // every list reads the area again.
            if (outcome == AreaEditorWriteOutcome.Unknown)
            {
                saved.LoadAtBoot = before;
                PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
                return AreaEditorStorage.StartupUnknownMessage;
            }

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} set custom area '{saved.Name}' ({id}) to {(loadAtBoot ? "load" : "not load")} at startup.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Removes a loaded custom area from the world. Unsaved changes are lost.
        /// An area a hosted event sends players to stays loaded until the event has another arrival point.
        /// Everyone inside is sent out first: through the area's first link, or, when it has none, a player
        /// to their last regular location (their respawn point when that is gone) and a DM to the module's start.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Unload(uint dm, AreaEditorSession session)
        {
            if (session == null || !_sessionsById.ContainsKey(session.Id)) return "That area is not loaded.";
            if (!IsAuthorized(dm)) return "Only DMs can unload areas.";

            var arrival = CheckNoEventArrives(session.Id);
            if (!string.IsNullOrEmpty(arrival)) return arrival;

            var busy = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(busy)) return busy;

            // Read before anything changes: if the database cannot be reached, the area stays loaded
            // and the unload can be tried again.
            var exit = GetFirstLinkExit(GetSaved(session.Id));
            UnloadSession(session, exit);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} unloaded custom area '{session.Name}' ({session.Id}).");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Deletes a saved custom area for good, and unloads it when it is loaded.
        /// An area a hosted event sends players to is not deleted until the event has another arrival point.
        /// When the database refuses, nothing is removed and a loaded area stays loaded, unsaved changes and all.
        /// When the database does not answer at all, the area is gone to every DM and the server removes
        /// the records once the database answers.
        /// </summary>
        /// <returns>
        /// An error message, a note when the area is deleted but the database has not confirmed it yet,
        /// or an empty string on success.
        /// </returns>
        public static string Delete(uint dm, string id)
        {
            if (!IsAuthorized(dm)) return "Only DMs can delete areas.";

            var saved = GetSaved(id);
            if (saved == null) return "That area no longer exists.";

            var arrival = CheckNoEventArrives(id);
            if (!string.IsNullOrEmpty(arrival)) return arrival;

            var session = GetSessionById(id);
            if (session != null)
            {
                var busy = CheckCanEdit(dm, session);
                if (!string.IsNullOrEmpty(busy)) return busy;
            }

            var withdrawal = RemoveStored(id);
            if (withdrawal == AreaEditorWithdrawal.Kept) return AreaEditorStorage.DescribeDelete(withdrawal);

            // The removal has begun, so the area is gone for good: only now does the live area go.
            // Records the database has not let go of yet are the server's to remove.
            if (session != null) UnloadSession(session, GetFirstLinkExit(saved));
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });

            var unconfirmed = withdrawal == AreaEditorWithdrawal.Unconfirmed;
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} deleted custom area '{saved.Name}' ({id}){(unconfirmed ? "; the database has not confirmed it yet" : string.Empty)}.");
            return AreaEditorStorage.DescribeDelete(withdrawal);
        }

        /// <summary>What a DM is told when a custom area has no ground to stand on yet.</summary>
        public const string NowhereToStandText = "Nowhere to stand there yet. Use Map to build a floor first.";

        /// <summary>
        /// Moves a DM into a loaded custom area.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Enter(uint dm, AreaEditorSession session)
        {
            if (session == null || !_sessionsById.ContainsKey(session.Id)) return "That area is not loaded.";
            if (!IsAuthorized(dm)) return "Only DMs can do that.";

            // A jump inside the same area is not an arrival, so landing on a link end would carry the DM out.
            if (GetArea(DMPresence.GetControlledCreature(DMPresence.GetDM(dm))) == session.Area)
                return "You are already in that area.";

            // A new area in a tileset whose floors are all features and groups has no ground to stand on.
            if (!DMObjectSearch.GetAreaJumpLocations(session.Area).Any(location => DMPresence.CanLandAt(dm, location)))
                return NowhereToStandText;

            DMPresence.JumpToArea(dm, session.Area, $"custom area '{session.Name}'");
            return string.Empty;
        }

        /// <summary>
        /// Reads the stored JSON of a saved area, or an empty string when it is missing or damaged.
        /// </summary>
        public static string GetStoredJson(string id)
        {
            return ReadStoredJson(DB.Get<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)));
        }

        private static string ReadStoredJson(AreaEditorSavedAreaData data)
        {
            return data == null ? string.Empty : AreaEditorCompression.Decompress(data.Data);
        }

        // Tiles and settings share the contents record, which is one write: a load never pairs new
        // settings with old tiles. The order of the two records, and what is taken back when a write
        // fails, is AreaEditorStorage's. Returns a message for the DM, empty when the area was stored.
        private static string Store(AreaEditorSavedArea saved, string json, AreaEditorAreaSettings settings, bool isNew)
        {
            var contents = new AreaEditorSavedAreaData
            {
                Id = AreaEditorSavedAreaData.IdFor(saved.Id),
                Data = AreaEditorCompression.Compress(json),
                Settings = settings
            };

            var result = AreaEditorStorage.Publish(isNew,
                () => DB.Set(contents),
                () => DB.Set(saved),
                () => RemoveStored(saved.Id),
                problem => ReportStorageProblem(saved.Id, problem));

            if (result == AreaEditorPublishResult.Stored) return string.Empty;
            if (result == AreaEditorPublishResult.NotStored) return StoreFailedMessage;
            if (!isNew) return SaveUnconfirmedMessage;

            // The new area may be stored whole, so the list of areas shows whether it is.
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = saved.Id, AreaListChanged = true });
            return NewAreaUnconfirmedMessage;
        }

        // Removes a saved area's records for good. The removal is written to the record of pending
        // removals before anything is removed, so a removal the database interrupts is finished later,
        // by the retries here or when the server next starts, and never leaves half an area behind.
        // Anything but Kept means the area is gone to DMs from now on.
        private static AreaEditorWithdrawal RemoveStored(string id)
        {
            // The record is read before anything is decided. A removal it already lists is finished,
            // never called off: reading the record later, half way through, would bring that removal
            // back after the DM was told the area is kept.
            return AreaEditorStorage.WithdrawUnlessRecorded(
                () => IsRemovalRecorded(id),
                () =>
                {
                    // A retry that is already waiting finishes it.
                    if (!_removalRetries.Contains(id)) FinishRemoval(id, 1);
                    return !_pendingRemovals.Contains(id);
                },
                () => WithdrawStored(id),
                problem => ReportStorageProblem(id, problem));
        }

        // Whether the record of removals lists an area. The record is read first when this run has not
        // read it yet; throws while it cannot be read.
        private static bool IsRemovalRecorded(string id)
        {
            if (!_pendingRemovalsRead) ReadPendingRemovals();
            return _pendingRemovals.Contains(id);
        }

        // Why a stored area cannot be loaded or changed right now, or an empty string. An area the
        // record of removals lists is being removed, and until the record has been read that is not
        // known of any stored area: work on one would be lost when its removal is finished.
        private static string CheckNotBeingRemoved(string id)
        {
            var status = AreaEditorStorage.ReadRemovalStatus(() => IsRemovalRecorded(id));
            if (status == AreaEditorRemovalStatus.Unknown) return RemovalsUnreadMessage;
            return status == AreaEditorRemovalStatus.Recorded ? "That area no longer exists." : string.Empty;
        }

        private static AreaEditorWithdrawal WithdrawStored(string id)
        {
            var withdrawal = AreaEditorStorage.Withdraw(
                () =>
                {
                    _pendingRemovals.Add(id);
                    WritePendingRemovals();
                },
                () =>
                {
                    _pendingRemovals.Remove(id);
                    WritePendingRemovals();
                },
                () => DB.Delete<AreaEditorSavedArea>(id),
                () => DB.Delete<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)),
                () => ClearPendingRemoval(id),
                problem => ReportStorageProblem(id, problem));

            // The record may list the area, and it would then be removed at the next start whatever a DM
            // did with it meanwhile. So the removal goes ahead: hidden now, removed once the database answers.
            if (withdrawal == AreaEditorWithdrawal.Unconfirmed) _pendingRemovals.Add(id);
            if (withdrawal == AreaEditorWithdrawal.Unfinished || withdrawal == AreaEditorWithdrawal.Unconfirmed)
                RetryRemovalLater(id, 2);
            return withdrawal;
        }

        // One more try at a removal that has begun. It is tried until it works; until then the area
        // stays hidden from DMs, and what the record lists is also finished when the server next starts.
        private static void FinishRemoval(string id, int attempt)
        {
            _removalRetries.Remove(id);
            if (!_pendingRemovals.Contains(id)) return;

            var finished = AreaEditorStorage.Finish(
                WritePendingRemovals,
                () => DB.Delete<AreaEditorSavedArea>(id),
                () => DB.Delete<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)),
                () => ClearPendingRemoval(id),
                problem =>
                {
                    if (attempt == 1 || attempt % StorageRetriesPerReport == 0)
                        ReportStorageProblem(id, $"Try {attempt} to remove it failed; still trying. {problem}");
                });

            if (!finished) RetryRemovalLater(id, attempt + 1);
        }

        private static void RetryRemovalLater(string id, int attempt)
        {
            if (_removalRetries.Add(id))
                RunLater(StorageRetrySeconds, () => FinishRemoval(id, attempt));
        }

        private static void ClearPendingRemoval(string id)
        {
            _pendingRemovals.Remove(id);
            SyncPendingRemovals(1);
        }

        // Writes the record of pending removals, and keeps trying until the database takes it. A removal
        // left on the record after it finished is harmless: removing an area that is gone changes nothing.
        private static void SyncPendingRemovals(int attempt)
        {
            try
            {
                WritePendingRemovals();
                return;
            }
            catch (Exception ex)
            {
                if (attempt == 1 || attempt % StorageRetriesPerReport == 0)
                    Log.Write(LogGroup.Error, $"The record of custom areas being removed could not be written (try {attempt}); still trying. {ex}", true);
            }

            // One retry at a time: it writes whatever the record should hold by then.
            if (attempt == 1 && _recordRetryWaiting) return;

            _recordRetryWaiting = true;
            RunLater(StorageRetrySeconds, () =>
            {
                _recordRetryWaiting = false;
                SyncPendingRemovals(attempt + 1);
            });
        }

        // The record is one write of every removal that has begun, so it must hold what the stored
        // record lists too: a record that could not be read at startup is read here first, and the
        // write fails, changing nothing, while it still cannot be read.
        private static void WritePendingRemovals()
        {
            if (!_pendingRemovalsRead) ReadPendingRemovals();
            DB.Set(new AreaEditorPendingRemovals
            {
                AreaIds = _pendingRemovals.ToList(),
                LinkKeys = _pendingLinkRemovals.ToList()
            });
        }

        // Adds the removals the stored record lists to the ones begun since the server started.
        // Throws when the database cannot be read.
        private static void ReadPendingRemovals()
        {
            var record = _removalRecordReadOverride != null
                ? _removalRecordReadOverride()
                : DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId);
            foreach (var id in record?.AreaIds ?? new List<string>())
                _pendingRemovals.Add(id);
            var linkKeys = (record?.LinkKeys ?? new List<string>()).Where(key => _pendingLinkRemovals.Add(key)).ToList();
            _pendingRemovalsRead = true;

            // Link removals an earlier run began are finished by whoever reads the record first.
            foreach (var key in linkKeys)
                ResumeLinkRemoval(key);
        }

        /// <summary>
        /// Replaces the read of the stored record of removals and makes this run read the record afresh.
        /// Intended solely for the in-engine test harness, which uses it to stand in for a database that
        /// does not answer when the server starts. Pass null to restore the real read.
        /// Always restore in a finally block.
        /// </summary>
        public static void SetRemovalRecordReadOverride(Func<AreaEditorPendingRemovals> read)
        {
            _removalRecordReadOverride = read;
            _pendingRemovalsRead = false;
        }

        /// <summary>
        /// Finishes the removals the record of pending removals lists: what a delete leaves behind when the
        /// database fails part way and the server stops before a retry succeeds. The record is read by its
        /// Id, so this finds an area even when the database's search index no longer lists its records.
        /// Runs when the server starts. A record that cannot be read is read again every half minute
        /// until it can, and is not written before then.
        /// </summary>
        /// <returns>How many removals were left to finish.</returns>
        public static int ResumeRemovals()
        {
            return ResumeRemovals(1);
        }

        private static int ResumeRemovals(int attempt)
        {
            var retry = false;
            try
            {
                ReadPendingRemovals();
            }
            catch (Exception ex)
            {
                if (attempt == 1 || attempt % StorageRetriesPerReport == 0)
                    Log.Write(LogGroup.Error, $"The record of custom areas being removed could not be read (try {attempt}); still trying. {ex}", true);
                retry = true;
            }

            var pending = _pendingRemovals.ToList();
            foreach (var id in pending)
            {
                // An area the record lists may have been loaded before the record could be read.
                // Whoever is inside leaves the way an unload sends them, through its first link, so the
                // listing is read before it is removed; while it cannot be read the area stays loaded.
                var session = GetSessionById(id);
                if (session != null)
                {
                    Location exit;
                    try
                    {
                        // Read by Id: an area that is being removed is hidden from the usual lookup.
                        exit = GetFirstLinkExit(DB.Get<AreaEditorSavedArea>(id));
                    }
                    catch (Exception ex)
                    {
                        if (attempt == 1 || attempt % StorageRetriesPerReport == 0)
                            ReportStorageProblem(id, $"Its way out could not be read before it is removed (try {attempt}); still trying. {ex}");
                        retry = true;
                        continue;
                    }

                    UnloadSession(session, exit);
                    PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
                }

                if (!_removalRetries.Contains(id)) FinishRemoval(id, 1);
            }

            if (_startupAreasWaiting && _pendingRemovalsRead)
            {
                _startupAreasWaiting = false;
                RemoveUnlistedContents();
                LoadStartupAreas();
            }

            if (retry) RunLater(StorageRetrySeconds, () => ResumeRemovals(attempt + 1));
            return pending.Count;
        }

        /// <summary>
        /// Removes stored contents that no listing points at: what a new area leaves behind when its listing
        /// could not be written and its removal could not be recorded either. A listing is only ever removed
        /// by a recorded removal, so contents without one belong to no area a DM still has.
        /// Each is written to the record of removals before it is removed, so a removal the database
        /// interrupts is finished by the retries or at the next start, even when the search that found
        /// the contents no longer lists them.
        /// Runs when the server starts, once the record of removals has been read.
        /// </summary>
        /// <returns>How many contents records were found without a listing.</returns>
        public static int RemoveUnlistedContents()
        {
            return RemoveUnlistedContents(1);
        }

        private static int RemoveUnlistedContents(int attempt)
        {
            // The record is never written before it has been read, and nothing is removed unrecorded.
            if (!_pendingRemovalsRead) return 0;

            var found = 0;
            try
            {
                // Every page is read before anything is removed, so no removal shifts a later page.
                var contentsIds = AreaEditorStorage.ReadAllIds(
                    offset => DB.SearchIds(new DBQuery<AreaEditorSavedAreaData>().AddPaging(ContentsPageSize, offset)).ToList(),
                    ContentsPageSize);
                var unlisted = AreaEditorStorage.FindUnlisted(contentsIds,
                    AreaEditorSavedAreaData.AreaIdOf, areaId => DB.Exists<AreaEditorSavedArea>(areaId));
                foreach (var contentsId in unlisted)
                {
                    // A removal the record already lists is being finished as it is.
                    var areaId = AreaEditorSavedAreaData.AreaIdOf(contentsId);
                    if (!_pendingRemovals.Add(areaId)) continue;

                    found++;
                    Log.Write(LogGroup.Error, $"Custom area {areaId}: removing stored contents that no listing pointed at.", true);
                    FinishRemoval(areaId, 1);
                }
            }
            catch (Exception ex)
            {
                // What was found before the search failed is being removed; the rest is looked for again.
                Log.Write(LogGroup.Error, $"Custom area contents without a listing could not be looked for (try {attempt}); still trying. {ex}", true);
                RunLater(StorageRetrySeconds, () => RemoveUnlistedContents(attempt + 1));
            }

            return found;
        }

        // Runs an action later on the module, so it still runs when the DM whose click started it has left.
        private static void RunLater(float seconds, Action action)
        {
            AssignCommand(GetModule(), () => DelayCommand(seconds, action));
        }

        private static void ReportStorageProblem(string id, string problem)
        {
            Log.Write(LogGroup.Error, $"Custom area {id}: {problem}", true);
        }

        private static string LoadSaved(AreaEditorSavedArea saved, out AreaEditorSession session)
        {
            return LoadSaved(saved, () => DB.Get<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(saved.Id)), out session);
        }

        // The startup load reads the contents itself, so that a failed read can be told from a failed build.
        private static string LoadSaved(AreaEditorSavedArea saved, Func<AreaEditorSavedAreaData> readContents,
            out AreaEditorSession session)
        {
            session = GetSessionById(saved.Id);
            if (session != null) return string.Empty;

            var removal = CheckNotBeingRemoved(saved.Id);
            if (!string.IsNullOrEmpty(removal)) return removal;

            if (_closingAreas.ContainsKey(saved.Id)) return "That area is still closing. Try again in a moment.";
            if (LoadedAreaCount >= AreaEditorLimits.MaxLoadedAreas)
                return $"{AreaEditorLimits.MaxLoadedAreas} custom areas are loaded already. Unload one first.";

            var data = readContents();
            var json = ReadStoredJson(data);
            if (string.IsNullOrEmpty(json)) return "The stored area is missing or damaged.";

            return LoadJson(saved, json, data.Settings, out session);
        }

        private static string LoadJson(AreaEditorSavedArea saved, string json, AreaEditorAreaSettings settings,
            out AreaEditorSession session)
        {
            session = null;
            var area = JsonToObject(JsonParse(json), GetStartingLocation());
            if (!GetIsObjectValid(area)) return "The engine could not build the area.";

            Area.RegisterEvents(area);
            SetName(area, saved.Name);
            SetTag(area, BuildTag(saved.Id));
            SetLocalString(area, AreaIdVariable, saved.Id);
            if (string.IsNullOrEmpty(GetLocalString(area, WeatherClimateVariable)))
                SetLocalString(area, WeatherClimateVariable, NoWeatherClimate);

            var tileset = GetTileset(GetTilesetResRef(area));
            session = new AreaEditorSession(saved.Id, area, saved.Name, tileset, ReadLiveGrid(area));
            _sessionsById[saved.Id] = session;
            _sessionsByArea[area] = session;

            if (settings != null) ApplySettingsToArea(area, settings);
            CreateLinkObjects(session, saved);
            return string.Empty;
        }

        private static string BuildStoredJson(AreaEditorSession session, string name, string tag)
        {
            var live = JsonDump(ObjectToJson(session.Area));
            // While a storm passes the live area shows the storm's sky and fog, not the area's own.
            return AreaEditorAreaJson.PrepareForSave(live, name, tag, LinkTagPrefix, Weather.MistTag,
                Weather.GetAreaLook(session.Area));
        }

        // A hosted event finds its arrival point in a custom area only while that area is loaded,
        // so the area can be neither unloaded nor deleted until the event arrives somewhere else.
        private static string CheckNoEventArrives(string id)
        {
            // An arrival point whose save was not confirmed counts too: the stored event may hold it.
            var hostedEvent = HostedEvents.GetPossibleArrivals()
                .FirstOrDefault(arrival => arrival.AreaKey == ArrivalKeyPrefix + id).Event;
            return hostedEvent == null
                ? string.Empty
                : $"The event '{hostedEvent.Name}' arrives here. Move its arrival point first.";
        }

        // Reads nothing from the database: the caller resolves the way out first.
        private static void UnloadSession(AreaEditorSession session, Location exit)
        {
            _sessionsById.Remove(session.Id);
            _sessionsByArea.Remove(session.Area);

            _closingAreas[session.Id] = session.Area;

            DestroyLinkObjects(session);
            CloseWhenEmpty(session.Id, session.Area, session.Name, exit, 0);
        }

        // The engine refuses to destroy an area while a player is still on their way out of it,
        // so everyone inside is sent out again on every try until the area is gone.
        private static void CloseWhenEmpty(string id, uint area, string name, Location exit, int attempt)
        {
            if (GetIsObjectValid(area) && !TryClose(area, name, exit, attempt))
            {
                RunLater(DestroyRetrySeconds, () => CloseWhenEmpty(id, area, name, exit, attempt + 1));
                return;
            }

            if (_closingAreas.TryGetValue(id, out var closing) && closing == area)
                _closingAreas.Remove(id);
        }

        // One try at emptying and destroying an area. Whatever goes wrong, it only answers "not yet",
        // so the caller always tries again and the area never stays half closed.
        private static bool TryClose(uint area, string name, Location exit, int attempt)
        {
            try
            {
                foreach (var occupant in GetOccupants(area))
                {
                    var destination = GetWayOut(occupant, exit, attempt);
                    AssignCommand(occupant, () =>
                    {
                        ClearAllActions(true);
                        JumpToLocation(destination);
                    });
                }

                var result = DestroyArea(area);
                if (result == 1) return true;

                if (attempt == DestroyWarnAttempts)
                    Log.Write(LogGroup.Error, $"Custom area '{name}' is still not destroyed (engine result {result}); still trying.", true);
            }
            catch (Exception ex)
            {
                // Usually the database: where a player goes is read from their record.
                if (attempt % DestroyWarnAttempts == 0)
                    Log.Write(LogGroup.Error, $"Custom area '{name}' could not be closed; still trying. {ex}", true);
            }

            return false;
        }

        // Players and DMs inside an area, as the creature each one controls.
        private static List<uint> GetOccupants(uint area)
        {
            var occupants = new List<uint>();
            for (var player = GetFirstPC(); GetIsObjectValid(player); player = GetNextPC())
            {
                var controlled = DMPresence.GetControlledCreature(player);
                if (GetArea(controlled) == area) occupants.Add(controlled);
                if (controlled != player && GetArea(player) == area) occupants.Add(player);
            }

            return occupants;
        }

        // Where someone inside a closing area is sent on this try: out through the area's first link,
        // then where they would go without one, then the module's start, which always takes them.
        private static Location GetWayOut(uint occupant, Location exit, int attempt)
        {
            switch (AreaEditorEvacuation.GetWayOut(attempt, TriesPerWayOut, GetIsObjectValid(GetAreaFromLocation(exit))))
            {
                case AreaEditorWayOut.LinkExit:
                    return exit;
                case AreaEditorWayOut.OwnLocation:
                    return GetFallbackLocation(occupant);
                default:
                    return GetStartingLocation();
            }
        }

        // Where someone goes when a custom area closes under them and it has no link to walk out through.
        private static Location GetFallbackLocation(uint creature)
        {
            if (GetIsPC(creature) && !GetIsDM(creature) && !GetIsDMPossessed(creature))
            {
                var dbPlayer = DB.Get<Player>(GetObjectUUID(creature));
                if (dbPlayer != null)
                {
                    var area = string.IsNullOrWhiteSpace(dbPlayer.LocationAreaResref)
                        ? OBJECT_INVALID
                        : Area.GetAreaByResref(dbPlayer.LocationAreaResref);
                    if (GetIsObjectValid(area))
                    {
                        return Location(area,
                            Vector3(dbPlayer.LocationX, dbPlayer.LocationY, dbPlayer.LocationZ),
                            dbPlayer.LocationOrientation);
                    }

                    return Death.GetRespawnLocation(dbPlayer);
                }
            }

            return GetStartingLocation();
        }

        private static AreaEditorGrid ReadLiveGrid(uint area)
        {
            var width = GetAreaSize(Dimension.Width, area);
            var height = GetAreaSize(Dimension.Height, area);
            var tiles = new AreaEditorTile[width * height];
            for (var row = 0; row < height; row++)
            {
                for (var col = 0; col < width; col++)
                {
                    var location = Location(area,
                        Vector3(col * AreaEditorTileMath.TileSize + 5f, row * AreaEditorTileMath.TileSize + 5f, 0f), 0f);
                    tiles[row * width + col] = new AreaEditorTile(GetTileID(location), GetTileOrientation(location),
                        GetTileHeight(location));
                }
            }

            return new AreaEditorGrid(width, height, tiles);
        }

        private static string GetTemplateJson()
        {
            if (!string.IsNullOrEmpty(_templateJson)) return _templateJson;

            var template = Area.GetAreaByResref(TemplateAreaResref);
            if (!GetIsObjectValid(template)) return string.Empty;

            _templateJson = JsonDump(ObjectToJson(template));
            return _templateJson;
        }

        // Names are plain text DMs pick from a list: non-empty, bounded, and unique so the list is unambiguous.
        private static string ValidateName(string name, string ownId, out string cleaned)
        {
            cleaned = (name ?? string.Empty).Trim();
            if (cleaned.Length == 0) return "Give the area a name.";
            if (cleaned.Length > AreaEditorLimits.MaxNameLength)
                return $"Area names are at most {AreaEditorLimits.MaxNameLength} characters.";
            if (!AreaEditorModuleFiles.CanEncode(cleaned)) return "Area names can only use characters the game can show.";

            var candidate = cleaned;
            if (GetSavedAreas().Any(area => area.Id != ownId &&
                                            string.Equals(area.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                return "Another custom area already has that name.";

            return string.Empty;
        }
    }
}
