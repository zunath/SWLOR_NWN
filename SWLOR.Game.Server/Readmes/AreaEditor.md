# Area Editor

The in-game Area Editor lets DMs and admins build, store and reload custom areas without a module change. Open it with `/areaeditor` or the Area Editor button in DM Tools.

## What it does

- **Areas:** create an area (name, tileset, start terrain, size up to 32 x 32), load, enter, save, save a copy, rename, unload, delete, and mark an area to load when the server starts. A name uses only characters the game's character set (Windows-1252) holds, because the game cannot show any other and an export would write it as a question mark.
- **Tiles:** paint terrain, roads and walls, raise and lower ground, place tiles, features and groups, rotate, pick, erase, copy and paste, fill the area, undo and redo. Tools are used by clicking the ground (Paint on Ground) or a square of the Area Map window.
- **Settings:** day and night, sun and moon light, fog, skybox, weather, wind, music, ambient sound, PvP, resting and climate.
- **Objects:** doors and sounds from the module's palettes, each placed where the DM stands and removed with the Remove Nearest button, and links, which connect a spot in a regular area with a spot in the custom area. Creatures, placeables, items, stores, waypoints, triggers and encounters are placed with the DM Creator and removed with the Chooser.
- **Export:** writes a saved area as module source files so it can become permanent content.

## Rules the design depends on

- **Only custom areas can be edited.** The module's own areas never are. A custom area carries the `AREA_EDITOR_ID` local and a tag starting `AREAEDIT_`.
- **A custom area behaves as an instance.** It is not in `Area.AreasByResref`, so it has no spawns, and a player who logs out inside returns to their last regular location. Unloading sends everyone out first, through the area's first link. With no link, a player goes to their last regular location (their respawn point when that area is gone) and a DM goes to the module's starting location. The engine drops a jump to a spot nobody can land on, and an area cannot be destroyed while someone is inside, so someone still inside after five tries is sent the next way out, and after five more to the module's starting location (`AreaEditorEvacuation`).
- **Creatures are never saved.** A save keeps tiles, settings, placeables, doors, sounds, waypoints, triggers, stores, encounters and items on the ground. Mist the weather placed (tag `Weather.MistTag`) is left out, because the weather places it again; mist a builder placed is kept.
- **One editor at a time.** The first DM to change an area holds it until they leave the game or make no change for two minutes. Only a change takes or renews the hold: Pick, Copy, a refused tool (a Paste with nothing copied, an Undo with nothing to take back), applying settings the area already has, turning or grounding a placeable that already faces or sits that way, and putting the paint cursor up neither take nor renew it, and another DM's hold does not stop Pick or Copy. While the hold lasts no other DM can edit, link, rename, unload or delete the area. The other DM tools follow the same rule: an object added, moved or removed in a custom area with the DM Creator, the Chooser or the placeable tools is refused while another DM holds the area, and otherwise counts as an unsaved change that takes the hold (`AreaEditor.CheckObjectEdit`, `AreaEditor.NoteObjectEdit`). A tool that changes objects in an area asks the first before the change and tells the second after it. The game's own DM creator needs no check: the `sw_ui` hak hides the DM taskbar that opens it. Creatures and what they carry are the exception: they are never saved, so any DM may spawn, move or remove them at any time. Area, settings, object and link changes are written to the DM log, including every placeable the placeable tools move, turn, delete or load from a layout in a custom area (`AreaEditor.NoteObjectEdit` takes the line); tile changes are not logged one by one, only the moment a DM starts editing an area.
- **Links are invisible.** Each end is a 3 m square centred on its spot. A player, or a creature a DM controls, travels by walking onto it or clicking it (`AreaEditor.UseLink`). The engine never raises walk-on events for a DM avatar, so a DM clicks the end, which lights up blue under the cursor. Someone who appears on an end (arriving through the other end, a jump from another area, or standing there when the link is made) stays put until they step off and back on or click it, so the two ends never pass a character back and forth. A link stays in the world only once the database holds it: when storing it fails its objects are removed again and the outside mark is kept, and a second try from the same mark carries the same link Id, so a link the database stored without saying so is replaced, never doubled. A removal the database does not confirm removes the link from the world all the same. Either way the listing is written again every 30 seconds until the database takes it, and meanwhile the link is neither listed nor built when the area loads. Mark an end with a placeable from the DM Creator so players can find it. `AreaPlugin.CreateTransition` takes the distance from the centre to an edge, not the width.
- **The windows follow a possessing DM.** A window belongs to the object the DM controlled when it opened, so both editor windows close and reopen when the DM possesses a creature or returns to the avatar (`AreaEditor.MoveWindowsOnPossession`), and the outcome of Unload and Delete also goes to the message log, because leaving the area redraws the status line.
- **Limits** live in `AreaEditorLimits`: 32 x 32 tiles, 10 loaded custom areas, 200 saved areas, 8 links per area.
- **Tilesets** offered are the ones a module area already uses, so each is known to be installed.
- **Weather:** a custom area starts with climate `None`, which keeps it out of the planet weather system (`Weather.md`). Choosing a planet as its climate hands sky, fog and weather to that planet at once (`Weather.ResetArea`), not at the next weather front. The weather records an area's sky and fog and puts them back after each storm, so the Settings tab reads and writes that recorded look (`Weather.GetAreaLook`, `Weather.SetAreaLook`): a sky or fog set during a storm shows when the storm ends, and is not undone by the next front. A save stores that recorded look too, not the storm's sky and fog the live area shows while one passes, so an export never carries a storm into the module.

## Storage

Saved areas are two Redis records, so listing areas never reads the large payloads. The payload's Id is derived from the listing's (`AreaEditorSavedAreaData.IdFor`), because `DB` reads records by Id alone within a script and two record types must not share one:

- `AreaEditorSavedArea`: name, tileset, size, who saved it, load-at-start flag and links.
- `AreaEditorSavedAreaData`: the engine's area JSON (`ObjectToJson` of the area), gzipped and base64 encoded, and the settings.

A third record, `AreaEditorPendingRemovals`, lists the areas whose removal has started and is not finished. There is one, read by its fixed Id, so finding it never depends on the search index.

A save writes the contents record first and the listing second (`AreaEditorStorage.Publish`). Tiles and settings share the contents record, so a failed write can never leave the settings of one save beside the tiles of another. The database has no transactions and a record write is more than one command, so a write that reports failure may still have stored its record, and a removal that reports failure may have removed its record or only taken it out of the search index. A failed save of an existing area removes nothing: its records hold the last save that worked or the new one, so the DM is told the save was not confirmed and to save again. When storing a new area fails (Create, Save Copy), both records are removed again; if that removal is refused, the area may be stored whole, so the DM is told to look for it in the list.

A removal (`AreaEditorStorage.Withdraw`) is recorded before anything is removed:

1. The area's Id is written to the pending-removals record. If that write fails nothing was removed. A failed write may have been stored all the same, so the record is written again without the Id. When that works the area stays whole and listed, a loaded area stays loaded with its unsaved changes, and the DM is told to delete it again. When that fails too, nobody knows whether the record lists the area, and a listed area is removed at the next start whatever a DM did with it meanwhile. So the removal goes ahead: the DM is told the area is deleted but the database has not confirmed it yet, and step 3 writes the record before it removes anything.
2. Once the removal has begun the area is gone for good. To every DM it is gone at once (`AreaEditor.GetSavedAreas` and every lookup skip pending removals), and only now is a loaded area unloaded.
3. The listing is removed, then the contents, then the Id leaves the record. Whatever fails is tried again every 30 seconds until it works, the record included, with a line in the error log every ten minutes. At every start the server finishes what the record still lists (`AreaEditor.ResumeRemovals`). Removing a record that is already gone changes nothing, so repeating a removal is safe.

The record is one write of every removal that has begun, so it is never written before the stored record has been read: a record that cannot be read at startup is read again every 30 seconds. Until it has been read no stored area's removal status is known, so none is loaded, renamed or marked to load at start (`AreaEditorStorage.ReadRemovalStatus`), and the startup areas are loaded by the retry that reads the record; a DM can therefore never lose work on an area an earlier delete is still removing. A delete reads the record before it decides anything: while the record cannot be read the delete is refused with nothing changed, and an area the record already lists is finished, never called off. Should an area the record lists be loaded all the same, it is unloaded when the record is read, its occupants leaving through its first link as on any unload, and removed.

A listing is only ever removed by a recorded removal, so an area is never left with a listing and no contents. Until a removal finishes, the area is hidden while its records may still be stored, and its contents are unlisted when only the listing is gone; the server keeps removing them, and again at every start. Contents without a listing can also be what a new area left behind when neither its listing nor its removal could be written; the server removes those at every start (`AreaEditor.RemoveUnlistedContents`). The one thing a stop can undo is a removal the database never recorded: that area is listed again after the restart and can be deleted again.

An area a hosted event sends players to can be neither unloaded nor deleted until the event has another arrival point: the event stores the area's Id and finds the area only while it is loaded, so without it nobody could join. For the same reason those areas are loaded when the server starts, before the areas marked to load at start, whether or not they carry that mark. So that every area meant to load at startup does, the areas events arrive in and the areas marked to load at start may together be no more than can be loaded at once (`AreaEditorLimits.FitsAtStartup`): an arrival point or a load-at-start mark that would add one more is refused.

Loading is `JsonToObject` on that JSON, then `Area.RegisterEvents`, the stored settings, and the link objects. Link waypoints and transitions are rebuilt at every load and never stored; their tags start `AREAEDIT_LINK_`.

No entity needs a migration. Removing the feature means deleting all three record types.

## Code map

| Part | Where |
| --- | --- |
| Service (lifecycle, tiles, settings, objects, links, export) | `Service/AreaEditor*.cs` |
| Pure helpers: tile engine, grid, history, clipboard, tileset catalog, area JSON, map layout | `Service/AreaEditorService/` |
| Windows | `Feature/GuiDefinition/DMAreaEditorDefinition.cs`, `DMAreaEditorMapDefinition.cs` and their view models |
| Stored records | `Entity/AreaEditorSavedArea.cs`, `AreaEditorSavedAreaData.cs`, `AreaEditorPendingRemovals.cs`, `AreaEditorLink.cs` |
| Unit tests | `SWLOR.Game.Server.Tests/Service/AreaEditorService/` |
| Engine tests (category `AreaEditor`) | `SWLOR.Game.Server.EngineTests/Definitions/AreaEditorEngineTests.cs` |

Tile rules (which terrain may sit beside which, crossers, heights, groups) come from the `Nwn.Authoring` and `Nwn.Formats` packages, the same code the module editor uses. Keep edit rules in `AreaEditorTileEngine`, which has no engine calls and is covered by unit tests; the service only mirrors accepted changes to the live area with `SetTileJson`.

## Exporting to the module

`Export` in the Areas tab writes `<name>.are.json`, `<name>.git.json` and `<name>.gic.json` under `area_exports/<name>/` in the server's application log directory. Copy them into `Module/are`, `Module/git` and `Module/gic`, add the file name to `Mod_Area_list` in `Module/ifo/module.ifo.json` (the module only loads the areas listed there, and the packer does not add them), add spawns and scripts as for any area, and repack the module. Creatures and links are not exported. Text is written as single Windows-1252 bytes, as Module JSON requires.

## The map window

The Area Map draws one coloured square per tile with a single NUI drawing element. Each square's colour is its own bind (`AreaMapCell<index>`), so a tile change resends one colour, not the layout. The layout is generated per area at run time and placed with `SetGroupLayout`; the drawing element reuses an element id registered at boot, which is what routes its clicks to the view model. Colours are schematic (per terrain), because NUI cannot rotate tile images.
