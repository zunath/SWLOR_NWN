using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.NWN.API.NWScript.Enum;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.Service
{
    // Doors and sounds: the two kinds of object the DM creator cannot place and the DM chooser cannot remove.
    // Creatures, placeables, items, waypoints, triggers and encounters come from the DM creator;
    // the DM chooser finds and removes any of them. Those tools, and the placeable tools, ask
    // CheckObjectEdit before they change a custom area and tell NoteObjectEdit afterwards.
    public static partial class AreaEditor
    {
        private const float RemovalSearchRadius = 10f;
        private const float ObjectRefreshDelaySeconds = 0.1f;

        private static List<DMBlueprint> _doorBlueprints;
        private static List<DMBlueprint> _soundBlueprints;

        /// <summary>
        /// Says whether a DM may add, move or remove an object in an area with a DM tool other than
        /// this editor: the DM creator, the DM chooser or the placeable tools. Only a loaded custom
        /// area can refuse, because it takes one editor at a time (<see cref="CheckCanEdit"/>).
        /// Creatures and what they carry are never saved with an area, so their tools do not ask.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="area">The area the object is in, or is about to be in.</param>
        /// <returns>An error message, or an empty string when the DM may go ahead.</returns>
        public static string CheckObjectEdit(uint dm, uint area)
        {
            var session = GetSession(area);
            return session == null ? string.Empty : CheckCanEdit(dm, session);
        }

        /// <summary>
        /// Records that a DM tool other than this editor added, moved or removed an object in an area.
        /// In a loaded custom area the change counts as unsaved work and makes that DM the area's editor;
        /// anywhere else nothing happens. Call it only once the change has happened.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="area">The area the object was added to, moved in or removed from.</param>
        /// <param name="change">
        /// What the DM did, for the DM log ("moved placeable 'Crate'"). Leave it empty when the tool
        /// writes its own line.
        /// </param>
        public static void NoteObjectEdit(uint dm, uint area, string change = "")
        {
            NoteObjectEdits(dm, area, string.IsNullOrEmpty(change) ? Array.Empty<string>() : new[] { change });
        }

        /// <summary>
        /// As <see cref="NoteObjectEdit"/>, for a tool that changes several objects in one go:
        /// the area is told once and every change gets its own line in the DM log.
        /// </summary>
        /// <param name="dm">The DM avatar or the creature they possess.</param>
        /// <param name="area">The area the objects were added to, moved in or removed from.</param>
        /// <param name="changes">What the DM did to each object ("moved placeable 'Crate'").</param>
        public static void NoteObjectEdits(uint dm, uint area, IEnumerable<string> changes)
        {
            var session = GetSession(area);
            if (session == null) return;

            NoteObjectChange(dm, session);
            foreach (var change in changes)
                Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} {change} in custom area '{session.Name}' ({session.Id}).");
        }

        // Marks an object change as unsaved work by this DM and tells every open editor window.
        private static void NoteObjectChange(uint dm, AreaEditorSession session)
        {
            var wasDirty = session.IsDirty;
            session.IsDirty = true;
            NoteChange(dm, session);

            // The list of areas marks unsaved work, so open windows learn of the first change.
            if (!wasDirty) PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, AreaListChanged = true });

            // Windows showing this area count its objects again. The engine removes a destroyed object
            // only once the script that destroyed it has ended, so they are told a moment later.
            var id = session.Id;
            RunLater(ObjectRefreshDelaySeconds, () =>
            {
                if (GetSessionById(id) != null)
                    PublishRefresh(new AreaEditorRefreshEvent { AreaId = id, ObjectsChanged = true });
            });
        }

        /// <summary>
        /// Door blueprints from the module's and the base game's door palettes, by name.
        /// </summary>
        public static IReadOnlyList<DMBlueprint> GetDoorBlueprints()
        {
            return _doorBlueprints ??= ReadBlueprints("door");
        }

        /// <summary>
        /// Sound object blueprints from the module's and the base game's sound palettes, by name.
        /// </summary>
        public static IReadOnlyList<DMBlueprint> GetSoundBlueprints()
        {
            return _soundBlueprints ??= ReadBlueprints("sound");
        }

        /// <summary>
        /// Places a door where the DM stands in a custom area, facing the way the DM faces.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string PlaceDoor(uint dm, AreaEditorSession session, string resref)
        {
            var error = BeginObjectEdit(dm, session, out var controlled);
            if (!string.IsNullOrEmpty(error)) return error;
            if (GetDoorBlueprints().All(blueprint => blueprint.Resref != resref)) return "Pick a door first.";

            var door = UtilPlugin.CreateDoor(resref, GetLocation(controlled), string.Empty);
            if (!GetIsObjectValid(door)) return "That door could not be created.";

            NoteObjectChange(dm, session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} placed door '{resref}' in custom area '{session.Name}' ({session.Id}).");
            return string.Empty;
        }

        /// <summary>
        /// Places a sound where the DM stands in a custom area.
        /// </summary>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string PlaceSound(uint dm, AreaEditorSession session, string resref)
        {
            var error = BeginObjectEdit(dm, session, out var controlled);
            if (!string.IsNullOrEmpty(error)) return error;
            if (GetSoundBlueprints().All(blueprint => blueprint.Resref != resref)) return "Pick a sound first.";

            var sound = AreaPlugin.CreateSoundObject(session.Area, GetPosition(controlled), resref);
            if (!GetIsObjectValid(sound)) return "That sound could not be created.";

            NoteObjectChange(dm, session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} placed sound '{resref}' in custom area '{session.Name}' ({session.Id}).");
            return string.Empty;
        }

        /// <summary>
        /// Removes the door nearest the DM, within a few metres.
        /// </summary>
        /// <returns>A message for the DM.</returns>
        public static string RemoveNearestDoor(uint dm, AreaEditorSession session)
        {
            return RemoveNearest(dm, session, GetDoors, "door");
        }

        /// <summary>
        /// Removes the sound nearest the DM, within a few metres.
        /// </summary>
        /// <returns>A message for the DM.</returns>
        public static string RemoveNearestSound(uint dm, AreaEditorSession session)
        {
            return RemoveNearest(dm, session, GetSounds, "sound");
        }

        private static string RemoveNearest(uint dm, AreaEditorSession session, System.Func<uint, List<uint>> find, string kind)
        {
            var error = BeginObjectEdit(dm, session, out var controlled);
            if (!string.IsNullOrEmpty(error)) return error;

            var position = GetPosition(controlled);
            var nearest = OBJECT_INVALID;
            var nearestDistance = RemovalSearchRadius;
            foreach (var candidate in find(session.Area))
            {
                var distance = System.Numerics.Vector3.Distance(position, GetPosition(candidate));
                if (distance > nearestDistance) continue;

                nearest = candidate;
                nearestDistance = distance;
            }

            if (!GetIsObjectValid(nearest)) return $"No {kind} is within 10 metres of you.";

            var tag = GetTag(nearest);
            DestroyObject(nearest);
            NoteObjectChange(dm, session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} removed {kind} '{tag}' from custom area '{session.Name}' ({session.Id}).");
            return $"{char.ToUpperInvariant(kind[0])}{kind.Substring(1)} removed.";
        }

        /// <summary>
        /// How many doors and sounds a loaded custom area holds.
        /// </summary>
        public static (int Doors, int Sounds) CountDoorsAndSounds(AreaEditorSession session)
        {
            return (GetDoors(session.Area).Count, GetSounds(session.Area).Count);
        }

        private static string BeginObjectEdit(uint dm, AreaEditorSession session, out uint controlled)
        {
            controlled = DMPresence.GetControlledCreature(DMPresence.GetDM(dm));
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;

            return GetArea(controlled) == session.Area ? string.Empty : "Stand inside the custom area first.";
        }

        private static List<uint> GetDoors(uint area)
        {
            var doors = new List<uint>();
            for (var door = GetFirstObjectInArea(area, ObjectType.Door);
                 GetIsObjectValid(door);
                 door = GetNextObjectInArea(area, ObjectType.Door))
                doors.Add(door);

            return doors;
        }

        // The scripted area listing leaves sound objects out, so they are read from the engine's own list.
        private static List<uint> GetSounds(uint area)
        {
            var sounds = new List<uint>();
            var nativeArea = NWNXLib.g_pAppManager.m_pServerExoApp.GetAreaByGameObjectID(area);
            if (nativeArea == null) return sounds;

            foreach (var candidate in nativeArea.m_aGameObjects)
            {
                if (ObjectPlugin.GetInternalObjectType(candidate) == InternalObjectType.Sound) sounds.Add(candidate);
            }

            return sounds;
        }

        // Reads "<prefix>palcus" (the module's palette) then "<prefix>palstd" (the base game's).
        private static List<DMBlueprint> ReadBlueprints(string palettePrefix)
        {
            var blueprints = new List<DMBlueprint>();
            foreach (var (suffix, source) in new[] { ("palcus", DMBlueprintSource.Custom), ("palstd", DMBlueprintSource.Standard) })
            {
                var template = TemplateToJson(palettePrefix + suffix, ResType.ITP);
                if (JsonGetType(template) != JsonType.Object) continue;

                // The palette reader only uses the category to label what it returns.
                var palette = DMPaletteReader.Read(JsonDump(template), DMBlueprintCategory.Placeables, source,
                    strRef => GetStringByStrRef(strRef));
                blueprints.AddRange(palette.Blueprints);
            }

            return blueprints
                .GroupBy(blueprint => blueprint.Resref, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(blueprint => blueprint.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
