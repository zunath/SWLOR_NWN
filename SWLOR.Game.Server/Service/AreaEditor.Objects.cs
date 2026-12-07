using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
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
    // Doors and sounds: the two kinds of object the DM creator cannot place.
    // Creatures, placeables, items, waypoints, triggers and encounters come from the DM creator;
    // the DM chooser finds and removes any of them. Those tools, and the placeable tools, ask
    // CheckObjectEdit before they change a custom area and tell NoteObjectEdit afterwards.
    public static partial class AreaEditor
    {
        private const float SoundSearchRadius = 10f;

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
        public static void NoteObjectEdit(uint dm, uint area)
        {
            var session = GetSession(area);
            if (session == null) return;

            var wasDirty = session.IsDirty;
            session.IsDirty = true;
            NoteChange(dm, session);

            // The list of areas marks unsaved work, so open windows learn of the first change.
            if (!wasDirty) PublishRefresh(new AreaEditorRefreshEvent { AreaId = session.Id, AreaListChanged = true });
        }

        /// <summary>
        /// Stops the game's own DM creator from adding an object to a custom area another DM is editing.
        /// </summary>
        [NWNEventHandler(ScriptName.OnDMSpawnObjectBefore)]
        public static void RefuseSpawnInHeldArea()
        {
            if (IsCreatureSpawn()) return;

            var error = CheckObjectEdit(OBJECT_SELF, StringToObject(EventsPlugin.GetEventData("AREA")));
            if (string.IsNullOrEmpty(error)) return;

            EventsPlugin.SkipEvent();
            DMPresence.SendMessage(OBJECT_SELF, error);
        }

        /// <summary>
        /// Counts an object the game's own DM creator added to a custom area as unsaved work there.
        /// </summary>
        [NWNEventHandler(ScriptName.OnDMSpawnObjectAfter)]
        public static void NoteSpawnedObject()
        {
            if (IsCreatureSpawn() || !GetIsObjectValid(StringToObject(EventsPlugin.GetEventData("OBJECT")))) return;

            NoteObjectEdit(OBJECT_SELF, StringToObject(EventsPlugin.GetEventData("AREA")));
        }

        private static bool IsCreatureSpawn()
        {
            return int.TryParse(EventsPlugin.GetEventData("OBJECT_TYPE"), out var type) &&
                   (InternalObjectType)type == InternalObjectType.Creature;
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

            session.IsDirty = true;
            NoteChange(dm, session);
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

            session.IsDirty = true;
            NoteChange(dm, session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} placed sound '{resref}' in custom area '{session.Name}' ({session.Id}).");
            return string.Empty;
        }

        /// <summary>
        /// Removes the sound nearest the DM, within a few metres.
        /// </summary>
        /// <returns>A message for the DM.</returns>
        public static string RemoveNearestSound(uint dm, AreaEditorSession session)
        {
            var error = BeginObjectEdit(dm, session, out var controlled);
            if (!string.IsNullOrEmpty(error)) return error;

            var position = GetPosition(controlled);
            var nearest = OBJECT_INVALID;
            var nearestDistance = SoundSearchRadius;
            foreach (var sound in GetSounds(session.Area))
            {
                var distance = System.Numerics.Vector3.Distance(position, GetPosition(sound));
                if (distance > nearestDistance) continue;

                nearest = sound;
                nearestDistance = distance;
            }

            if (!GetIsObjectValid(nearest)) return "No sound is within 10 metres of you.";

            var tag = GetTag(nearest);
            DestroyObject(nearest);
            session.IsDirty = true;
            NoteChange(dm, session);
            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} removed sound '{tag}' from custom area '{session.Name}' ({session.Id}).");
            return "Sound removed.";
        }

        /// <summary>
        /// How many doors and sounds a loaded custom area holds.
        /// </summary>
        public static (int Doors, int Sounds) CountDoorsAndSounds(AreaEditorSession session)
        {
            var doors = 0;
            for (var door = GetFirstObjectInArea(session.Area, ObjectType.Door);
                 GetIsObjectValid(door);
                 door = GetNextObjectInArea(session.Area, ObjectType.Door))
                doors++;

            return (doors, GetSounds(session.Area).Count);
        }

        private static string BeginObjectEdit(uint dm, AreaEditorSession session, out uint controlled)
        {
            controlled = DMPresence.GetControlledCreature(DMPresence.GetDM(dm));
            var error = CheckCanEdit(dm, session);
            if (!string.IsNullOrEmpty(error)) return error;

            return GetArea(controlled) == session.Area ? string.Empty : "Stand inside the custom area first.";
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
