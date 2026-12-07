using System.Collections.Generic;
using SWLOR.Game.Server.Service.AreaEditorService;
using SWLOR.Game.Server.Service.GuiService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent
{
    /// <summary>
    /// Raised when a custom area changes, so open Area Editor windows can catch up:
    /// tiles changed, an area was created, loaded, saved, renamed, unloaded or deleted, or a tool choice changed.
    /// </summary>
    public class AreaEditorRefreshEvent : IGuiRefreshEvent
    {
        /// <summary>The saved-area Id the change belongs to, or empty when the list of areas changed.</summary>
        public string AreaId { get; set; } = string.Empty;

        /// <summary>The tiles that changed. Null means redraw everything.</summary>
        public IReadOnlyList<AreaEditorTileChange> TileChanges { get; set; }

        /// <summary>True when the set of saved or loaded areas changed.</summary>
        public bool AreaListChanged { get; set; }

        /// <summary>True when a tool choice changed outside the editor window, such as by the Pick tool.</summary>
        public bool ToolChanged { get; set; }

        /// <summary>True when the area's settings (light, fog, sound and so on) changed; tiles did not.</summary>
        public bool SettingsChanged { get; set; }

        /// <summary>True when an object was added to, moved in or removed from the area; tiles did not change.</summary>
        public bool ObjectsChanged { get; set; }

        /// <summary>True when the DM holding the window walked into another area.</summary>
        public bool CurrentAreaChanged { get; set; }
    }
}
