using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The in-game Area Editor against the real engine: custom areas are built, edited, stored and rebuilt.
    /// A plain creature stands in for the DM, with the editor's authorization check forced on, because
    /// the harness has no logged-in DM. The DM login path is covered by the live client run.
    /// </summary>
    public static class AreaEditorEngineTests
    {
        private const string ActorResref = "civilian";
        private const string MarkerResref = "plc_invisobj";
        private const string MarkerTag = "aet_marker";

        // What a link end's walk-on script last saw, so a test can tell the engine raises it.
        private static uint _lastLinkEntrant = OBJECT_INVALID;
        private static uint _lastLinkEntered = OBJECT_INVALID;
        private static uint _lastLinkLeaver = OBJECT_INVALID;

        [NWNEventHandler(ScriptName.OnAreaEditorLinkEnter)]
        public static void NoteLinkEntered()
        {
            _lastLinkEntrant = GetEnteringObject();
            _lastLinkEntered = OBJECT_SELF;
        }

        [NWNEventHandler(ScriptName.OnAreaEditorLinkExit)]
        public static void NoteLinkLeft()
        {
            _lastLinkLeaver = GetExitingObject();
        }

        [EngineTest("Area editor: a custom area is created, edited, saved and loaded back", Category = "AreaEditor", TimeoutSeconds = 180f)]
        public static async Task CreateEditSaveLoad(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            try
            {
                var clock = Stopwatch.StartNew();
                var tilesets = AreaEditor.GetTilesets();
                ctx.Log($"Area editor catalog: {tilesets.Count} tilesets read in {clock.ElapsedMilliseconds} ms.");
                ctx.Assert(tilesets.Count > 0, "the module offers at least one usable tileset");

                // Every installed tileset is offered, so the ones the module's own areas use are all among them.
                var offered = new HashSet<string>(tilesets.Select(candidate => candidate.ResRef), StringComparer.OrdinalIgnoreCase);
                var inUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
                {
                    var resref = GetTilesetResRef(area);
                    if (!string.IsNullOrWhiteSpace(resref)) inUse.Add(resref);
                }
                var missing = inUse.Where(resref => !offered.Contains(resref)).OrderBy(resref => resref).ToList();
                ctx.Log($"Area editor catalog: module areas use {inUse.Count} tilesets; {tilesets.Count - inUse.Count(offered.Contains)} more are offered.");
                ctx.Assert(missing.Count == 0, $"every tileset a module area uses is offered (missing: {string.Join(", ", missing)})");
                // Sea Ships is a base game tileset no module area uses.
                ctx.Assert(offered.Contains("tss13"), "a base game tileset no module area uses is offered too");

                var tileset = tilesets.OrderByDescending(candidate => candidate.Terrains.Count).First();
                ctx.Assert(tileset.Terrains.Count > 0, $"tileset {tileset.ResRef} lists its terrains");

                var name = UniqueName("Round Trip");
                var error = AreaEditor.Create(dm, name, tileset.ResRef, 8, 6, tileset.Terrains[0], out var session);
                ctx.AssertEqual(string.Empty, error, "creating an area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                ctx.Assert(GetIsObjectValid(session.Area) && AreaEditor.IsCustomArea(session.Area), "the new area is loaded and known as a custom area");
                ctx.AssertEqual(8, session.Grid.Width, "width");
                ctx.AssertEqual(6, session.Grid.Height, "height");
                ctx.AssertEqual(tileset.ResRef, GetTilesetResRef(session.Area).ToLowerInvariant(), "tileset of the live area");
                ctx.AssertEqual(name, GetName(session.Area), "name of the live area");
                ctx.AssertEqual(id, GetLocalString(session.Area, AreaEditor.AreaIdVariable), "the area carries its saved-area Id");
                ctx.Assert(!string.IsNullOrEmpty(GetEventScript(session.Area, EventScript.Area_OnEnter)), "the area runs the server's area events");
                ctx.Assert(LiveMatchesGrid(session), "the grid mirror matches the live tiles after create");
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.Create(dm, name, tileset.ResRef, 4, 4, tileset.Terrains[0], out _)),
                    "a second area with the same name is refused");
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.Create(dm, UniqueName("Too Big"), tileset.ResRef, 33, 4, tileset.Terrains[0], out _)),
                    "an area wider than the limit is refused");

                // Only a change makes a DM the area's editor. Creating the area, reading it, a refused
                // tool and putting the paint cursor up all leave it free for whoever changes it first.
                var state = AreaEditor.GetToolState(dm);
                var painter = CreateObject(ObjectType.Creature, ActorResref, Location(session.Area, new Vector3(35f, 35f, 0f), 0f));
                ctx.Assert(GetIsObjectValid(painter) && GetArea(painter) == session.Area, "a DM stands in the custom area");
                ctx.Assert(session.EditorCDKey == null, "a new area has no editor");
                state.Clipboard = null;
                state.Tool = AreaEditorTool.Paste;
                ctx.AssertEqual("Copy some tiles first.", AreaEditor.UseTool(dm, session, 35f, 25f), "pasting with nothing copied");
                state.Tool = AreaEditorTool.Pick;
                AreaEditor.UseTool(dm, session, 35f, 25f);
                ctx.AssertEqual("Nothing to undo.", AreaEditor.Undo(dm, session), "undo with nothing to take back");
                ctx.AssertEqual(string.Empty, AreaEditor.StartGroundPainting(painter), "putting the paint cursor up");
                ctx.AssertEqual(string.Empty, AreaEditor.CheckCanEdit(dm, session), "asking whether the area can be edited");
                ctx.Assert(session.EditorCDKey == null && session.LastEditUtc == DateTime.MinValue,
                    "a refused tool, Pick, an empty undo, the paint cursor and asking do not take the area");

                // Paint until one terrain changes tiles; which terrains may sit on the fill varies by tileset.
                var original = session.Grid.ToArray();
                state.Tool = AreaEditorTool.Terrain;
                state.Brush = AreaEditorBrush.Tile;
                var messages = new List<string>();
                foreach (var terrain in tileset.Terrains.Skip(1))
                {
                    state.Terrain = terrain;
                    messages.Add($"{terrain}: '{AreaEditor.UseTool(dm, session, 35f, 25f)}'");
                    if (session.History.CanUndo) break;
                }

                if (!session.History.CanUndo)
                {
                    // A single-terrain tileset: place another tile instead.
                    var entry = tileset.Entries.FirstOrDefault(candidate =>
                        candidate.Kind == AreaEditorPaletteKind.Tile && candidate.TileIds.Count == 1 &&
                        candidate.TileIds[0] != original[0].TileId);
                    ctx.Assert(entry != null, $"tileset {tileset.ResRef} has a tile to place ({string.Join("; ", messages)})");
                    state.Tool = AreaEditorTool.Tile;
                    state.Entry = entry;
                    messages.Add($"tile {entry.Label}: '{AreaEditor.UseTool(dm, session, 35f, 25f)}'");
                }

                ctx.Assert(session.History.CanUndo && session.IsDirty, $"a tool changed the area ({string.Join("; ", messages)})");
                ctx.Assert(session.EditorCDKey != null && session.LastEditUtc > DateTime.MinValue, "the first change makes the DM the area's editor");
                var edited = session.Grid.ToArray();
                ctx.Assert(!edited.SequenceEqual(original), "the grid mirror changed");
                await ctx.WaitFrameAsync();
                ctx.Assert(LiveMatchesGrid(session), "the live tiles follow the edit");

                ctx.AssertEqual(string.Empty, AreaEditor.Undo(dm, session), "undo");
                await ctx.WaitFrameAsync();
                ctx.Assert(session.Grid.ToArray().SequenceEqual(original) && LiveMatchesGrid(session), "undo restores the tiles, live and mirrored");
                ctx.AssertEqual(string.Empty, AreaEditor.Redo(dm, session), "redo");
                await ctx.WaitFrameAsync();
                ctx.Assert(session.Grid.ToArray().SequenceEqual(edited) && LiveMatchesGrid(session), "redo reapplies the tiles, live and mirrored");

                // Only a change keeps the editor's hold on the area alive: reading tiles, a refused tool,
                // the paint cursor and asking again do not.
                var lastChange = session.LastEditUtc;
                state.Tool = AreaEditorTool.Pick;
                AreaEditor.UseTool(dm, session, 35f, 25f);
                state.Tool = AreaEditorTool.Copy;
                AreaEditor.UseTool(dm, session, 35f, 25f);
                state.Clipboard = null;
                state.Tool = AreaEditorTool.Paste;
                ctx.AssertEqual("Copy some tiles first.", AreaEditor.UseTool(dm, session, 35f, 25f), "pasting with nothing copied, as the editor");
                ctx.AssertEqual(string.Empty, AreaEditor.StartGroundPainting(painter), "putting the paint cursor up, as the editor");
                ctx.AssertEqual(string.Empty, AreaEditor.CheckCanEdit(dm, session), "the editor may go on editing");
                ctx.Assert(session.LastEditUtc == lastChange, "Pick, Copy, a refused Paste, the paint cursor and asking do not renew the editor's hold");
                DestroyObject(painter);

                var marker = CreateObject(ObjectType.Placeable, MarkerResref, Location(session.Area, new Vector3(15f, 15f, 0f), 0f), false, MarkerTag);
                ctx.Assert(GetIsObjectValid(marker), "a placeable is placed in the custom area");
                var mist = CreateObject(ObjectType.Placeable, MarkerResref, Location(session.Area, new Vector3(45f, 15f, 0f), 0f), false,
                    SWLOR.Game.Server.Service.Weather.MistTag);
                ctx.Assert(GetIsObjectValid(mist), "a placeable tagged as weather mist stands in the custom area");
                var visitor = CreateObject(ObjectType.Creature, ActorResref, Location(session.Area, new Vector3(25f, 15f, 0f), 0f));
                ctx.Assert(GetIsObjectValid(visitor) && GetArea(visitor) == session.Area, "a creature stands in the custom area");

                ctx.AssertEqual(string.Empty, AreaEditor.Save(dm, session), "save");
                ctx.Assert(!session.IsDirty, "a saved area has no unsaved changes");
                var stored = AreaEditor.GetStoredJson(id);
                var counts = AreaEditorAreaJson.CountObjects(stored);
                ctx.AssertEqual(0, counts["Creature List"], "creatures in the stored area");
                ctx.AssertEqual(1, counts["Placeable List"], "placeables in the stored area (weather mist is not stored)");
                ctx.Assert(AreaEditorAreaJson.ReadGrid(stored).ToArray().SequenceEqual(edited), "the stored tiles are the edited tiles");
                var listing = AreaEditor.GetSavedAreas().FirstOrDefault(area => area.Id == id);
                ctx.Assert(listing != null && listing.Name == name && listing.Width == 8 && listing.Height == 6, "the saved-area list shows the area");

                var oldArea = session.Area;
                ctx.AssertEqual(string.Empty, AreaEditor.Unload(dm, session), "unload");
                ctx.Assert(AreaEditor.GetSessionById(id) == null, "an unloaded area has no session");
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(oldArea), 30f, "the unloaded area is destroyed");

                ctx.AssertEqual(string.Empty, AreaEditor.Load(dm, id, out var reloaded), "load");
                await ctx.WaitFrameAsync();
                ctx.Assert(reloaded.Area != oldArea && AreaEditor.IsCustomArea(reloaded.Area), "load builds a new live area");
                ctx.Assert(reloaded.Grid.ToArray().SequenceEqual(edited) && LiveMatchesGrid(reloaded), "the loaded tiles are the saved tiles");
                ctx.AssertEqual(1, CountByTag(reloaded.Area, MarkerTag), "the placeable comes back once");
                ctx.AssertEqual(0, CountByType(reloaded.Area, ObjectType.Creature), "no creature comes back");
                ctx.AssertEqual(name, GetName(reloaded.Area), "name after load");
                ctx.Assert(!reloaded.IsDirty && !reloaded.History.CanUndo, "a loaded area starts clean");
                ctx.AssertEqual(string.Empty, AreaEditor.Load(dm, id, out var again), "loading a loaded area");
                ctx.Assert(ReferenceEquals(again, reloaded), "loading a loaded area returns the same live area");

                var renamed = UniqueName("Renamed");
                ctx.AssertEqual(string.Empty, AreaEditor.Rename(dm, id, renamed), "rename");
                ctx.AssertEqual(renamed, GetName(reloaded.Area), "the live area takes the new name");
                ctx.AssertEqual(renamed, DB.Get<AreaEditorSavedArea>(id).Name, "the saved area takes the new name");

                var arrivalKey = AreaEditor.GetArrivalKey(reloaded.Area);
                ctx.Assert(AreaEditor.TryResolveArrivalKey(arrivalKey, out var resolved) && resolved == reloaded.Area,
                    "a hosted event can arrive in the custom area");

                var liveArea = reloaded.Area;
                ctx.AssertEqual(string.Empty, AreaEditor.Delete(dm, id), "delete");
                ctx.Assert(!DB.Exists<AreaEditorSavedArea>(id) && !DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)), "delete removes both stored records");
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(liveArea), 30f, "the deleted area is destroyed");
                id = null;
            }
            finally
            {
                CleanUp(dm, id);
            }
        }

        [EngineTest("Area editor: settings apply, read back and survive a save and load", Category = "AreaEditor", TimeoutSeconds = 180f)]
        public static async Task SettingsSurviveSaveAndLoad(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            try
            {
                var tileset = AreaEditor.GetTilesets().First();
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Settings"), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                var skyboxes = AreaEditor.GetSkyboxes();
                var music = AreaEditor.GetMusicTracks();
                var ambient = AreaEditor.GetAmbientSounds();
                ctx.Assert(skyboxes.Count > 1 && music.Count > 3 && ambient.Count > 2,
                    $"the pickers have choices (skyboxes {skyboxes.Count}, music {music.Count}, ambient {ambient.Count})");
                ctx.Assert(AreaEditor.GetClimates().Count > 1, "the climate picker lists planets");

                var wanted = new AreaEditorAreaSettings
                {
                    DayNightCycle = 2,
                    SunAmbientColor = 0x112233,
                    SunDiffuseColor = 0x445566,
                    MoonAmbientColor = 0x0A1B2C,
                    MoonDiffuseColor = 0x3D4E5F,
                    SunFogColor = 0x203040,
                    MoonFogColor = 0x506070,
                    SunFogAmount = 40,
                    MoonFogAmount = 55,
                    Skybox = skyboxes[1].Id,
                    Weather = 1,
                    WindPower = 2,
                    MusicDay = music[1].Id,
                    MusicNight = music[2].Id,
                    MusicBattle = music[3].Id,
                    AmbientDay = ambient[1].Id,
                    AmbientNight = ambient[2].Id,
                    AmbientDayVolume = 60,
                    AmbientNightVolume = 70,
                    PvP = 2,
                    NoRest = true,
                    Climate = "None"
                };

                ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, wanted), "applying settings");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(string.Empty, Differences(wanted, AreaEditor.ReadSettings(session)), "settings read back from the live area");
                ctx.Assert(session.IsDirty, "changed settings count as unsaved changes");

                ctx.AssertEqual(string.Empty, AreaEditor.Save(dm, session), "save");

                // Settings the area already has are not an edit: no unsaved work, and no hold on the area.
                var heldSince = session.LastEditUtc;
                session.EditorCDKey = null;
                ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, AreaEditor.ReadSettings(session), out var changed),
                    "applying the settings the area already has");
                ctx.Assert(!changed && !session.IsDirty, "unchanged settings are not unsaved changes");
                ctx.Assert(session.EditorCDKey == null && session.LastEditUtc == heldSince, "unchanged settings do not make the DM the area's editor");

                // No storm covers this area, so the stored sky and fog are the engine's own values:
                // the colours the editor writes must be in the engine's byte order.
                var liveJson = JsonDump(ObjectToJson(session.Area));
                var storedJson = AreaEditor.GetStoredJson(id);
                foreach (var (inGit, field) in LookFields)
                {
                    ctx.AssertEqual(ReadLookField(liveJson, inGit, field), ReadLookField(storedJson, inGit, field),
                        $"stored {(inGit ? "live" : "area")} {field} when no storm covers the area");
                }

                ctx.AssertEqual(AreaEditorAreaJson.ToStoredColor(wanted.SunFogColor), ReadLookField(storedJson, true, "SunFogColor"), "the stored day fog colour");
                ctx.AssertEqual((long)wanted.Skybox, ReadLookField(storedJson, true, "SkyBox"), "the stored sky");

                var oldArea = session.Area;
                ctx.AssertEqual(string.Empty, AreaEditor.Unload(dm, session), "unload");
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(oldArea), 30f, "the unloaded area is destroyed");
                ctx.AssertEqual(string.Empty, AreaEditor.Load(dm, id, out var reloaded), "load");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(string.Empty, Differences(wanted, AreaEditor.ReadSettings(reloaded)), "settings after a save and load");
            }
            finally
            {
                CleanUp(dm, id);
            }
        }

        [EngineTest("Area editor: doors, sounds and links are stored once and rebuilt at load", Category = "AreaEditor", TimeoutSeconds = 240f)]
        public static async Task DoorsSoundsAndLinks(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            try
            {
                var tileset = AreaEditor.GetTilesets().First();
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Objects"), tileset.ResRef, 8, 8, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                var doors = AreaEditor.GetDoorBlueprints();
                var sounds = AreaEditor.GetSoundBlueprints();
                ctx.Assert(doors.Count > 0 && sounds.Count > 0, $"the door and sound lists have entries (doors {doors.Count}, sounds {sounds.Count})");

                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.PlaceDoor(dm, session, doors[0].Resref)), "a door cannot be placed from outside the area");
                await MoveTo(ctx, dm, session.Area, 35f, 35f);

                ctx.AssertEqual(string.Empty, AreaEditor.PlaceDoor(dm, session, doors[0].Resref), "placing a door");
                ctx.AssertEqual(string.Empty, AreaEditor.PlaceSound(dm, session, sounds[0].Resref), "placing a sound");
                ctx.AssertEqual((1, 1), AreaEditor.CountDoorsAndSounds(session), "doors and sounds after placing one of each");
                ctx.AssertEqual("Sound removed.", AreaEditor.RemoveNearestSound(dm, session), "removing the nearest sound");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual((1, 0), AreaEditor.CountDoorsAndSounds(session), "doors and sounds after removing the sound");
                ctx.AssertEqual(string.Empty, AreaEditor.PlaceSound(dm, session, sounds[0].Resref), "placing a sound again");
                ctx.AssertEqual("Door removed.", AreaEditor.RemoveNearestDoor(dm, session), "removing the nearest door");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual((0, 1), AreaEditor.CountDoorsAndSounds(session), "doors and sounds after removing the door");
                ctx.AssertEqual("No door is within 10 metres of you.", AreaEditor.RemoveNearestDoor(dm, session), "removing a door when none is left");
                ctx.AssertEqual(string.Empty, AreaEditor.PlaceDoor(dm, session, doors[0].Resref), "placing a door again");

                // A link: mark a spot in a regular area, then link it from inside the custom area.
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.MarkLinkOutside(dm)), "the outside end cannot be marked inside a custom area");
                var (outside, outsidePosition) = FindRegularArea();
                ctx.Assert(GetIsObjectValid(outside), "the module has a regular area to link to");
                await MoveTo(ctx, dm, outside, outsidePosition.X, outsidePosition.Y);
                ctx.AssertEqual(string.Empty, AreaEditor.MarkLinkOutside(dm), "marking the outside end");
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.CreateLink(dm, session)), "the inside end cannot be set from outside the area");
                await MoveTo(ctx, dm, session.Area, 45f, 45f);
                var walker = ctx.SpawnCreature(ActorResref);
                SetAILevel(walker, AILevel.High);
                await MoveTo(ctx, walker, session.Area, 45.5f, 45.9f);
                _lastLinkEntrant = OBJECT_INVALID;
                _lastLinkLeaver = OBJECT_INVALID;
                ctx.AssertEqual(string.Empty, AreaEditor.CreateLink(dm, session), "creating the link");

                var links = AreaEditor.GetLinks(id);
                ctx.AssertEqual(1, links.Count, "links of the area");
                var tag = AreaEditor.LinkTagPrefix + links[0].Id;
                ctx.AssertEqual(4, session.LinkObjects.Count(linkObject => GetIsObjectValid(linkObject)), "a link is two waypoints and two transitions");
                ctx.AssertEqual(1, CountByTag(session.Area, tag + "_IN"), "inside waypoints");
                ctx.AssertEqual(1, CountByTag(outside, tag + "_OUT"), "outside waypoints");

                // Travel: each end sends a traveller to the other, and arriving never sends them straight back.
                var insideTrigger = GetObjectByTag(tag + "_IN_T");
                var outsideTrigger = GetObjectByTag(tag + "_OUT_T");
                ctx.Assert(GetIsObjectValid(insideTrigger) && GetIsObjectValid(outsideTrigger), "both link ends have a trigger");

                // Each end is a 3 m square centred on its spot, so someone walking over the spot from any side crosses it.
                var spot = new Vector3(links[0].InsideX, links[0].InsideY, links[0].InsideZ);
                var insideGeometry = ObjectPlugin.GetTriggerGeometry(insideTrigger);
                foreach (var (offsetX, offsetY) in new[] { (0f, 0f), (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
                {
                    ctx.Assert(ObjectPlugin.GetPositionIsInTrigger(insideTrigger, new Vector3(spot.X + offsetX, spot.Y + offsetY, spot.Z)),
                        $"the inside end covers its spot at offset ({offsetX}, {offsetY}); geometry {insideGeometry}");
                }

                foreach (var (offsetX, offsetY) in new[] { (2f, 0f), (-2f, 0f), (0f, 2f), (0f, -2f) })
                {
                    ctx.Assert(!ObjectPlugin.GetPositionIsInTrigger(insideTrigger, new Vector3(spot.X + offsetX, spot.Y + offsetY, spot.Z)),
                        $"the inside end stops short of offset ({offsetX}, {offsetY}); geometry {insideGeometry}");
                }

                // What the engine does with a creature standing on the spot when the end is made, which is why such a
                // creature is held: nothing at first, then the walk-on script at its first step, as if it had walked on.
                var linkArea = session.Area;
                var lane = spot.Y + 0.9f;
                await ctx.DelaySecondsAsync(1f);
                ctx.Assert(_lastLinkEntrant != walker, "a creature standing on a new link end is not seen walking on while it stands still");
                await Walk(ctx, walker, linkArea, spot.X - 0.5f, lane, spot.Z);
                ctx.Assert(_lastLinkEntrant == walker && _lastLinkEntered == insideTrigger,
                    "a creature standing on a new link end raises the walk-on script at its first step");
                await Walk(ctx, walker, linkArea, spot.X + 5f, lane, spot.Z);
                ctx.Assert(_lastLinkLeaver == walker, "walking off a link end raises its step-off script");

                // A creature that moves onto an end, by foot or by a jump, raises the walk-on script.

                _lastLinkEntrant = OBJECT_INVALID;
                AssignCommand(walker, () => { ClearAllActions(true); ActionMoveToLocation(Location(linkArea, new Vector3(spot.X - 5f, lane, spot.Z), 0f), true); });
                ctx.Assert(await SawLinkEntry(ctx, walker, insideTrigger, 10f), "walking onto a link end raises its walk-on script");

                await MoveTo(ctx, walker, linkArea, spot.X + 6f, lane);
                _lastLinkEntrant = OBJECT_INVALID;
                AssignCommand(walker, () => { ClearAllActions(true); JumpToLocation(Location(linkArea, new Vector3(spot.X, lane, spot.Z), 0f)); });
                ctx.Assert(await SawLinkEntry(ctx, walker, insideTrigger, 5f), "jumping onto a link end raises its walk-on script");
                DestroyObject(walker);

                ctx.AssertEqual(ScriptName.OnAreaEditorLinkClick, GetEventScript(outsideTrigger, EventScript.Trigger_OnClicked), "click script of a link end");
                ctx.AssertEqual(ScriptName.OnAreaEditorLinkExit, GetEventScript(outsideTrigger, EventScript.Trigger_OnObjectExit), "step-off script of a link end");
                ctx.Assert(!AreaEditor.UseLink(dm, insideTrigger, true), "the DM who made the link is not carried off by it");
                ctx.Assert(AreaEditor.UseLink(dm, insideTrigger, true), "walking onto the inside end sends a traveller out");
                await ctx.WaitUntilAsync(() => GetArea(dm) == outside, 15f, "the traveller arrives outside");

                ctx.Assert(AreaEditor.IsHeldAtLink(dm, outsideTrigger), "a traveller is kept on the end they arrive at");
                AreaEditor.ReleaseLinkHold(dm, outsideTrigger);
                ctx.Assert(!AreaEditor.IsHeldAtLink(dm, outsideTrigger), "stepping off the end frees the traveller");

                // The stand-in is a creature, so the area-arrival note a player gets on entering is made by hand.
                AreaEditor.MarkArrived(dm);
                ctx.Assert(!AreaEditor.UseLink(dm, outsideTrigger, true), "someone who has just entered the area is not carried off");
                ctx.Assert(AreaEditor.UseLink(dm, outsideTrigger, false), "clicking the outside end sends a traveller in");
                var linkedArea = session.Area;
                await ctx.WaitUntilAsync(() => GetArea(dm) == linkedArea, 15f, "the traveller arrives inside");
                ctx.Assert(!AreaEditor.UseLink(dm, insideTrigger, true), "appearing on the inside end does not send the traveller straight back");

                ctx.AssertEqual(string.Empty, AreaEditor.Save(dm, session), "save");
                var counts = AreaEditorAreaJson.CountObjects(AreaEditor.GetStoredJson(id));
                ctx.AssertEqual(1, counts["Door List"], "doors in the stored area");
                ctx.AssertEqual(1, counts["SoundList"], "sounds in the stored area");
                ctx.AssertEqual(0, counts["WaypointList"], "link waypoints are not stored");
                ctx.AssertEqual(0, counts["TriggerList"], "link transitions are not stored");

                await MoveTo(ctx, dm, ctx.Arena, GetPosition(dm).X, GetPosition(dm).Y, ctx.GetArenaLocation());
                var oldArea = session.Area;
                ctx.AssertEqual(string.Empty, AreaEditor.Unload(dm, session), "unload");
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(oldArea), 30f, "the unloaded area is destroyed");
                ctx.AssertEqual(0, CountByTag(outside, tag + "_OUT"), "unloading removes the outside end");

                ctx.AssertEqual(string.Empty, AreaEditor.Load(dm, id, out var reloaded), "load");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual((1, 1), AreaEditor.CountDoorsAndSounds(reloaded), "doors and sounds after a save and load");
                ctx.AssertEqual(4, reloaded.LinkObjects.Count(linkObject => GetIsObjectValid(linkObject)), "the link is rebuilt at load");
                ctx.AssertEqual(1, CountByTag(reloaded.Area, tag + "_IN"), "inside waypoints after load");
                ctx.AssertEqual(1, CountByTag(outside, tag + "_OUT"), "outside waypoints after load");

                ctx.AssertEqual(string.Empty, AreaEditor.RemoveLink(dm, id, links[0].Id), "removing the link");
                await ctx.WaitFrameAsync();
                ctx.AssertEqual(0, AreaEditor.GetLinks(id).Count, "links after removal");
                ctx.AssertEqual(0, CountByTag(outside, tag + "_OUT") + CountByTag(reloaded.Area, tag + "_IN"), "link waypoints after removal");
            }
            finally
            {
                CleanUp(dm, id);
            }
        }

        [EngineTest("Area editor: a saved area exports as module source files", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task ExportWritesModuleFiles(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            string folder = null;
            // A file name no other run uses: the folder removed afterwards is this run's own.
            var exportResref = "zz_ae" + Guid.NewGuid().ToString("N").Substring(0, 10);
            try
            {
                var tileset = AreaEditor.GetTilesets().First();
                var name = UniqueName("Export");
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, name, tileset.ResRef, 3, 5, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                // Objects, so the export has instances for its comment file to match.
                CreateObject(ObjectType.Placeable, MarkerResref, Location(session.Area, new Vector3(15f, 15f, 0f), 0f), false, MarkerTag);
                CreateObject(ObjectType.Waypoint, "nw_waypoint001", Location(session.Area, new Vector3(15f, 25f, 0f), 0f), false, MarkerTag);
                ctx.AssertEqual(string.Empty, AreaEditor.Save(dm, session), "save");

                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.Export(dm, id, "Bad Name!", out _)), "a file name with other characters is refused");
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.Export(dm, id, "area_template", out _)), "the file name of a module area is refused");

                ctx.AssertEqual(string.Empty, AreaEditor.Export(dm, id, exportResref, out folder), "export");
                foreach (var (extension, dataType) in new[] { ("are", "ARE "), ("git", "GIT "), ("gic", "GIC ") })
                {
                    var path = Path.Combine(folder, $"{exportResref}.{extension}.json");
                    ctx.Assert(File.Exists(path), $"{Path.GetFileName(path)} is written");
                    var file = JObject.Parse(File.ReadAllText(path));
                    ctx.AssertEqual(dataType, (string)file["__data_type"], $"data type of the {extension} file");
                    if (extension != "are") continue;

                    ctx.AssertEqual(3, (int)file["Width"]["value"], "exported width");
                    ctx.AssertEqual(5, (int)file["Height"]["value"], "exported height");
                    ctx.AssertEqual(exportResref, (string)file["ResRef"]["value"], "exported resref");
                    ctx.AssertEqual(15, ((JArray)file["Tile_List"]["value"]).Count, "exported tiles");
                }

                // Each comment row carries the struct Id of its instance, as the module's own files do.
                var git = JObject.Parse(File.ReadAllText(Path.Combine(folder, $"{exportResref}.git.json")));
                var gic = JObject.Parse(File.ReadAllText(Path.Combine(folder, $"{exportResref}.gic.json")));
                foreach (var (list, structId) in new[] { ("Placeable List", 9), ("WaypointList", 5) })
                {
                    var instances = (JArray)git[list]["value"];
                    var comments = (JArray)gic[list]["value"];
                    ctx.AssertEqual(1, instances.Count, $"exported rows of {list}");
                    ctx.AssertEqual(1, comments.Count, $"comment rows of {list}");
                    ctx.AssertEqual(structId, (int)instances[0]["__struct_id"], $"struct Id of a {list} instance");
                    ctx.AssertEqual(structId, (int)comments[0]["__struct_id"], $"struct Id of a {list} comment");
                }
            }
            finally
            {
                try
                {
                    if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) Directory.Delete(folder, true);
                }
                finally
                {
                    CleanUp(dm, id);
                }
            }
        }

        // The override answers every DM check in the game, so it is lifted even when the cleanup fails.
        private static void CleanUp(uint dm, string id)
        {
            try
            {
                DeleteLeftover(dm, id);
            }
            finally
            {
                AreaEditor.SetAuthorizationOverride(null);
            }
        }

        [EngineTest("Area editor: a changed climate shows at once", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task ClimateChangeAppliesAtOnce(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            try
            {
                var tileset = AreaEditor.GetTilesets().FirstOrDefault(candidate => !candidate.Definition.Interior);
                ctx.Assert(tileset != null, "the module offers an outdoor tileset");
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Climate"), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an outdoor area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                var area = session.Area;
                ctx.Assert(SWLOR.Game.Server.Service.Weather.GetWeather(area) == SWLOR.NWN.API.NWScript.Enum.Weather.Invalid,
                    "a new custom area follows no climate");

                // The weather service keeps an area's conditions until the next front. Each climate must
                // show as soon as it is applied, so the planets cannot all read the same heat.
                var heats = new Dictionary<string, int>();
                foreach (var climate in AreaEditor.GetClimates().Where(name => name != "None"))
                {
                    var settings = AreaEditor.ReadSettings(session);
                    settings.Climate = climate;
                    ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, settings), $"applying climate {climate}");
                    if (SWLOR.Game.Server.Service.Weather.GetWeather(area) != SWLOR.NWN.API.NWScript.Enum.Weather.Invalid)
                        heats[climate] = SWLOR.Game.Server.Service.Weather.GetHeatIndex(area);
                }

                ctx.Assert(heats.Values.Distinct().Count() > 1,
                    $"climates differ as soon as they are applied ({string.Join(", ", heats.Select(pair => $"{pair.Key} {pair.Value}"))})");

                var none = AreaEditor.ReadSettings(session);
                none.Climate = "None";
                ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, none), "applying no climate");
                ctx.Assert(SWLOR.Game.Server.Service.Weather.GetWeather(area) == SWLOR.NWN.API.NWScript.Enum.Weather.Invalid,
                    "an area with no climate has left the weather system");
                ctx.AssertEqual(0, GetLocalInt(area, "VAR_WH_INITIALIZED"), "the look to restore after a storm is forgotten with the climate");
            }
            finally
            {
                CleanUp(dm, id);
            }
        }

        [EngineTest("Area editor: sky and fog set in a weather area survive the next weather front", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task SkyAndFogSurviveWeather(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            try
            {
                var tileset = AreaEditor.GetTilesets().FirstOrDefault(candidate => !candidate.Definition.Interior);
                ctx.Assert(tileset != null, "the module offers an outdoor tileset");
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Sky"), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an outdoor area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                // Some climates are sheltered and keep an area out of the weather: take one that does not.
                var area = session.Area;
                foreach (var climate in AreaEditor.GetClimates().Where(name => name != "None"))
                {
                    var settings = AreaEditor.ReadSettings(session);
                    settings.Climate = climate;
                    ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, settings), $"applying climate {climate}");
                    if (GetLocalInt(area, "VAR_WH_INITIALIZED") == 1) break;
                }

                ctx.AssertEqual(1, GetLocalInt(area, "VAR_WH_INITIALIZED"), "the weather recorded the look of the area it now manages");

                // The DM changes the sky and fog and keeps the climate.
                var wanted = AreaEditor.ReadSettings(session);
                wanted.Skybox = AreaEditor.GetSkyboxes().First(skybox => skybox.Id > 0 && skybox.Id != wanted.Skybox).Id;
                wanted.SunFogAmount = 37;
                wanted.MoonFogAmount = 61;
                wanted.SunFogColor = 0x203040;
                wanted.MoonFogColor = 0x506070;
                ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, wanted), "applying a new sky and fog");

                // A new front works the area out again from the look the weather recorded.
                SWLOR.Game.Server.Service.Weather.ResetArea(area);
                ctx.AssertEqual(string.Empty, Differences(wanted, AreaEditor.ReadSettings(session)),
                    "the settings after the weather worked the area out again");
                if (GetLocalInt(area, "GS_AM_SKY_OVERRIDE") == 0)
                    ctx.AssertEqual(wanted.Skybox, (int)GetSkyBox(area), "the sky the area shows when no storm covers it");
                if (GetLocalInt(area, "SAND_STORM") == 0 && GetLocalInt(area, "SNOW_STORM") == 0)
                {
                    ctx.AssertEqual(37, GetFogAmount(FogType.Sun, area), "the day fog the area shows when no storm covers it");
                    ctx.AssertEqual(61, GetFogAmount(FogType.Moon, area), "the night fog the area shows when no storm covers it");
                }

                // A storm covers the sky and fog of the live area. What is saved, and later exported,
                // is the look underneath.
                SetSkyBox(SWLOR.NWN.API.NWScript.Enum.Skybox.None, area);
                SetFogAmount(FogType.Sun, 99, area);
                SetFogAmount(FogType.Moon, 98, area);
                SetFogColor(FogType.Sun, (FogColor)0x010203, area);
                SetFogColor(FogType.Moon, (FogColor)0x040506, area);
                ctx.AssertEqual(string.Empty, AreaEditor.Save(dm, session), "saving while a storm covers the sky and fog");
                var storedJson = AreaEditor.GetStoredJson(id);
                ctx.AssertEqual((long)wanted.Skybox, ReadLookField(storedJson, true, "SkyBox"), "the stored sky is the area's own");
                foreach (var inGit in new[] { false, true })
                {
                    var part = inGit ? "live" : "area";
                    ctx.AssertEqual(37L, ReadLookField(storedJson, inGit, "SunFogAmount"), $"the stored {part} day fog is the area's own");
                    ctx.AssertEqual(61L, ReadLookField(storedJson, inGit, "MoonFogAmount"), $"the stored {part} night fog is the area's own");
                    ctx.AssertEqual(AreaEditorAreaJson.ToStoredColor(0x203040), ReadLookField(storedJson, inGit, "SunFogColor"), $"the stored {part} day fog colour is the area's own");
                    ctx.AssertEqual(AreaEditorAreaJson.ToStoredColor(0x506070), ReadLookField(storedJson, inGit, "MoonFogColor"), $"the stored {part} night fog colour is the area's own");
                }
                SWLOR.Game.Server.Service.Weather.ResetArea(area);

                // Leaving the weather keeps the look, whatever storm was covering it.
                var none = AreaEditor.ReadSettings(session);
                none.Climate = "None";
                ctx.AssertEqual(string.Empty, AreaEditor.ApplySettings(dm, session, none), "applying no climate");
                ctx.AssertEqual(wanted.Skybox, (int)GetSkyBox(area), "the sky once the area has left the weather");
                ctx.AssertEqual(37, GetFogAmount(FogType.Sun, area), "the day fog once the area has left the weather");
                ctx.AssertEqual(61, GetFogAmount(FogType.Moon, area), "the night fog once the area has left the weather");
            }
            finally
            {
                CleanUp(dm, id);
            }
        }

        [EngineTest("Area editor: an area a hosted event sends players to is neither unloaded nor deleted", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task EventArrivalAreaIsKept(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            string eventId = null;
            try
            {
                var tileset = AreaEditor.GetTilesets().First();
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Arrival"), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an area");
                id = session.Id;
                await ctx.WaitFrameAsync();

                var host = CreateObject(ObjectType.Creature, ActorResref, Location(session.Area, new Vector3(15f, 15f, 0f), 0f));
                ctx.Assert(GetIsObjectValid(host) && GetArea(host) == session.Area, "the event's host stands in the custom area");

                var start = DateTime.UtcNow.AddDays(2).ToString(SWLOR.Game.Server.Service.HostedEventService.HostedEventRules.StartTimeFormat);
                ctx.AssertEqual(string.Empty,
                    HostedEvents.SaveDetails(host, string.Empty, UniqueName("Arrival Event"), "Host", string.Empty, start, null,
                        SWLOR.Game.Server.Service.TimeZoneService.PlayerTimeZones.Utc, false, false, out var hostedEvent),
                    "creating an event");
                eventId = hostedEvent.Id;
                ctx.AssertEqual(string.Empty, HostedEvents.SetArrivalPoint(host, eventId), "setting the arrival point in the custom area");
                // A move replaces the event in the cache, so it is read again.
                hostedEvent = HostedEvents.GetEvent(eventId);

                var refusal = AreaEditor.Delete(dm, id);
                ctx.Assert(refusal.Contains(hostedEvent.Name), $"deleting the area names the event that arrives there ('{refusal}')");
                var unloadRefusal = AreaEditor.Unload(dm, session);
                ctx.Assert(unloadRefusal.Contains(hostedEvent.Name), $"unloading the area names the event that arrives there ('{unloadRefusal}')");
                ctx.Assert(DB.Exists<AreaEditorSavedArea>(id) && AreaEditor.GetSessionById(id) != null,
                    "the area is still saved and still loaded");
                ctx.AssertEqual(GetName(session.Area), HostedEvents.GetArrivalAreaName(hostedEvent), "the event still has its arrival point");

                // After a restart no custom area is loaded, and the event still arrives in this one.
                var arrivalKey = hostedEvent.ArrivalAreaResref;
                var areaName = GetName(session.Area);
                var liveArea = session.Area;
                ctx.AssertEqual(string.Empty, HostedEvents.ClearArrivalPoint(host, eventId), "clearing the arrival point");
                ctx.AssertEqual(string.Empty, AreaEditor.Unload(dm, session), "unloading the area once no event arrives there");
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(liveArea), 30f, "the unloaded area is destroyed");
                hostedEvent = HostedEvents.GetEvent(eventId);
                hostedEvent.ArrivalAreaResref = arrivalKey;
                DB.Set(hostedEvent);
                ctx.Assert(string.IsNullOrEmpty(HostedEvents.GetArrivalAreaName(hostedEvent)), "the event cannot find an arrival area that is not loaded");

                // A server start loads no custom area, not even one an event arrives in: a DM loads it.
                AreaEditor.CleanUpAtStartup();
                await ctx.WaitFrameAsync();
                ctx.Assert(AreaEditor.GetSessionById(id) == null, "the server start does not load the area an event arrives in");
                ctx.AssertEqual(areaName, HostedEvents.GetClosedArrivalAreaName(hostedEvent), "the event names its area that is not loaded");
                var closedRefusal = HostedEvents.GoToArrivalPoint(dm, eventId);
                ctx.Assert(closedRefusal.Contains(areaName) && closedRefusal.Contains("not loaded"),
                    $"going to the arrival point says the area is not loaded ('{closedRefusal}')");

                ctx.AssertEqual(string.Empty, AreaEditor.Load(dm, id, out _), "a DM loads the event's area");
                ctx.AssertEqual(areaName, HostedEvents.GetArrivalAreaName(hostedEvent), "the event finds its arrival point again");
                ctx.AssertEqual(string.Empty, HostedEvents.GetClosedArrivalAreaName(hostedEvent), "a loaded area is not named as closed");

                ctx.AssertEqual(string.Empty, HostedEvents.ClearArrivalPoint(dm, eventId), "clearing the arrival point");
                ctx.AssertEqual(string.Empty, AreaEditor.Delete(dm, id), "deleting the area once no event arrives there");
                ctx.Assert(!DB.Exists<AreaEditorSavedArea>(id), "the area is gone");
                ctx.Assert(AreaEditor.GetSavedAreas().All(area => area.Id != id), "the area is no longer listed");
            }
            finally
            {
                // The event goes first: while it arrives in the area, the area cannot be deleted.
                try
                {
                    if (eventId != null) HostedEvents.End(dm, eventId);
                }
                finally
                {
                    CleanUp(dm, id);
                }
            }
        }

        [EngineTest("Area editor: stored contents that nothing lists are removed", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task UnlistedContentsAreRemoved(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            var leftId = AreaEditorSavedAreaData.IdFor(Guid.NewGuid().ToString());
            try
            {
                var tileset = AreaEditor.GetTilesets().First();
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Listed"), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an area");
                id = session.Id;

                // What a delete leaves when the database fails after the listing is gone.
                DB.Set(new AreaEditorSavedAreaData { Id = leftId, Data = AreaEditorCompression.Compress("{}") });
                await ctx.WaitFrameAsync();

                var removed = AreaEditor.RemoveUnlistedContents();

                ctx.Assert(removed >= 1, $"the sweep removed contents ({removed})");
                ctx.Assert(!DB.Exists<AreaEditorSavedAreaData>(leftId), "contents no listing points at are removed");
                var record = DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId);
                ctx.Assert(record == null || !record.AreaIds.Contains(AreaEditorSavedAreaData.AreaIdOf(leftId)),
                    "the removal leaves the record of removals once it is finished");
                ctx.Assert(DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)), "a listed area keeps its contents");
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.GetStoredJson(id)), "the listed area can still be read");
            }
            finally
            {
                try
                {
                    if (DB.Exists<AreaEditorSavedAreaData>(leftId)) DB.Delete<AreaEditorSavedAreaData>(leftId);
                }
                finally
                {
                    CleanUp(dm, id);
                }
            }
        }

        [EngineTest("Area editor: a removal the server stopped in is finished when it starts", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task InterruptedRemovalsAreFinished(EngineTestContext ctx)
        {
            // What a delete leaves when the database fails part way: an area still stored whole, and
            // one whose listing is gone. Only the record of pending removals names them.
            var wholeId = Guid.NewGuid().ToString();
            var halfId = Guid.NewGuid().ToString();
            var keptId = Guid.NewGuid().ToString();
            var ids = new[] { wholeId, halfId, keptId };
            try
            {
                DB.Set(new AreaEditorSavedArea { Id = wholeId, Name = UniqueName("Whole") });
                // A link removal the database did not confirm: the link is still in the kept area's listing.
                var kept = new AreaEditorSavedArea { Id = keptId, Name = UniqueName("Kept") };
                kept.Links.Add(new AreaEditorLink { Id = "GONE0001", OutsideAreaResref = "ooc_area" });
                kept.Links.Add(new AreaEditorLink { Id = "STAY0001", OutsideAreaResref = "ooc_area" });
                DB.Set(kept);
                var linkKey = keptId + ":GONE0001";
                foreach (var id in ids)
                    DB.Set(new AreaEditorSavedAreaData { Id = AreaEditorSavedAreaData.IdFor(id), Data = AreaEditorCompression.Compress("{}") });

                var record = DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId) ?? new AreaEditorPendingRemovals();
                record.AreaIds.Add(wholeId);
                record.AreaIds.Add(halfId);
                record.LinkKeys.Add(linkKey);
                DB.Set(record);
                await ctx.WaitFrameAsync();

                var resumed = AreaEditor.ResumeRemovals();
                await ctx.WaitFrameAsync();

                ctx.Assert(resumed >= 2, $"the removals on the record are taken up again ({resumed})");
                ctx.Assert(!DB.Exists<AreaEditorSavedArea>(wholeId) && !DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(wholeId)),
                    "an area whose removal never got further than the record is removed whole");
                ctx.Assert(!DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(halfId)),
                    "contents whose listing was already gone are removed");
                ctx.Assert(DB.Exists<AreaEditorSavedArea>(keptId) && DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(keptId)),
                    "an area the record does not name is kept");

                var keptLinks = DB.Get<AreaEditorSavedArea>(keptId).Links.Select(link => link.Id).ToList();
                ctx.Assert(keptLinks.Count == 1 && keptLinks[0] == "STAY0001",
                    $"a link whose removal the record names leaves the listing, and the other link stays ({string.Join(",", keptLinks)})");

                var after = DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId);
                ctx.Assert(after != null && !after.AreaIds.Contains(wholeId) && !after.AreaIds.Contains(halfId)
                    && !after.LinkKeys.Contains(linkKey),
                    "finished removals leave the record");
            }
            finally
            {
                foreach (var id in ids)
                {
                    if (DB.Exists<AreaEditorSavedArea>(id)) DB.Delete<AreaEditorSavedArea>(id);
                    if (DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)))
                        DB.Delete<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id));
                }
            }
        }

        [EngineTest("Area editor: a removal record unreadable at startup is read again, and its area is removed unloaded", Category = "AreaEditor", TimeoutSeconds = 180f)]
        public static async Task UnreadRemovalRecordIsReadAgain(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            var ids = new List<string>();
            try
            {
                // Two saved areas, neither loaded, as after a restart.
                var tileset = AreaEditor.GetTilesets().First();
                foreach (var label in new[] { "Gone", "Kept" })
                {
                    ctx.AssertEqual(string.Empty,
                        AreaEditor.Create(dm, UniqueName(label), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                        $"creating the {label} area");
                    ids.Add(session.Id);
                    var liveArea = session.Area;
                    ctx.AssertEqual(string.Empty, AreaEditor.Unload(dm, session), "unloading it");
                    await ctx.WaitUntilAsync(() => !GetIsObjectValid(liveArea), 30f, "the unloaded area is destroyed");
                }

                var goneId = ids[0];
                var keptId = ids[1];

                // An earlier run began removing the first one and stopped before anything was removed.
                var record = DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId) ?? new AreaEditorPendingRemovals();
                record.AreaIds.Add(goneId);
                DB.Set(record);
                await ctx.WaitFrameAsync();

                // The database does not answer the first two reads of the record: the one at startup
                // and the one a DM's load makes to learn whether the area is being removed.
                var reads = 0;
                AreaEditor.SetRemovalRecordReadOverride(() =>
                {
                    reads++;
                    if (reads <= 2) throw new InvalidOperationException("The record of removals cannot be read (engine test).");
                    return DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId);
                });

                AreaEditor.CleanUpAtStartup();
                await ctx.WaitFrameAsync();

                ctx.Assert(AreaEditor.GetSessionById(goneId) == null && AreaEditor.GetSessionById(keptId) == null,
                    "the server start loads no stored area");
                ctx.Assert(!string.IsNullOrEmpty(AreaEditor.Load(dm, keptId, out _)), "a DM cannot load one while the record cannot be read");
                ctx.Assert(AreaEditor.GetSessionById(keptId) == null, "the refused load loaded nothing");
                ctx.AssertEqual(2, reads, "the startup read and the DM's load have asked for the record so far");
                ctx.Assert(DB.Exists<AreaEditorSavedArea>(goneId), "nothing is removed before the record is read");

                // The retry reads it half a minute later.
                await ctx.WaitUntilAsync(() => reads >= 3, 60f, "the record is read again");
                await ctx.WaitFrameAsync();

                ctx.Assert(AreaEditor.GetSessionById(goneId) == null, "the area the record lists is not loaded by the retry");
                ctx.Assert(!DB.Exists<AreaEditorSavedArea>(goneId) && !DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(goneId)),
                    "the area the record lists is removed");
                ctx.Assert(DB.Exists<AreaEditorSavedArea>(keptId) && AreaEditor.GetSessionById(keptId) == null,
                    "the other area is kept and stays unloaded: a server start loads no custom area");
                ctx.AssertEqual(string.Empty, AreaEditor.Load(dm, keptId, out _), "a DM loads it once the record is read");

                var after = DB.Get<AreaEditorPendingRemovals>(AreaEditorPendingRemovals.RecordId);
                ctx.Assert(after == null || !after.AreaIds.Contains(goneId), "the finished removal leaves the record");
            }
            finally
            {
                AreaEditor.SetRemovalRecordReadOverride(null);
                try
                {
                    foreach (var id in ids)
                    {
                        DeleteLeftover(dm, id);
                        if (DB.Exists<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id)))
                            DB.Delete<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id));
                    }
                }
                finally
                {
                    AreaEditor.SetAuthorizationOverride(null);
                }
            }
        }

        [EngineTest("Area editor: changes made with other DM tools count as edits", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static async Task OtherToolEditsAreTracked(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            AreaEditor.SetAuthorizationOverride(true);
            string id = null;
            try
            {
                var tileset = AreaEditor.GetTilesets().First();
                ctx.AssertEqual(string.Empty,
                    AreaEditor.Create(dm, UniqueName("Tools"), tileset.ResRef, 4, 4, tileset.Terrains.FirstOrDefault(), out var session),
                    "creating an area");
                id = session.Id;
                await ctx.WaitFrameAsync();
                ctx.Assert(!session.IsDirty && session.EditorCDKey == null, "a new area has no unsaved changes and no editor");

                // The DM creator, the DM chooser and the placeable tools ask, change, then tell.
                ctx.AssertEqual(string.Empty, AreaEditor.CheckObjectEdit(dm, session.Area), "asking to change an object in a free custom area");
                ctx.Assert(!session.IsDirty && session.EditorCDKey == null, "asking changes nothing");
                var marker = CreateObject(ObjectType.Placeable, MarkerResref, Location(session.Area, new Vector3(15f, 15f, 0f), 0f));
                ctx.Assert(GetIsObjectValid(marker), "another tool placed an object");
                AreaEditor.NoteObjectEdit(dm, session.Area);
                ctx.Assert(session.IsDirty, "an object placed with another tool counts as an unsaved change");
                ctx.Assert(session.EditorCDKey != null && session.LastEditUtc > DateTime.MinValue,
                    "placing an object with another tool makes the DM the area's editor");

                ctx.AssertEqual(string.Empty, AreaEditor.Save(dm, session), "save");
                ctx.Assert(!session.IsDirty, "a save clears the unsaved changes");
                DestroyObject(marker);
                AreaEditor.NoteObjectEdit(dm, session.Area);
                ctx.Assert(session.IsDirty, "an object removed with another tool counts as an unsaved change");

                // The module's own areas are nobody's to hold.
                var (regular, _) = FindRegularArea();
                ctx.AssertEqual(string.Empty, AreaEditor.CheckObjectEdit(dm, regular), "asking to change an object in a regular area");
                AreaEditor.NoteObjectEdit(dm, regular);
                ctx.Assert(AreaEditor.GetSession(regular) == null, "a regular area never becomes a custom area");
            }
            finally
            {
                CleanUp(dm, id);
            }
        }

        [EngineTest("Area editor: an area with nowhere to stand is built from outside, then entered", Category = "AreaEditor", TimeoutSeconds = 300f)]
        public static async Task BuildFromOutside(EngineTestContext ctx)
        {
            var dm = ctx.SpawnCreature(ActorResref);
            var home = GetLocation(dm);
            AreaEditor.SetAuthorizationOverride(true);
            var ids = new List<string>();
            try
            {
                var state = AreaEditor.GetToolState(dm);
                state.OutsideAreaId = string.Empty;
                ctx.Assert(AreaEditor.GetBuildSession(dm) == null, "outside every custom area, with none opened, there is nothing to build in");
                AreaEditorSession previous = null;

                // Rooms and ships are features and groups in these tilesets: none of their terrains can be stood on.
                foreach (var resref in new[] { "dag01", "tss13", "swp01" })
                {
                    var tileset = AreaEditor.GetTilesets()
                        .FirstOrDefault(candidate => string.Equals(candidate.ResRef, resref, StringComparison.OrdinalIgnoreCase));
                    ctx.Assert(tileset != null, $"tileset {resref} is offered");
                    ctx.AssertEqual(string.Empty,
                        AreaEditor.Create(dm, UniqueName(resref), tileset.ResRef, 8, 8, tileset.Terrains.FirstOrDefault(), out var session),
                        $"creating an area in {resref}");
                    ids.Add(session.Id);
                    await ctx.WaitFrameAsync();

                    ctx.Assert(!HasLanding(dm, session.Area), $"a new {resref} area has nowhere to stand");
                    ctx.AssertEqual(AreaEditor.NowhereToStandText, AreaEditor.Enter(dm, session), $"entering a new {resref} area");
                    await ctx.WaitFrameAsync();
                    ctx.Assert(GetArea(dm) != session.Area, "a refused Enter leaves the DM where they are");

                    ctx.AssertEqual(string.Empty, AreaEditor.OpenForBuilding(dm, session), $"opening the {resref} area from outside");
                    ctx.Assert(AreaEditor.GetBuildSession(dm) == session, "the tile tools work on the area opened from outside");

                    // Stamp rooms until one gives a floor; which ones do varies by tileset.
                    state.Tool = AreaEditorTool.Tile;
                    state.Orientation = 0;
                    AreaEditorPaletteEntry floor = null;
                    var tried = 0;
                    foreach (var entry in tileset.Entries.OrderBy(candidate =>
                                 candidate.Kind == AreaEditorPaletteKind.Group ? 0 : candidate.Kind == AreaEditorPaletteKind.Feature ? 1 : 2))
                    {
                        if (tried >= 80) break;

                        // A stamp can be refused, or put down the tile that is already there.
                        state.Entry = entry;
                        if (!string.IsNullOrEmpty(AreaEditor.UseTool(dm, session, 35f, 35f)) || !session.History.CanUndo) continue;

                        tried++;
                        await ctx.WaitFrameAsync();
                        if (HasLanding(dm, session.Area))
                        {
                            floor = entry;
                            break;
                        }

                        ctx.AssertEqual(string.Empty, AreaEditor.Undo(dm, session), $"taking back {entry.Label}");
                    }

                    ctx.Assert(floor != null, $"one of the first {tried} stamps in {resref} gives somewhere to stand");
                    ctx.Log($"Area editor: {resref} got a floor from {floor.Kind} '{floor.Label}' after {tried} stamps.");
                    ctx.Assert(session.IsDirty && LiveMatchesGrid(session), "a stamp from outside changes the live tiles");
                    ctx.Assert(GetArea(dm) != session.Area, "the DM built it without standing in it");

                    ctx.AssertEqual(string.Empty, AreaEditor.Enter(dm, session), $"entering the {resref} area once it has a floor");
                    await ctx.WaitUntilAsync(() => GetArea(dm) == session.Area, 15f, $"the DM arrives in the {resref} area");
                    ctx.Assert(AreaEditor.GetCurrentSession(dm) == session && AreaEditor.GetBuildSession(dm) == session,
                        "the tools stay on the area once the DM stands in it");

                    // Opening the area the DM stands in lets the choice go: the tools are on it either way.
                    ctx.AssertEqual(string.Empty, AreaEditor.OpenForBuilding(dm, session), "opening the area the DM stands in");
                    ctx.Assert(state.OutsideAreaId.Length == 0 && AreaEditor.GetBuildSession(dm) == session,
                        "the area the DM stands in needs no choice");
                    ctx.AssertEqual(string.Empty, AreaEditor.StartGroundPainting(dm), "painting the ground of the area the tools are on");

                    if (previous != null)
                    {
                        // Another area can be opened while standing in a custom area, and the ground stays out of it.
                        ctx.AssertEqual(string.Empty, AreaEditor.OpenForBuilding(dm, previous), "opening another area while standing in one");
                        ctx.Assert(AreaEditor.GetBuildSession(dm) == previous && AreaEditor.GetCurrentSession(dm) == session,
                            "the tools work on the opened area, not the one the DM stands in");
                        ctx.AssertEqual(AreaEditor.ToolsElsewhereText, AreaEditor.StartGroundPainting(dm),
                            "painting the ground while the tools are on another area");

                        ctx.AssertEqual(string.Empty, AreaEditor.Unload(dm, previous), "unloading the opened area");
                        ctx.Assert(AreaEditor.GetBuildSession(dm) == session && state.OutsideAreaId.Length == 0,
                            "an unloaded area is let go, and the tools go back to the area the DM stands in");
                    }

                    previous = session;
                    AssignCommand(dm, () =>
                    {
                        ClearAllActions(true);
                        JumpToLocation(home);
                    });
                    await ctx.WaitUntilAsync(() => GetArea(dm) != session.Area, 15f, "the DM leaves the area");
                    ctx.Assert(AreaEditor.GetBuildSession(dm) == null, "outside again, with none opened, there is nothing to build in");
                }
            }
            finally
            {
                try
                {
                    foreach (var id in ids)
                        DeleteLeftover(dm, id);
                }
                finally
                {
                    AreaEditor.SetAuthorizationOverride(null);
                }
            }
        }

        // True when a jump into the area has somewhere to put the creature.
        private static bool HasLanding(uint dm, uint area)
        {
            return DMObjectSearch.GetAreaJumpLocations(area).Any(location => DMPresence.CanLandAt(dm, location));
        }

        private static void DeleteLeftover(uint dm, string id)
        {
            if (!string.IsNullOrEmpty(id) && DB.Exists<AreaEditorSavedArea>(id))
                AreaEditor.Delete(dm, id);
        }

        // Walks a creature to a point in its own area and waits until it stops near it.
        private static async Task Walk(EngineTestContext ctx, uint actor, uint area, float x, float y, float z)
        {
            AssignCommand(actor, () =>
            {
                ClearAllActions(true);
                ActionMoveToLocation(Location(area, new Vector3(x, y, z), 0f), true);
            });
            await ctx.WaitUntilAsync(() =>
            {
                var position = GetPosition(actor);
                return Math.Abs(position.X - x) < 0.6f && Math.Abs(position.Y - y) < 0.6f;
            }, 15f, $"the walker reaches ({x}, {y})");
            await ctx.WaitFrameAsync();
        }

        private static async Task<bool> SawLinkEntry(EngineTestContext ctx, uint entrant, uint trigger, float seconds)
        {
            for (var waited = 0f; waited < seconds; waited += 0.25f)
            {
                if (_lastLinkEntrant == entrant && _lastLinkEntered == trigger) return true;
                await ctx.DelaySecondsAsync(0.25f);
            }

            return _lastLinkEntrant == entrant && _lastLinkEntered == trigger;
        }

        // Saved-area names are unique and at most 32 characters.
        private static string UniqueName(string label)
        {
            return $"ET {label} {Guid.NewGuid().ToString("N").Substring(0, 6)}";
        }

        private static Task MoveTo(EngineTestContext ctx, uint actor, uint area, float x, float y)
        {
            return MoveTo(ctx, actor, area, x, y, Location(area, new Vector3(x, y, 0f), 0f));
        }

        private static async Task MoveTo(EngineTestContext ctx, uint actor, uint area, float x, float y, SWLOR.NWN.API.Engine.Location destination)
        {
            AssignCommand(actor, () =>
            {
                ClearAllActions(true);
                JumpToLocation(destination);
            });
            await ctx.WaitUntilAsync(() => GetArea(actor) == area, 15f, $"the stand-in DM arrives in {GetName(area)}");
            await ctx.WaitFrameAsync();
        }

        // A module area the server finds again by resref after a restart, as a link's outside end must be.
        private static (uint Area, Vector3 Position) FindRegularArea()
        {
            var start = GetStartingLocation();
            var startArea = GetAreaFromLocation(start);
            if (IsRegular(startArea)) return (startArea, GetPositionFromLocation(start));

            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                if (IsRegular(area)) return (area, new Vector3(15f, 15f, 0f));
            }

            return (OBJECT_INVALID, new Vector3(0f, 0f, 0f));
        }

        private static bool IsRegular(uint area)
        {
            return GetIsObjectValid(area) && !AreaEditor.IsCustomArea(area) && !GetLocalBool(area, "SPACE") &&
                   !GetName(area).StartsWith("Space -", StringComparison.Ordinal) &&
                   Area.GetAreaByResref(GetResRef(area)) == area;
        }

        private static bool LiveMatchesGrid(AreaEditorSession session)
        {
            for (var row = 0; row < session.Grid.Height; row++)
            {
                for (var col = 0; col < session.Grid.Width; col++)
                {
                    var location = Location(session.Area,
                        new Vector3(col * AreaEditorTileMath.TileSize + 5f, row * AreaEditorTileMath.TileSize + 5f, 0f), 0f);
                    var live = new AreaEditorTile(GetTileID(location), GetTileOrientation(location), GetTileHeight(location));
                    if (!live.Equals(session.Grid.Get(col, row))) return false;
                }
            }

            return true;
        }

        private static int CountByTag(uint area, string tag)
        {
            var count = 0;
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                if (GetTag(obj) == tag) count++;
            }

            return count;
        }

        private static int CountByType(uint area, ObjectType type)
        {
            var count = 0;
            for (var obj = GetFirstObjectInArea(area); GetIsObjectValid(obj); obj = GetNextObjectInArea(area))
            {
                if (GetObjectType(obj) == type) count++;
            }

            return count;
        }

        // Where the engine's area JSON keeps the sky and fog: in the ARE part, and again as the live
        // values in the GIT part's AreaProperties. Only the live values have a skybox.
        [EngineTest("Area editor: every tile has a map picture to draw from", Category = "AreaEditor", TimeoutSeconds = 120f)]
        public static Task TilePicturesAreRead(EngineTestContext ctx)
        {
            var tilesets = AreaEditor.GetTilesets();
            ctx.Assert(tilesets.Count > 0, "the module offers at least one usable tileset");

            var clock = Stopwatch.StartNew();
            var images = 0;
            var read = 0;
            var turnedDiffers = 0;
            var unreadable = new List<string>();
            foreach (var tileset in tilesets)
            {
                // A terrain's picture is its solid tile; every tileset the editor offers must show them.
                foreach (var terrain in tileset.Terrains)
                {
                    ctx.Assert(tileset.TerrainTiles.ContainsKey(terrain), $"tileset {tileset.ResRef} has a picture tile for terrain {terrain}");
                }

                for (var id = 0; id < tileset.TileCount; id += 7)
                {
                    var image = tileset.GetTileImage(id);
                    if (image.Length == 0) continue;

                    images++;
                    var picture = AreaEditor.GetTilePicture(image);
                    if (picture == null)
                    {
                        if (unreadable.Count < 25) unreadable.Add($"{tileset.ResRef}:{image}");
                        continue;
                    }

                    read++;
                    if (!picture.LooksSameTurned(1)) turnedDiffers++;
                }
            }

            ctx.Log($"Tile pictures: {read} of {images} sampled images read in {clock.ElapsedMilliseconds} ms across {tilesets.Count} tilesets; " +
                    $"{turnedDiffers} look different turned.");
            if (unreadable.Count > 0) ctx.Log($"No picture: {string.Join(", ", unreadable)}.");
            ctx.Assert(images > 0, "the sampled tiles name map pictures");
            // The server's own game files hold hak images only (about six in ten of these); the rest are base game
            // pictures, which come from the pack built into the server.
            ctx.Assert(read >= images * 99 / 100, $"at least 99 in 100 sampled pictures are readable ({read} of {images})");
            ctx.Assert(turnedDiffers > 0 && turnedDiffers < read, "some pictures look the same turned and some do not");

            var first = tilesets[0];
            ctx.Assert(first.DefaultTile.HasValue, "the first tileset has a default tile");
            var defaultImage = first.GetTileImage(first.DefaultTile.Value.TileId);
            ctx.Assert(ReferenceEquals(AreaEditor.GetTilePicture(defaultImage), AreaEditor.GetTilePicture(defaultImage)),
                "a picture is read once and kept");
            return Task.CompletedTask;
        }

        private static readonly (bool InGit, string Field)[] LookFields =
        {
            (false, "SunFogAmount"), (false, "MoonFogAmount"), (false, "SunFogColor"), (false, "MoonFogColor"),
            (true, "SkyBox"), (true, "SunFogAmount"), (true, "MoonFogAmount"), (true, "SunFogColor"), (true, "MoonFogColor")
        };

        // A sky or fog value of area JSON, or -1 when the JSON has no such field.
        private static long ReadLookField(string json, bool inGit, string field)
        {
            var root = JObject.Parse(json);
            var owner = inGit ? root["GIT"]?["value"]?["AreaProperties"]?["value"] : root["ARE"]?["value"];
            var value = owner?[field]?["value"];
            return value == null ? -1L : (long)value;
        }

        // Every field that differs, as "Field: wanted x, got y"; empty when the settings match.
        private static string Differences(AreaEditorAreaSettings wanted, AreaEditorAreaSettings actual)
        {
            var differences = new List<string>();
            foreach (var property in typeof(AreaEditorAreaSettings).GetProperties())
            {
                var expected = property.GetValue(wanted);
                var found = property.GetValue(actual);
                if (!Equals(expected, found)) differences.Add($"{property.Name}: wanted {expected}, got {found}");
            }

            return string.Join("; ", differences);
        }
    }
}
