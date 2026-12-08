using System.IO;
using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    // Turning a saved custom area into module source files, so it can become permanent content.
    public static partial class AreaEditor
    {
        private const string ExportFolderName = "area_exports";
        private const int MaxResrefLength = 16;

        // The area variables that are settings. The rest are notes the editor and other systems keep on a
        // loaded area, and a permanent area must not start with them.
        private static readonly string[] ExportedVariables = { WeatherClimateVariable };

        /// <summary>
        /// Writes a saved area as the three module source files (are, git and gic JSON) into the server's
        /// export folder. A developer copies them into the module's are, git and gic folders and repacks.
        /// </summary>
        /// <param name="dm">The DM asking for the export.</param>
        /// <param name="id">The saved area to export, as last saved.</param>
        /// <param name="resref">The resref the permanent area will have.</param>
        /// <param name="folder">Where the files were written.</param>
        /// <returns>An error message, or an empty string on success.</returns>
        public static string Export(uint dm, string id, string resref, out string folder)
        {
            folder = string.Empty;
            if (!IsAuthorized(dm)) return "Only DMs can export areas.";

            var saved = GetSaved(id);
            if (saved == null) return "That area no longer exists.";
            // A module file stores text in the game's character set; anything else would be written as "?".
            if (!AreaEditorModuleFiles.CanEncode(saved.Name))
                return "The area's name has a character the game cannot show. Rename the area first.";

            resref = (resref ?? string.Empty).Trim().ToLowerInvariant();
            if (resref.Length == 0 || resref.Length > MaxResrefLength ||
                resref.Any(c => !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_'))
                return $"A resref is 1 to {MaxResrefLength} lower-case letters, digits or underscores.";
            // The area cache only knows areas present at startup; the resource check also catches area files
            // the module holds without a live area.
            if (GetIsObjectValid(Area.GetAreaByResref(resref)) ||
                !string.IsNullOrEmpty(ResManGetAliasFor(resref, ResType.ARE)))
                return "The module already has an area with that resref.";

            // Tiles and settings are one record, so the export is the area as one save left it.
            var contents = DB.Get<AreaEditorSavedAreaData>(AreaEditorSavedAreaData.IdFor(id));
            var settings = contents?.Settings?.Normalized(GetClimates());
            // An area with a climate takes its weather from the planet's; any other keeps the weather chosen for it.
            var weather = settings != null && settings.Climate == NoWeatherClimate
                ? settings.Weather
                : AreaEditorAreaJson.WeatherClear;
            var files = AreaEditorAreaJson.ToModuleFiles(ReadStoredJson(contents), resref, saved.Name, resref,
                weather, ExportedVariables);
            if (files == null) return "The stored area is missing or damaged.";

            var root = ApplicationSettings.Get().LogDirectory;
            if (string.IsNullOrWhiteSpace(root)) return "This server has no folder to export to.";

            try
            {
                folder = Path.Combine(root, ExportFolderName, resref);
                Directory.CreateDirectory(Path.Combine(root, ExportFolderName));
                // An export made before under this resref is replaced whole, or not at all.
                files.WriteTo(folder, resref);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Write(LogGroup.Error, $"Custom area '{saved.Name}' ({id}) could not be exported. {ex}");
                return "The files could not be written.";
            }

            Log.Write(LogGroup.DM, $"{DMPresence.DescribeDM(dm)} exported custom area '{saved.Name}' ({id}) as '{resref}' to {folder}.");
            return string.Empty;
        }
    }
}
