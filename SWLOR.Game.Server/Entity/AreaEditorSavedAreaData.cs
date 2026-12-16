using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// The stored contents of a custom area: the engine's area JSON, compressed, and its settings.
    /// Both are written together, so a load never pairs the settings of one save with the tiles of another.
    /// Its Id is derived from the <see cref="AreaEditorSavedArea"/> that lists it (<see cref="IdFor"/>):
    /// the database reads records by Id alone within a script, so two record types must not share one.
    /// </summary>
    public class AreaEditorSavedAreaData : EntityBase
    {
        private const string IdPrefix = "data-";

        // Gzip of the area JSON, base64 encoded. Never indexed: it runs to tens of kilobytes.
        public string Data { get; set; }

        // Light, fog, sky, weather, music and rules as last saved; null until the first save.
        public AreaEditorAreaSettings Settings { get; set; }

        public AreaEditorSavedAreaData()
        {
            Data = string.Empty;
        }

        /// <summary>
        /// The Id of the record that holds a saved area's contents.
        /// </summary>
        public static string IdFor(string areaId)
        {
            return IdPrefix + areaId;
        }

        /// <summary>
        /// The Id of the saved area a contents record belongs to, or an empty string when the Id is not
        /// one <see cref="IdFor"/> made.
        /// </summary>
        public static string AreaIdOf(string contentsId)
        {
            return contentsId != null && contentsId.StartsWith(IdPrefix, StringComparison.Ordinal)
                ? contentsId.Substring(IdPrefix.Length)
                : string.Empty;
        }
    }
}
