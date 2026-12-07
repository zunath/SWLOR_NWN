using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The fixed limits of the Area Editor.
    /// </summary>
    public static class AreaEditorLimits
    {
        /// <summary>Largest width or height of a custom area, in tiles. The engine's own maximum.</summary>
        public const int MaxDimension = 32;

        /// <summary>Smallest width or height of a custom area, in tiles.</summary>
        public const int MinDimension = 1;

        /// <summary>How many custom areas may be loaded at once.</summary>
        public const int MaxLoadedAreas = 10;

        /// <summary>How many custom areas may be stored.</summary>
        public const int MaxSavedAreas = 200;

        /// <summary>Longest area name.</summary>
        public const int MaxNameLength = 32;

        /// <summary>How many links one custom area may have.</summary>
        public const int MaxLinksPerArea = 8;

        /// <summary>
        /// Seconds after an editor's last change before another DM may take over editing the area.
        /// </summary>
        public const int EditorIdleSeconds = 120;

        /// <summary>
        /// Whether one more area fits among those loaded when the server starts: the areas hosted events
        /// arrive in and the areas marked to load at start, each counted once. Together they may be no
        /// more than can be loaded at once, so every one of them does load.
        /// </summary>
        public static bool FitsAtStartup(string areaId, IEnumerable<string> startupAreaIds)
        {
            var areas = new HashSet<string>(startupAreaIds) { areaId };
            return areas.Count <= MaxLoadedAreas;
        }
    }
}
