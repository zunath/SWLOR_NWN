# Area Editor

The in-game Area Editor lets DMs and admins build, store and reload custom areas without a module change. Open it with `/areaeditor` or the Area Editor button in DM Tools.

## What it does

- **Areas:** create an area (name, tileset, start terrain, size up to 32 x 32), load, enter, save, save a copy, rename, unload, delete, and mark an area to load when the server starts.
- **Tiles:** paint terrain, roads and walls, raise and lower ground, place tiles, features and groups, rotate, pick, erase, copy and paste, fill the area, undo and redo. Tools are used by clicking the ground (Paint on Ground) or a square of the Area Map window.
- **Settings:** day and night, sun and moon light, fog, skybox, weather, wind, music, ambient sound, PvP, resting and climate.
- **Objects:** doors and sounds from the module's palettes, each placed where the DM stands and removed with the Remove Nearest button, and links, which connect a spot in a regular area with a spot in the custom area. Creatures, placeables, items, stores, waypoints, triggers and encounters are placed with the DM Creator and removed with the Chooser.
- **Export:** writes a saved area as module source files so it can become permanent content.

## Rules the design depends on

- **Only custom areas can be edited.** The module's own areas never are. A custom area carries the `AREA_EDITOR_ID` local and a tag starting `AREAEDIT_`.
- **A custom area behaves as an instance.** It is not in `Area.AreasByResref`, so it has no spawns, and a player who logs out inside returns to their last regular location. Unloading sends everyone out first, through the area's first link. With no link, a player goes to their last regular location (their respawn point when that area is gone) and a DM goes to the module's starting location.
- **Creatures are never saved.** A save keeps tiles, settings, placeables, doors, sounds, waypoints, triggers, stores, encounters and items on the ground. Mist the weather placed (tag `Weather.MistTag`) is left out, because the weather places it again; mist a builder placed is kept.
- **One editor at a time.** The first DM to change an area holds it until they leave the game or make no change for two minutes. Only a change takes or renews the hold: Pick, Copy, a refused tool (a Paste with nothing copied, an Undo with nothing to take back) and putting the paint cursor up neither take nor renew it, and another DM's hold does not stop Pick or Copy. While the hold lasts no other DM can edit, link, rename, unload or delete the area. The other DM tools follow the same rule: an object added, moved or removed in a custom area with the DM Creator, the Chooser or the placeable tools is refused while another DM holds the area, and otherwise counts as an unsaved change that takes the hold (`AreaEditor.CheckObjectEdit`, `AreaEditor.NoteObjectEdit`). A tool that changes objects in an area asks the first before the change and tells the second after it. The game's own DM creator needs no check: the `sw_ui` hak hides the DM taskbar that opens it. Creatures and what they carry are the exception: they are never saved, so any DM may spawn, move or remove them at any time. Area, settings, object and link changes are written to the DM log; tile changes are not logged one by one, only the moment a DM starts editing an area.
- **Links are invisible.** Each end is a 3 m square centred on its spot. A player, or a creature a DM controls, travels by walking onto it or clicking it (`AreaEditor.UseLink`). The engine never raises walk-on events for a DM avatar, so a DM clicks the end, which lights up blue under the cursor. Someone who appears on an end (arriving through the other end, a jump from another area, or standing there when the link is made) stays put until they step off and back on or click it, so the two ends never pass a character back and forth. Mark an end with a placeable from the DM Creator so players can find it. `AreaPlugin.CreateTransition` takes the distance from the centre to an edge, not the width.
- **The windows follow a possessing DM.** A window belongs to the object the DM controlled when it opened, so both editor windows close and reopen when the DM possesses a creature or returns to the avatar (`AreaEditor.MoveWindowsOnPossession`), and the outcome of Unload and Delete also goes to the message log, because leaving the area redraws the status line.
- **Limits** live in `AreaEditorLimits`: 32 x 32 tiles, 10 loaded custom areas, 200 saved areas, 8 links per area.
- **Tilesets** offered are the ones a module area already uses, so each is known to be installed.
- **Weather:** a custom area starts with climate `None`, which keeps it out of the planet weather system (`Weather.md`). Choosing a planet as its climate hands sky, fog and weather to that planet at once (`Weather.ResetArea`), not at the next weather front. The weather records an area's sky and fog and puts them back after each storm, so the Settings tab reads and writes that recorded look (`Weather.GetAreaLook`, `Weather.SetAreaLook`): a sky or fog set during a storm shows when the storm ends, and is not undone by the next front.

## Storage

Saved areas are two Redis records, so listing areas never reads the large payloads. The payload's Id is derived from the listing's (`AreaEditorSavedAreaData.IdFor`), because `DB` reads records by Id alone within a script and two record types must not share one:

- `AreaEditorSavedArea`: name, tileset, size, who saved it, load-at-start flag and links.
- `AreaEditorSavedAreaData`: the engine's area JSON (`ObjectToJson` of the area), gzipped and base64 encoded, and the settings.

A save writes the contents record first and the listing second (`AreaEditorStorage.Publish`). Tiles and settings share the contents record, so a failed write can never leave the settings of one save beside the tiles of another. The database has no transactions and a record write is more than one command, so a write that reports failure may still have stored its record. When storing a new area fails (Create, Save Copy), both records are therefore removed again, the listing first, and the contents only once the listing is gone: a listing is never left without contents. A failed save of an existing area removes nothing: its records hold the last save that worked or the new one, so the DM is told the save was not confirmed and to save again. A new area whose listing cannot be taken back may be stored whole, so the DM is told to look for it in the list. Delete removes the records in the same order. A removal can fail half done too and take the listing out of the list of areas without removing it, so when the listing cannot be removed it is written again: the area that is kept stays whole and listed. When the contents cannot be removed after the listing is gone, the area is deleted as far as any DM can tell, and the server removes the contents itself: it tries again every 30 seconds, and at every start it removes contents no listing points at (`AreaEditor.RemoveUnlistedContents`).

An area a hosted event sends players to can be neither unloaded nor deleted until the event has another arrival point: the event stores the area's Id and finds the area only while it is loaded, so without it nobody could join.

Loading is `JsonToObject` on that JSON, then `Area.RegisterEvents`, the stored settings, and the link objects. Link waypoints and transitions are rebuilt at every load and never stored; their tags start `AREAEDIT_LINK_`.

Neither entity needs a migration. Removing the feature means deleting both record types.

## Code map

| Part | Where |
| --- | --- |
| Service (lifecycle, tiles, settings, objects, links, export) | `Service/AreaEditor*.cs` |
| Pure helpers: tile engine, grid, history, clipboard, tileset catalog, area JSON, map layout | `Service/AreaEditorService/` |
| Windows | `Feature/GuiDefinition/DMAreaEditorDefinition.cs`, `DMAreaEditorMapDefinition.cs` and their view models |
| Stored records | `Entity/AreaEditorSavedArea.cs`, `AreaEditorSavedAreaData.cs`, `AreaEditorLink.cs` |
| Unit tests | `SWLOR.Game.Server.Tests/Service/AreaEditorService/` |
| Engine tests (category `AreaEditor`) | `SWLOR.Game.Server.EngineTests/Definitions/AreaEditorEngineTests.cs` |

Tile rules (which terrain may sit beside which, crossers, heights, groups) come from the `Nwn.Authoring` and `Nwn.Formats` packages, the same code the module editor uses. Keep edit rules in `AreaEditorTileEngine`, which has no engine calls and is covered by unit tests; the service only mirrors accepted changes to the live area with `SetTileJson`.

## Exporting to the module

`Export` in the Areas tab writes `<name>.are.json`, `<name>.git.json` and `<name>.gic.json` under `area_exports/<name>/` in the server's application log directory. Copy them into `Module/are`, `Module/git` and `Module/gic`, add the file name to `Mod_Area_list` in `Module/ifo/module.ifo.json` (the module only loads the areas listed there, and the packer does not add them), add spawns and scripts as for any area, and repack the module. Creatures and links are not exported. Text is written as single Windows-1252 bytes, as Module JSON requires.

## The map window

The Area Map draws one coloured square per tile with a single NUI drawing element. Each square's colour is its own bind (`AreaMapCell<index>`), so a tile change resends one colour, not the layout. The layout is generated per area at run time and placed with `SetGroupLayout`; the drawing element reuses an element id registered at boot, which is what routes its clicks to the view model. Colours are schematic (per terrain), because NUI cannot rotate tile images.
