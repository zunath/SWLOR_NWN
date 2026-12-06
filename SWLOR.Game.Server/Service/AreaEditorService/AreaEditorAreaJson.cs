using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Reads and rewrites the engine's area JSON (the output of ObjectToJson on an area):
    /// <c>{ "ARE": { "value": { fields } }, "GIT": { "value": { fields } } }</c>, where every field is
    /// <c>{ "type": ..., "value": ... }</c>. Pure text work, so it runs in unit tests without the engine.
    /// </summary>
    public static class AreaEditorAreaJson
    {
        private const string AreKey = "ARE";
        private const string GitKey = "GIT";

        // Object lists in the GIT part that hold things a save must never keep.
        private const string CreatureList = "Creature List";
        private static readonly string[] LinkObjectLists = { "TriggerList", "WaypointList" };

        // Every instance list the GIT part can hold, for building an empty area.
        private static readonly string[] InstanceLists =
        {
            CreatureList, "Door List", "Encounter List", "List", "Placeable List", "SoundList", "StoreList",
            "TriggerList", "WaypointList"
        };

        /// <summary>
        /// Builds a new, empty area of the given size from any existing area's JSON.
        /// Every tile is <paramref name="fill"/>; lighting, sound and other properties come from the template.
        /// Returns an empty string when the template is not area JSON.
        /// </summary>
        public static string BuildNew(string templateJson, string name, string tag, string tileset, int width,
            int height, AreaEditorTile fill, bool isInterior)
        {
            if (!TryParse(templateJson, out var root, out var are, out var git)) return string.Empty;
            if (width < 1 || height < 1) return string.Empty;
            if (are["Tile_List"]?["value"] is not JArray templateTiles || templateTiles.Count == 0) return string.Empty;

            var prototype = (JObject)templateTiles[0];
            var tiles = new JArray();
            for (var index = 0; index < width * height; index++)
            {
                var tile = (JObject)prototype.DeepClone();
                SetValue(tile, "Tile_ID", fill.TileId);
                SetValue(tile, "Tile_Orientation", fill.Orientation);
                SetValue(tile, "Tile_Height", fill.Height);
                tiles.Add(tile);
            }

            are["Tile_List"]["value"] = tiles;
            SetValue(are, "Width", width);
            SetValue(are, "Height", height);
            SetValue(are, "Tileset", tileset);
            SetIdentity(are, name, tag);

            // Area flags: 1 = interior, 4 = natural. An interior also has no day and night cycle.
            SetValue(are, "Flags", isInterior ? 1 : 4);
            if (isInterior)
            {
                SetValue(are, "DayNightCycle", 0);
                SetValue(are, "IsNight", 0);
            }

            foreach (var list in InstanceLists)
            {
                if (git[list] is JObject field) field["value"] = new JArray();
            }

            return root.ToString(Formatting.None);
        }

        /// <summary>
        /// Prepares live area JSON for storage: sets the name and tag, drops every creature
        /// (players, pets and DM avatars must never be stored in an area), and drops the objects
        /// that links create at load so they are not duplicated on the next load.
        /// Returns an empty string when the input is not area JSON.
        /// </summary>
        public static string PrepareForSave(string liveJson, string name, string tag, string linkTagPrefix)
        {
            if (!TryParse(liveJson, out var root, out var are, out var git)) return string.Empty;

            SetIdentity(are, name, tag);
            if (git[CreatureList] is JObject creatures) creatures["value"] = new JArray();

            if (!string.IsNullOrEmpty(linkTagPrefix))
            {
                foreach (var listName in LinkObjectLists)
                {
                    if (git[listName]?["value"] is not JArray list) continue;
                    var kept = new JArray(list.Where(item =>
                        !ReadString(item as JObject, "Tag").StartsWith(linkTagPrefix, StringComparison.Ordinal)));
                    git[listName]["value"] = kept;
                }
            }

            return root.ToString(Formatting.None);
        }

        /// <summary>
        /// Reads the size, tileset and name of an area from its JSON. Null when the input is not area JSON.
        /// </summary>
        public static AreaEditorAreaInfo ReadInfo(string json)
        {
            if (!TryParse(json, out _, out var are, out _)) return null;

            var name = string.Empty;
            if (are["Name"]?["value"] is JObject localized)
                name = localized.Properties().Select(p => p.Value.ToString()).FirstOrDefault() ?? string.Empty;

            return new AreaEditorAreaInfo(
                name,
                ReadString(are, "Tag"),
                ReadString(are, "Tileset").ToLowerInvariant(),
                ReadInt(are, "Width"),
                ReadInt(are, "Height"));
        }

        /// <summary>
        /// Reads the tile grid from area JSON, row 0 at the south edge. Null when the input is not area JSON
        /// or the tile list does not match the stated size.
        /// </summary>
        public static AreaEditorGrid ReadGrid(string json)
        {
            if (!TryParse(json, out _, out var are, out _)) return null;
            if (are["Tile_List"]?["value"] is not JArray list) return null;

            var width = ReadInt(are, "Width");
            var height = ReadInt(are, "Height");
            if (width < 1 || height < 1 || list.Count != width * height) return null;

            var tiles = list
                .Select(item => item as JObject)
                .Select(tile => new AreaEditorTile(ReadInt(tile, "Tile_ID"), ReadInt(tile, "Tile_Orientation"),
                    ReadInt(tile, "Tile_Height")))
                .ToArray();
            return new AreaEditorGrid(width, height, tiles);
        }

        /// <summary>
        /// Counts the stored objects per kind, for a "this will be saved" summary.
        /// </summary>
        public static IReadOnlyDictionary<string, int> CountObjects(string json)
        {
            var counts = new Dictionary<string, int>();
            if (!TryParse(json, out _, out _, out var git)) return counts;

            foreach (var listName in InstanceLists)
                counts[listName] = git[listName]?["value"] is JArray list ? list.Count : 0;
            return counts;
        }

        /// <summary>
        /// Splits area JSON into the three module source files (the format under Module/are, Module/git
        /// and Module/gic) so a saved area can become permanent content. Null when the input is not area JSON.
        /// </summary>
        public static AreaEditorModuleFiles ToModuleFiles(string json, string resref, string name, string tag)
        {
            if (!TryParse(json, out _, out var are, out var git)) return null;

            are = (JObject)are.DeepClone();
            git = (JObject)git.DeepClone();
            SetIdentity(are, name, tag);
            SetValue(are, "ResRef", resref);
            foreach (var script in new[] { "OnEnter", "OnExit", "OnHeartbeat", "OnUserDefined" })
                SetValue(are, script, string.Empty);
            if (git[CreatureList] is JObject creatures) creatures["value"] = new JArray();

            var gic = new JObject();
            foreach (var listName in InstanceLists)
            {
                var comments = new JArray();
                if (git[listName]?["value"] is JArray list)
                {
                    foreach (var _ in list)
                    {
                        comments.Add(new JObject
                        {
                            ["__struct_id"] = 0,
                            ["Comment"] = new JObject { ["type"] = "cexostring", ["value"] = string.Empty }
                        });
                    }
                }

                gic[listName] = new JObject { ["type"] = "list", ["value"] = comments };
            }

            return new AreaEditorModuleFiles(
                ToModuleText(are, "ARE "),
                ToModuleText(git, "GIT "),
                ToModuleText(gic, "GIC "));
        }

        private static string ToModuleText(JObject fields, string dataType)
        {
            // Module source files list the data type first and every field after it in name order.
            var ordered = new JObject { ["__data_type"] = dataType };
            foreach (var property in fields.Properties()
                         .Where(p => p.Name != "__data_type" && p.Name != "__struct_id")
                         .OrderBy(p => p.Name, StringComparer.Ordinal))
                ordered[property.Name] = property.Value;
            return ordered.ToString(Formatting.Indented) + "\n";
        }

        private static bool TryParse(string json, out JObject root, out JObject are, out JObject git)
        {
            root = null;
            are = null;
            git = null;
            if (string.IsNullOrWhiteSpace(json)) return false;

            try
            {
                root = JObject.Parse(json);
            }
            catch (JsonException)
            {
                return false;
            }

            are = root[AreKey]?["value"] as JObject;
            git = root[GitKey]?["value"] as JObject;
            return are != null && git != null;
        }

        private static void SetIdentity(JObject are, string name, string tag)
        {
            if (are["Name"] is JObject nameField)
                nameField["value"] = new JObject { ["0"] = name ?? string.Empty };
            SetValue(are, "Tag", tag ?? string.Empty);
        }

        private static void SetValue(JObject owner, string field, JToken value)
        {
            if (owner[field] is JObject existing) existing["value"] = value;
        }

        private static string ReadString(JObject owner, string field)
        {
            return owner?[field]?["value"]?.Type == JTokenType.String ? owner[field]["value"].ToString() : string.Empty;
        }

        private static int ReadInt(JObject owner, string field)
        {
            var value = owner?[field]?["value"];
            return value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
                ? value.Value<int>()
                : 0;
        }
    }
}
