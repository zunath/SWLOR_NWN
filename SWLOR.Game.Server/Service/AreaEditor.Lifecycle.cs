using System.Collections.Generic;
using System.Linq;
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

        // Contents left behind without a listing are removed again every half minute, for ten minutes.
        private const float LeftContentsRetrySeconds = 30f;
        private const int LeftContentsRetries = 20;

        // Unloaded areas the engine has not destroyed yet, by saved-area Id. They still count as loaded.
        private static readonly Dictionary<string, uint> _closingAreas = new();

        private static int LoadedAreaCount => _sessionsById.Count + _closingAreas.Count;

        /// <summary>
        /// Loads the saved areas marked "load when the server starts".
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void LoadBootAreas()
        {
            RemoveUnlistedContents();

            foreach (var saved in GetSavedAreas().Where(area => area.LoadAtBoot))
            {
                if (LoadedAreaCount >= AreaEditorLimits.MaxLoadedAreas) break;

                try
                {
                    var error = LoadSaved(saved, out _);
                    if (!string.IsNullOrEmpty(error))
                        Log.Write(LogGroup.Error, $"Custom area '{saved.Name}' ({saved.Id}) was not loaded at startup: {error}", true);
                }
                catch (Exception ex)
                {
                    Log.Write(LogGroup.Error, $"Custom area '{saved.Name}' ({saved.Id}) failed to load at startup. {ex}", true);
                }
            }
        }

        /// <summary>
        /// Every saved custom area, by name. Reads the listing records only, never the stored areas.
        /// </summary>
        public static List<AreaEditorSavedArea> GetSavedAreas()
        {
            var query = new DBQuery<AreaEditorSavedArea>()
                .OrderBy(nameof(AreaEditorSavedArea.Name))
                .AddPaging(AreaEditorLimits.MaxSavedAreas, 0);
            return DB.Search(query).ToList();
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
                RemoveStored(saved);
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

            var saved = DB.Get<AreaEditorSavedArea>(id);
            if (saved == null) return "That area no longer exists.";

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

            var saved = DB.Get<AreaEditorSavedArea>(session.Id);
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

            var saved = DB.Get<AreaEditorSavedArea>(id);
            if (saved == null) return "That area no longer exists.";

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
            DB.Set(saved);

            if (session != null)
            {
                session.Name = newName;
                SetName(session.Area, newName);
                // The stored area carries its own name; it is rewritten at the next save.
                session.IsDirty = true;
                NoteChange(dm, session);
            }

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} renamed custom area '{oldName}' ({id}) to '{newName}'.");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Sets whether a saved area loads when the server starts.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string SetLoadAtBoot(uint dm, string id, bool loadAtBoot)
        {
            if (!IsAuthorized(dm)) return "Only DMs can change areas.";

            var saved = DB.Get<AreaEditorSavedArea>(id);
            if (saved == null) return "That area no longer exists.";

            if (loadAtBoot && !saved.LoadAtBoot &&
                GetSavedAreas().Count(area => area.LoadAtBoot) >= AreaEditorLimits.MaxLoadedAreas)
                return $"{AreaEditorLimits.MaxLoadedAreas} areas load at startup already.";

            saved.LoadAtBoot = loadAtBoot;
            DB.Set(saved);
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

            UnloadSession(session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} unloaded custom area '{session.Name}' ({session.Id}).");
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, AreaListChanged = true });
            return string.Empty;
        }

        /// <summary>
        /// Deletes a saved custom area for good, unloading it first when it is loaded.
        /// An area a hosted event sends players to is not deleted until the event has another arrival point.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Delete(uint dm, string id)
        {
            if (!IsAuthorized(dm)) return "Only DMs can delete areas.";

            var saved = DB.Get<AreaEditorSavedArea>(id);
            if (saved == null)
            {
                // An earlier delete may have removed the listing and failed on the contents: finish it.
                RemoveLeftContents(id, 1);
                return "That area no longer exists.";
            }

            var arrival = CheckNoEventArrives(id);
            if (!string.IsNullOrEmpty(arrival)) return arrival;

            var session = GetSessionById(id);
            if (session != null)
            {
                var busy = CheckCanEdit(dm, session);
                if (!string.IsNullOrEmpty(busy)) return busy;

                UnloadSession(session);
            }

            var withdrawal = RemoveStored(saved);
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, AreaListChanged = true });
            if (withdrawal == AreaEditorWithdrawal.ListingKept)
                return "The database could not remove the area. Try deleting it again.";

            // Contents left without a listing are the server's to remove: to the DM the area is gone.
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} deleted custom area '{saved.Name}' ({id}).");
            return string.Empty;
        }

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
                () => RemoveStored(saved),
                problem => ReportStorageProblem(saved.Id, problem));

            if (result == AreaEditorPublishResult.Stored) return string.Empty;
            if (result == AreaEditorPublishResult.NotStored) return StoreFailedMessage;
            if (!isNew) return SaveUnconfirmedMessage;

            // The new area may be stored whole, so the list of areas shows whether it is.
            PublishRefresh(new AreaEditorRefreshEvent { AreaId = saved.Id, AreaListChanged = true });
            return NewAreaUnconfirmedMessage;
        }

        private static AreaEditorWithdrawal RemoveStored(AreaEditorSavedArea saved)
        {
            var id = saved.Id;
            var contentsId = AreaEditorSavedAreaData.IdFor(id);
            var withdrawal = AreaEditorStorage.Withdraw(
                () => DB.Delete<AreaEditorSavedArea>(id),
                () => DB.Delete<AreaEditorSavedAreaData>(contentsId),
                // A listing is only ever written for contents that exist.
                () => { if (DB.Exists<AreaEditorSavedAreaData>(contentsId)) DB.Set(saved); },
                problem => ReportStorageProblem(id, problem));

            // Anything short of a clean removal may leave contents no listing points at. The check
            // touches nothing while the listing is still there.
            if (withdrawal != AreaEditorWithdrawal.Removed)
                RunLater(LeftContentsRetrySeconds, () => RemoveLeftContents(id, 1));
            return withdrawal;
        }

        // Contents whose listing is gone are invisible to DMs, so no DM can remove them. The server tries
        // again until they are gone; what is still there when it stops is removed at the next start.
        private static void RemoveLeftContents(string id, int attempt)
        {
            try
            {
                var contentsId = AreaEditorSavedAreaData.IdFor(id);
                if (!DB.Exists<AreaEditorSavedArea>(id) && DB.Exists<AreaEditorSavedAreaData>(contentsId))
                    DB.Delete<AreaEditorSavedAreaData>(contentsId);
                return;
            }
            catch (Exception ex)
            {
                if (attempt >= LeftContentsRetries)
                {
                    ReportStorageProblem(id, $"The area's contents are still stored after {attempt} tries. They are removed when the server next starts. {ex}");
                    return;
                }
            }

            RunLater(LeftContentsRetrySeconds, () => RemoveLeftContents(id, attempt + 1));
        }

        /// <summary>
        /// Removes stored contents that no listing points at: what a delete leaves behind when the database
        /// fails after the listing is gone and the retries that follow never succeed. Runs when the server starts.
        /// </summary>
        /// <returns>How many contents records were removed.</returns>
        public static int RemoveUnlistedContents()
        {
            var removed = 0;
            try
            {
                var query = new DBQuery<AreaEditorSavedAreaData>().AddPaging(AreaEditorLimits.MaxSavedAreas * 2, 0);
                var unlisted = AreaEditorStorage.FindUnlisted(DB.SearchIds(query).ToList(),
                    AreaEditorSavedAreaData.AreaIdOf, areaId => DB.Exists<AreaEditorSavedArea>(areaId));
                foreach (var contentsId in unlisted)
                {
                    DB.Delete<AreaEditorSavedAreaData>(contentsId);
                    removed++;
                    Log.Write(LogGroup.Error, $"Custom area {AreaEditorSavedAreaData.AreaIdOf(contentsId)}: removed stored contents that no listing pointed at.", true);
                }
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Custom area contents without a listing could not be removed. {ex}", true);
            }

            return removed;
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
            session = GetSessionById(saved.Id);
            if (session != null) return string.Empty;

            if (_closingAreas.ContainsKey(saved.Id)) return "That area is still closing. Try again in a moment.";
            if (LoadedAreaCount >= AreaEditorLimits.MaxLoadedAreas)
                return $"{AreaEditorLimits.MaxLoadedAreas} custom areas are loaded already. Unload one first.";

            var data = DB.Get<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(saved.Id));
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
            return AreaEditorAreaJson.PrepareForSave(live, name, tag, LinkTagPrefix, Weather.MistTag);
        }

        // A hosted event finds its arrival point in a custom area only while that area is loaded,
        // so the area can be neither unloaded nor deleted until the event arrives somewhere else.
        private static string CheckNoEventArrives(string id)
        {
            var hostedEvent = HostedEvents.GetEvents()
                .FirstOrDefault(candidate => candidate.ArrivalAreaResref == ArrivalKeyPrefix + id);
            return hostedEvent == null
                ? string.Empty
                : $"The event '{hostedEvent.Name}' arrives here. Move its arrival point first.";
        }

        private static void UnloadSession(AreaEditorSession session)
        {
            // Read before anything changes: if the database cannot be reached, the area stays loaded
            // and the unload can be tried again.
            var exit = GetFirstLinkExit(DB.Get<AreaEditorSavedArea>(session.Id));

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
                    var destination = GetIsObjectValid(GetAreaFromLocation(exit)) ? exit : GetFallbackLocation(occupant);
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

            var candidate = cleaned;
            if (GetSavedAreas().Any(area => area.Id != ownId &&
                                            string.Equals(area.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                return "Another custom area already has that name.";

            return string.Empty;
        }
    }
}
