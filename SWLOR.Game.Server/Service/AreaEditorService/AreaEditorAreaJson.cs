using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SWLOR.Game.Server.Service.WeatherService;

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
        private const string PlaceableList = "Placeable List";
        private const string AreaProperties = "AreaProperties";
        private const string VariableList = "VarTable";

        /// <summary>Clear weather, as the game numbers it.</summary>
        public const int WeatherClear = 0;

        /// <summary>Rain, as the game numbers it.</summary>
        public const int WeatherRain = 1;

        /// <summary>Snow, as the game numbers it.</summary>
        public const int WeatherSnow = 2;

        // A module area's chance of rain or snow, in percent, when that weather was chosen for it.
        private const int AlwaysChance = 100;
        private static readonly string[] LinkObjectLists = { "TriggerList", "WaypointList" };

        // Every instance list the GIT part can hold, for building an empty area.
        private static readonly string[] InstanceLists =
        {
            CreatureList, "Door List", "Encounter List", "List", "Placeable List", "SoundList", "StoreList",
            "TriggerList", "WaypointList"
        };

        // The struct Id the game's files give the rows of each instance list.
        private static readonly Dictionary<string, int> InstanceStructIds = new()
        {
            [CreatureList] = 4, ["Door List"] = 8, ["Encounter List"] = 7, ["List"] = 0, ["Placeable List"] = 9,
            ["SoundList"] = 6, ["StoreList"] = 11, ["TriggerList"] = 1, ["WaypointList"] = 5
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
            if (FieldValue(are, "Tile_List") is not JArray templateTiles || templateTiles.Count == 0) return string.Empty;
            if (templateTiles[0] is not JObject prototype) return string.Empty;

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
                SetValue(git, list, new JArray());

            return root.ToString(Formatting.None);
        }

        /// <summary>
        /// Prepares live area JSON for storage: sets the name and tag, drops every creature
        /// (players, pets and DM avatars must never be stored in an area), and drops what is made again
        /// while the area is loaded, so it is not duplicated: the objects links create, and the mist
        /// the weather places (placeables carrying <paramref name="weatherMistTag"/>; mist a builder
        /// placed has another tag and is kept).
        /// The sky and fog are set to <paramref name="look"/>: a live area shows a storm's while one
        /// passes, and what is stored, and later exported, is the look underneath.
        /// Returns an empty string when the input is not area JSON.
        /// </summary>
        public static string PrepareForSave(string liveJson, string name, string tag, string linkTagPrefix,
            string weatherMistTag, WeatherAreaLook look = null)
        {
            if (!TryParse(liveJson, out var root, out var are, out var git)) return string.Empty;

            SetIdentity(are, name, tag);
            if (look != null)
            {
                // The engine writes an area's look twice: in the ARE part, and as the live values in
                // the GIT part, which win when the area is built again.
                SetLook(are, look);
                if (FieldValue(git, AreaProperties) is JObject properties) SetLook(properties, look);
            }

            SetValue(git, CreatureList, new JArray());

            if (!string.IsNullOrEmpty(linkTagPrefix))
            {
                foreach (var listName in LinkObjectLists)
                {
                    DropWhere(git, listName,
                        item => ReadString(item, "Tag").StartsWith(linkTagPrefix, StringComparison.Ordinal));
                }
            }

            if (!string.IsNullOrEmpty(weatherMistTag))
                DropWhere(git, PlaceableList, item => ReadString(item, "Tag") == weatherMistTag);

            return root.ToString(Formatting.None);
        }

        private static void SetLook(JObject owner, WeatherAreaLook look)
        {
            SetValue(owner, "SkyBox", look.Skybox);
            SetValue(owner, "SunFogAmount", look.SunFogAmount);
            SetValue(owner, "MoonFogAmount", look.MoonFogAmount);
            SetValue(owner, "SunFogColor", ToStoredColor(look.SunFogColor));
            SetValue(owner, "MoonFogColor", ToStoredColor(look.MoonFogColor));
        }

        /// <summary>
        /// A 0xRRGGBB colour as area data stores it: 0xBBGGRR.
        /// </summary>
        public static long ToStoredColor(int color)
        {
            return ((color & 0xFF) << 16) | (color & 0xFF00) | ((color >> 16) & 0xFF);
        }

        private static void DropWhere(JObject git, string listName, Func<JObject, bool> drop)
        {
            if (FieldValue(git, listName) is not JArray list) return;
            SetValue(git, listName, new JArray(list.Where(item => !drop(item as JObject))));
        }

        /// <summary>
        /// Reads the size, tileset and name of an area from its JSON. Null when the input is not area JSON.
        /// </summary>
        public static AreaEditorAreaInfo ReadInfo(string json)
        {
            if (!TryParse(json, out _, out var are, out _)) return null;

            var name = string.Empty;
            if (FieldValue(are, "Name") is JObject localized)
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
            if (FieldValue(are, "Tile_List") is not JArray list) return null;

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
                counts[listName] = FieldValue(git, listName) is JArray list ? list.Count : 0;
            return counts;
        }

        /// <summary>
        /// Splits area JSON into the three module source files (the format under Module/are, Module/git
        /// and Module/gic) so a saved area can become permanent content. Null when the input is not area JSON.
        /// </summary>
        /// <param name="weather">
        /// The weather chosen for the area, as the game numbers it (0 clear, 1 rain, 2 snow). A loaded area
        /// holds it as live state its JSON does not carry; a module area's is its chance of rain or snow.
        /// </param>
        /// <param name="keptVariables">
        /// The area variables that are settings. Every other one is left out: what the editor and other
        /// systems note on a loaded area would otherwise start the permanent area in a state it was never in.
        /// Null keeps them all.
        /// </param>
        public static AreaEditorModuleFiles ToModuleFiles(string json, string resref, string name, string tag,
            int weather = WeatherClear, IEnumerable<string> keptVariables = null)
        {
            if (!TryParse(json, out _, out var are, out var git)) return null;

            are = (JObject)are.DeepClone();
            git = (JObject)git.DeepClone();
            SetIdentity(are, name, tag);
            SetValue(are, "ResRef", resref);
            SetValue(are, "ChanceRain", weather == WeatherRain ? AlwaysChance : 0);
            SetValue(are, "ChanceSnow", weather == WeatherSnow ? AlwaysChance : 0);
            if (keptVariables != null)
            {
                var kept = new HashSet<string>(keptVariables, StringComparer.Ordinal);
                DropWhere(git, VariableList, item => !kept.Contains(ReadString(item, "Name")));
            }
            foreach (var script in new[] { "OnEnter", "OnExit", "OnHeartbeat", "OnUserDefined" })
                SetValue(are, script, string.Empty);
            SetValue(git, CreatureList, new JArray());

            var gic = new JObject();
            foreach (var listName in InstanceLists)
            {
                var comments = new JArray();
                if (FieldValue(git, listName) is JArray list)
                {
                    foreach (var instance in list)
                    {
                        // An instance that is not a struct is not area JSON.
                        if (instance is not JObject row) return null;

                        // A comment row carries the struct Id of the instance it belongs to.
                        comments.Add(new JObject
                        {
                            ["__struct_id"] = row["__struct_id"]?.Type == JTokenType.Integer
                                ? row["__struct_id"].DeepClone()
                                : InstanceStructIds[listName],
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

            are = FieldValue(root, AreKey) as JObject;
            git = FieldValue(root, GitKey) as JObject;
            return are != null && git != null;
        }

        // The "value" of a field, or null when the field is missing or is not an object. Indexing a
        // number, a string or a list by name throws, and damaged area JSON must read as "not an area".
        private static JToken FieldValue(JObject owner, string field)
        {
            return (owner?[field] as JObject)?["value"];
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
            var value = FieldValue(owner, field);
            return value?.Type == JTokenType.String ? value.ToString() : string.Empty;
        }

        private static int ReadInt(JObject owner, string field)
        {
            var value = FieldValue(owner, field);
            return value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
                ? value.Value<int>()
                : 0;
        }
    }
}
